using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using MyInvenTree.Api.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyInvenTree.Infrastructure.Persistence;
using Testcontainers.PostgreSql;
using Xunit;

namespace MyInvenTree.IntegrationTests;

public sealed class AuthContractTests
{
    private const string Session = "/api/auth/v1/auth/session";
    private const string Login = "/api/auth/v1/auth/login";
    private const string Roles = "/api/user/me/roles/";
    private const string Me = "/api/user/me/?roles=true";

    private static async Task<JsonNode> Body(HttpResponseMessage response, CancellationToken ct) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;

    private static async Task<JsonNode> Fixture(string name, CancellationToken ct) =>
        JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "boot-auth", name + ".json"), ct))!;

    private static async Task AssertAnonymous(HttpResponseMessage response, string fixtureName, CancellationToken ct)
    {
        var fixture = await Fixture(fixtureName, ct);
        Assert.Equal((HttpStatusCode)fixture["expected"]!["status"]!.GetValue<int>(), response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var expected = fixture["expected"]!["body"]!.DeepClone();
        // Explicit proposed MVP divergence, not a claim of exact upstream parity:
        // never advertise the unsupported WebAuthn/MFA login flow.
        var flows = expected["data"]!["flows"]!.AsArray();
        Assert.Contains(flows, x => x?["id"]?.GetValue<string>() == "mfa_login_webauthn");
        for (var i = flows.Count - 1; i >= 0; i--)
            if (flows[i]?["id"]?.GetValue<string>() == "mfa_login_webauthn") flows.RemoveAt(i);
        Assert.True(JsonNode.DeepEquals(expected, await Body(response, ct)), "Unexpected anonymous session shape.");
    }

    private static async Task AssertAuthenticatedFixture(JsonNode actual, string fixtureName, CancellationToken ct)
    {
        var fixture = await Fixture(fixtureName, ct);
        var expected = fixture["expected"]!["body"]!.DeepClone();
        // Only generated identifiers and timestamps are normalized, not user or method shape.
        expected["data"]!["user"]!["id"] = actual["data"]!["user"]!["id"]!.DeepClone();
        expected["data"]!["methods"]![0]!["at"] = actual["data"]!["methods"]![0]!["at"]!.DeepClone();
        Assert.True(JsonNode.DeepEquals(expected, actual), "Authenticated session fixture mismatch.");
    }

    private sealed record Cookies(string Session, string Csrf);

    private static Cookies ReadCookies(HttpResponseMessage response, bool secure = true) =>
        ReadCookies(response.Headers.GetValues("Set-Cookie"), secure);

    private static Cookies ReadCookies(IEnumerable<string> cookies, bool secure = true)
    {
        var session = Assert.Single(cookies.Where(x => x.StartsWith("sessionid=", StringComparison.Ordinal)));
        var csrf = Assert.Single(cookies.Where(x => x.StartsWith("csrftoken=", StringComparison.Ordinal)));
        var s = session.ToLowerInvariant();
        var c = csrf.ToLowerInvariant();
        Assert.True(s.Contains("; httponly") && !c.Contains("; httponly"), "Cookie HttpOnly mismatch.");
        Assert.True(s.Contains("; secure") == secure && c.Contains("; secure") == secure, "Cookie Secure mismatch.");
        Assert.True(s.Contains("samesite=lax") && c.Contains("samesite=lax"), "Cookie SameSite mismatch.");
        Assert.True(s.Contains("path=/") && c.Contains("path=/"), "Cookie path mismatch.");
        Assert.True(!s.Contains("domain=") && !c.Contains("domain="), "Cookies must be host-only.");
        return new Cookies(session.Split(';')[0].Split('=', 2)[1], csrf.Split(';')[0].Split('=', 2)[1]);
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path,
        Cookies? cookies, CancellationToken ct, object? payload = null, string? origin = "https://localhost",
        bool csrf = true, string? header = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (cookies is not null)
        {
            request.Headers.TryAddWithoutValidation("Cookie", "sessionid=" + cookies.Session + "; csrftoken=" + cookies.Csrf);
            if (csrf) request.Headers.TryAddWithoutValidation("X-CSRFToken", header ?? cookies.Csrf);
        }
        if (origin is not null) request.Headers.TryAddWithoutValidation("Origin", origin);
        if (payload is not null) request.Content = JsonContent.Create(payload);
        return await client.SendAsync(request, ct);
    }

    private static WebApplicationFactory<Program> Host(WebApplicationFactory<Program> factory, string connection,
        bool allowHttp = false) => factory.WithWebHostBuilder(builder =>
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:MyInvenTree"] = connection,
                ["Authentication:AllowLoopbackHttp"] = allowHttp.ToString(),
                ["Authentication:PublicOrigin"] = allowHttp ? null : "https://localhost"
            })));

    private static HttpClient Client(WebApplicationFactory<Program> host, bool https = true) =>
        host.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false, HandleCookies = false, BaseAddress = new Uri(https ? "https://localhost" : "http://localhost")
        });

    [Fact]
    public async Task PasswordSessionLifecycleAndSecurityContracts()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:17-bookworm")
            .WithDatabase("myinventree").WithUsername("myinventree")
            .WithPassword(Guid.NewGuid().ToString("N")).Build();
        await postgres.StartAsync(ct);
        using var factory = new WebApplicationFactory<Program>();
        using var host = Host(factory, postgres.GetConnectionString());
        var password = Guid.NewGuid().ToString("N");
        long accountId;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            await db.Database.MigrateAsync(ct);
            var account = new AuthUser { Username = "p0-admin", NormalizedUsername = "P0-ADMIN",
                DisplayName = "p0-admin", Email = "p0-admin@example.invalid", PasswordHash = "",
                IsStaff = true, IsSuperuser = true };
            account.PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AuthUser>>().HashPassword(account, password);
            db.AuthUsers.Add(account);
            await db.SaveChangesAsync(ct);
            accountId = account.Id;
            var otherAccount = new AuthUser
            {
                Username = "p0-restricted", NormalizedUsername = "P0-RESTRICTED",
                DisplayName = "p0-restricted", Email = "p0-restricted@example.invalid", PasswordHash = ""
            };
            otherAccount.PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AuthUser>>()
                .HashPassword(otherAccount, password);
            db.AuthUsers.Add(otherAccount);
            db.AuthPermissionGrants.AddRange(
                new AuthPermissionGrant { AccountId = accountId, Resource = "part", Action = "view" },
                new AuthPermissionGrant { AccountId = accountId, Resource = "stock", Action = "change", ResourceId = "42" });
            await db.SaveChangesAsync(ct);
        }

        using var client = Client(host);
        using var config = await client.GetAsync("/api/auth/v1/config", ct);
        Assert.Equal(HttpStatusCode.OK, config.StatusCode);
        var configBody = await Body(config, ct);
        Assert.False(configBody["data"]!["mfa"]!["passkey_login_enabled"]!.GetValue<bool>());
        Assert.Empty(configBody["data"]!["mfa"]!["supported_types"]!.AsArray());
        using var anonymous = await client.GetAsync(Session, ct);
        await AssertAnonymous(anonymous, "auth-session-anonymous-01", ct);
        var pre = ReadCookies(anonymous);
        using var anonRoles = await client.GetAsync(Roles, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonRoles.StatusCode);
        using var authCheck = await client.GetAsync("/auth/", ct);
        Assert.Equal(HttpStatusCode.Unauthorized, authCheck.StatusCode);

        using var missing = await Send(client, HttpMethod.Post, Login, pre, ct, new { username = "p0-admin", password }, csrf: false);
        Assert.Equal(HttpStatusCode.Forbidden, missing.StatusCode);
        using var wrongOrigin = await Send(client, HttpMethod.Post, Login, pre, ct, new { username = "p0-admin", password }, origin: "https://evil.invalid");
        Assert.Equal(HttpStatusCode.Forbidden, wrongOrigin.StatusCode);
        using var wrongPassword = await Send(client, HttpMethod.Post, Login, pre, ct, new { username = "p0-admin", password = "incorrect" });
        Assert.Equal(HttpStatusCode.BadRequest, wrongPassword.StatusCode);
        Assert.Equal("password", (await Body(wrongPassword, ct))["errors"]![0]!["param"]!.GetValue<string>());
        using var login = await Send(client, HttpMethod.Post, Login, pre, ct, new { username = "p0-admin", password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var live = ReadCookies(login);
        Assert.True(pre.Session != live.Session && pre.Csrf != live.Csrf, "Login must rotate both tokens.");
        var loginBody = await Body(login, ct);
        Assert.Equal(accountId, loginBody["data"]!["user"]!["id"]!.GetValue<long>());
        Assert.Equal("p0-admin", loginBody["data"]!["user"]!["username"]!.GetValue<string>());
        Assert.Equal("password", loginBody["data"]!["methods"]![0]!["method"]!.GetValue<string>());
        Assert.True(loginBody["meta"]!["is_authenticated"]!.GetValue<bool>());
        await AssertAuthenticatedFixture(loginBody, "auth-login-01", ct);

        // A separate HTTP host with a new service provider shares only PostgreSQL.
        using var secondHost = Host(factory, postgres.GetConnectionString());
        using var second = Client(secondHost);
        using var valid = await Send(second, HttpMethod.Get, Session, live, ct);
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        var sessionBody = await Body(valid, ct);
        Assert.True(JsonNode.DeepEquals(loginBody, sessionBody), "Session must survive another host instance.");
        await AssertAuthenticatedFixture(sessionBody, "auth-session-01", ct);

        // Pinned allauth LoginView returns ConflictResponse on a live session.
        // Test both a repeated login and a different valid account, with an
        // independent host to verify that the original durable actor survives.
        foreach (var username in new[] { "p0-admin", "p0-restricted" })
        {
            using var conflict = await Send(second, HttpMethod.Post, Login, live, ct, new { username, password });
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse("{\"status\":409}"), await Body(conflict, ct)));
            Assert.True(conflict.Headers.CacheControl?.NoStore == true);
            Assert.False(conflict.Headers.Contains("Set-Cookie"));
        }
        using var afterConflict = await Send(client, HttpMethod.Get, Session, live, ct);
        Assert.Equal(HttpStatusCode.OK, afterConflict.StatusCode);
        Assert.True(JsonNode.DeepEquals(sessionBody, await Body(afterConflict, ct)));
        using var check = await Send(second, HttpMethod.Get, "/auth/", live, ct);
        Assert.Equal(HttpStatusCode.OK, check.StatusCode);
        using var roles = await Send(second, HttpMethod.Get, Roles, live, ct);
        Assert.Equal(HttpStatusCode.OK, roles.StatusCode);
        var roleBody = await Body(roles, ct);
        Assert.Equal("view", roleBody["roles"]!["part"]![0]!.GetValue<string>());
        Assert.Null(roleBody["roles"]!["stock"]);
        Assert.Null(roleBody["permissions"]!["stock"]);
        // Upstream React treats these flags as broad grants/capabilities.
        // Stored legacy flags must not contradict the explicit backend grants.
        Assert.False(roleBody["is_staff"]!.GetValue<bool>());
        Assert.False(roleBody["is_superuser"]!.GetValue<bool>());
        var rolesFixture = (await Fixture("auth-roles-01", ct))["expected"]!["body"]!;
        Assert.Equal(rolesFixture.AsObject().Select(x => x.Key).OrderBy(x => x),
            roleBody.AsObject().Select(x => x.Key).OrderBy(x => x));
        var expectedRoleKeys = rolesFixture["roles"]!.AsObject().Select(x => x.Key)
            .Append("company").OrderBy(x => x);
        Assert.Equal(expectedRoleKeys, roleBody["roles"]!.AsObject().Select(x => x.Key).OrderBy(x => x));
        // Values intentionally follow persisted explicit grants rather than the upstream
        // superuser's 116 model permissions. This is an open projection divergence.
        Assert.Single(roleBody["permissions"]!.AsObject());
        using var me = await Send(second, HttpMethod.Get, Me, live, ct);
        var meBody = await Body(me, ct);
        Assert.Equal(accountId, meBody["pk"]!.GetValue<long>());
        Assert.False(meBody["is_staff"]!.GetValue<bool>());
        Assert.False(meBody["is_superuser"]!.GetValue<bool>());
        Assert.True(JsonNode.DeepEquals(roleBody["roles"], meBody["roles"]));
        Assert.True(JsonNode.DeepEquals(roleBody["permissions"], meBody["permissions"]));

        // Exercise the production RequirePermission policy on test-only routes,
        // rather than registering a fake Part API before Task 8.
        var policyBuilder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        policyBuilder.WebHost.UseTestServer();
        policyBuilder.Configuration["Authentication:PublicOrigin"] = "https://localhost";
        policyBuilder.Services.AddDbContext<MyInvenTreeDbContext>(o => o.UseNpgsql(postgres.GetConnectionString()));
        policyBuilder.Services.AddMyInvenTreeAuthentication();
        await using (var policyApp = policyBuilder.Build())
        {
            policyApp.UseMyInvenTreeSecurity();
            var writes = 0;
            policyApp.MapPost("/permission/stock/{id}", () =>
            {
                Interlocked.Increment(ref writes);
                return Results.NoContent();
            }).RequirePermission("stock", "change", "id");
            policyApp.MapMethods("/permission/stock/{id}", new[] { "OPTIONS" },
                () => Results.NoContent()).RequirePermission("stock", "change", "id");
            // This is the actual production auth route registration, not a
            // test-only blanket anonymous group.
            policyApp.MapMyInvenTreeAuthentication();
            policyApp.MapGet("/permission/unclassified", () => Results.NoContent());
            policyApp.MapGet("/permission/authenticated-only", () => Results.NoContent()).RequireAuthorization();
            policyApp.MapGet("/permission/missing-route-key", () => Results.NoContent())
                .RequirePermission("part", "view", "id");
            policyApp.MapGet("/permission/part", () => Results.NoContent()).RequirePermission("part", "view");
            policyApp.MapGet("/permission/stock/{id}", () => Results.NoContent()).RequirePermission("stock", "change", "id");
            policyApp.MapGet("/permission/stock-collection", () => Results.NoContent()).RequirePermission("stock", "change");
            await policyApp.StartAsync(ct);
            using var policyClient = policyApp.GetTestClient();
            policyClient.BaseAddress = new Uri("https://localhost");
            using var unauth = await policyClient.GetAsync("/permission/part", ct);
            Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);
            using var anonymousUnclassified = await policyClient.GetAsync("/permission/unclassified", ct);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymousUnclassified.StatusCode);
            using var unclassified = await Send(policyClient, HttpMethod.Get, "/permission/unclassified", live, ct);
            Assert.Equal(HttpStatusCode.Forbidden, unclassified.StatusCode);
            using var authenticatedOnly = await Send(policyClient, HttpMethod.Get, "/permission/authenticated-only", live, ct);
            Assert.Equal(HttpStatusCode.NoContent, authenticatedOnly.StatusCode);
            using var missingRouteKey = await Send(policyClient, HttpMethod.Get, "/permission/missing-route-key", live, ct);
            Assert.Equal(HttpStatusCode.Forbidden, missingRouteKey.StatusCode);
            using var collectionAllowed = await Send(policyClient, HttpMethod.Get, "/permission/part", live, ct);
            Assert.Equal(HttpStatusCode.NoContent, collectionAllowed.StatusCode);
            using var objectAllowed = await Send(policyClient, HttpMethod.Get, "/permission/stock/42", live, ct);
            Assert.Equal(HttpStatusCode.NoContent, objectAllowed.StatusCode);
            using var wrongObject = await Send(policyClient, HttpMethod.Get, "/permission/stock/43", live, ct);
            Assert.Equal(HttpStatusCode.Forbidden, wrongObject.StatusCode);
            Assert.Equal("You do not have permission to perform this action.", (await Body(wrongObject, ct))["detail"]!.GetValue<string>());
            using var collectionDenied = await Send(policyClient, HttpMethod.Get, "/permission/stock-collection", live, ct);
            Assert.Equal(HttpStatusCode.Forbidden, collectionDenied.StatusCode);

            // Exercise the complete production middleware on unsafe methods.
            // A test-only write counter proves every rejected request stops
            // before the handler. No production Stock endpoint is introduced.
            using var anonymousWrite = await Send(policyClient, HttpMethod.Post, "/permission/stock/42", null, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymousWrite.StatusCode);
            using var noGrantWrite = await Send(policyClient, HttpMethod.Post, "/permission/stock/43", live, ct);
            Assert.Equal(HttpStatusCode.Forbidden, noGrantWrite.StatusCode);
            using var missingCsrfWrite = await Send(policyClient, HttpMethod.Post, "/permission/stock/42", live, ct, csrf: false);
            Assert.Equal(HttpStatusCode.Forbidden, missingCsrfWrite.StatusCode);
            using var badOriginWrite = await Send(policyClient, HttpMethod.Post, "/permission/stock/42", live, ct, origin: "https://evil.invalid");
            Assert.Equal(HttpStatusCode.Forbidden, badOriginWrite.StatusCode);
            using var noOriginWrite = await Send(policyClient, HttpMethod.Post, "/permission/stock/42", live, ct, origin: null);
            Assert.Equal(HttpStatusCode.Forbidden, noOriginWrite.StatusCode);
            using var independentPrelogin = await policyClient.GetAsync(Session, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, independentPrelogin.StatusCode);
            var independentCookies = ReadCookies(independentPrelogin);
            using var crossedWrite = await Send(policyClient, HttpMethod.Post, "/permission/stock/42",
                new Cookies(live.Session, independentCookies.Csrf), ct);
            Assert.Equal(HttpStatusCode.Forbidden, crossedWrite.StatusCode);
            using var anonymousOptions = await Send(policyClient, HttpMethod.Options, "/permission/stock/42", null, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymousOptions.StatusCode);
            using var deniedOptions = await Send(policyClient, HttpMethod.Options, "/permission/stock/43", live, ct, csrf: false);
            Assert.Equal(HttpStatusCode.Forbidden, deniedOptions.StatusCode);
            using var allowedOptions = await Send(policyClient, HttpMethod.Options, "/permission/stock/42", live, ct, csrf: false);
            Assert.Equal(HttpStatusCode.NoContent, allowedOptions.StatusCode);
            Assert.Equal(0, Volatile.Read(ref writes));
            using var validWrite = await Send(policyClient, HttpMethod.Post, "/permission/stock/42", live, ct);
            Assert.Equal(HttpStatusCode.NoContent, validWrite.StatusCode);
            Assert.Equal(1, Volatile.Read(ref writes));
        }

        using var stale = await Send(second, HttpMethod.Get, Session, pre, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);
        using var other = await second.GetAsync(Session, ct);
        var otherCookies = ReadCookies(other);
        using var invalidHeader = await Send(second, HttpMethod.Delete, Session, live, ct, header: "not-valid");
        Assert.Equal(HttpStatusCode.Forbidden, invalidHeader.StatusCode);
        using var crossSession = await Send(second, HttpMethod.Delete, Session, new Cookies(live.Session, otherCookies.Csrf), ct);
        Assert.Equal(HttpStatusCode.Forbidden, crossSession.StatusCode);
        using var badOrigin = await Send(second, HttpMethod.Delete, Session, live, ct, origin: "https://evil.invalid");
        Assert.Equal(HttpStatusCode.Forbidden, badOrigin.StatusCode);
        using var stillValid = await Send(second, HttpMethod.Get, Session, live, ct);
        Assert.Equal(HttpStatusCode.OK, stillValid.StatusCode);

        // React deletes the readable CSRF cookie before password login. Two
        // tabs/hosts repairing the same live session must not invalidate each
        // other's responses. Keep the HttpOnly session key, omit the CSRF cookie.
        var withoutCsrf = new Cookies(live.Session, "");
        var repairs = await Task.WhenAll(
            Send(client, HttpMethod.Get, Session, withoutCsrf, ct, csrf: false),
            Send(second, HttpMethod.Get, Session, withoutCsrf, ct, csrf: false));
        foreach (var repair in repairs)
        {
            using (repair)
            {
                Assert.Equal(HttpStatusCode.OK, repair.StatusCode);
                var cookie = Assert.Single(repair.Headers.GetValues("Set-Cookie"));
                Assert.True(cookie.StartsWith("csrftoken=" + live.Csrf + ";", StringComparison.Ordinal),
                    "A repair must reissue the existing CSRF cookie, not overwrite the session key or rotate CSRF.");
            }
        }

        using var logout = await Send(second, HttpMethod.Delete, Session, live, ct);
        await AssertAnonymous(logout, "auth-logout-01", ct);
        using var replay = await Send(client, HttpMethod.Get, Session, live, ct);
        await AssertAnonymous(replay, "auth-expired-01", ct);
        using var malformed = await Send(client, HttpMethod.Get, Session, new Cookies("malformed", "malformed"), ct);
        Assert.Equal(HttpStatusCode.Unauthorized, malformed.StatusCode);

        // A new login then persisted TTL expiry, independent of logout/revoke.
        using var again = await client.GetAsync(Session, ct);
        var againCookies = ReadCookies(again);
        using var loginAgain = await Send(client, HttpMethod.Post, Login, againCookies, ct, new { username = "p0-admin", password });
        Assert.Equal(HttpStatusCode.OK, loginAgain.StatusCode);
        var expiring = ReadCookies(loginAgain);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var row = await db.AuthSessions.SingleAsync(x => x.AccountId == accountId && x.RevokedAtUtc == null, ct);
            Assert.Equal(TimeSpan.FromDays(14), row.ExpiresAtUtc - row.CreatedAtUtc);
            await db.AuthSessions.Where(x => x.SessionKeyHash == row.SessionKeyHash)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.ExpiresAtUtc, DateTimeOffset.UtcNow.AddSeconds(-1)), ct);
        }
        using var expired = await Send(second, HttpMethod.Get, Session, expiring, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);

        using var http = Client(host, https: false);
        using var deniedHttp = await http.GetAsync(Session, ct);
        Assert.Equal(HttpStatusCode.Forbidden, deniedHttp.StatusCode);
        using var developmentHost = Host(factory, postgres.GetConnectionString(), allowHttp: true);
        // TestServer does not establish a TCP peer by default. Set connection
        // metadata explicitly to distinguish a local peer from a spoofed Host.
        var local = await developmentHost.Server.SendAsync(ctx =>
        {
            ctx.Request.Method = "GET";
            ctx.Request.Scheme = "http";
            ctx.Request.Host = new HostString("localhost");
            ctx.Request.Path = Session;
            ctx.Connection.RemoteIpAddress = IPAddress.Loopback;
        }, ct);
        Assert.Equal(401, local.Response.StatusCode);
        _ = ReadCookies(local.Response.Headers["Set-Cookie"].Select(x => x!), secure: false);
        var remote = await developmentHost.Server.SendAsync(ctx =>
        {
            ctx.Request.Method = "GET";
            ctx.Request.Scheme = "http";
            ctx.Request.Host = new HostString("localhost");
            ctx.Request.Path = Session;
            ctx.Request.Headers["X-Forwarded-For"] = "127.0.0.1";
            ctx.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.1");
        }, ct);
        Assert.Equal(403, remote.Response.StatusCode);
        Assert.False(remote.Response.Headers.ContainsKey("Set-Cookie"));
        using var development = Client(developmentHost, https: false);
        using var unknownPeer = await development.GetAsync(Session, ct);
        Assert.Equal(HttpStatusCode.Forbidden, unknownPeer.StatusCode);

        // A fresh host has an independent IP budget. Every request omits
        // cookies and would otherwise allocate a persisted anonymous session.
        using var rateLimitedHost = Host(factory, postgres.GetConnectionString());
        using var rateLimited = Client(rateLimitedHost);
        await using var countScope = rateLimitedHost.Services.CreateAsyncScope();
        var countDb = countScope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
        var beforeCount = await countDb.AuthSessions.CountAsync(ct);
        for (var i = 0; i < AuthenticationSetup.SessionRequestsPerMinute; i++)
        {
            using var response = await rateLimited.GetAsync(Session, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        using var throttled = await rateLimited.GetAsync(Session, ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
        Assert.True(throttled.Headers.CacheControl?.NoStore == true);
        Assert.False(throttled.Headers.Contains("Set-Cookie"));
        Assert.Equal(beforeCount + AuthenticationSetup.SessionRequestsPerMinute,
            await countDb.AuthSessions.CountAsync(ct));
    }
}
