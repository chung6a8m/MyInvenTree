using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Identity;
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

    private sealed record Cookies(string Session, string Csrf);

    private static Cookies ReadCookies(HttpResponseMessage response, bool secure = true)
    {
        var cookies = response.Headers.GetValues("Set-Cookie").ToArray();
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
                ["Authentication:AllowLoopbackHttp"] = allowHttp.ToString()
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
                DisplayName = "p0-admin", Email = "p0-admin@example.invalid", PasswordHash = "" };
            account.PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AuthUser>>().HashPassword(account, password);
            db.AuthUsers.Add(account);
            await db.SaveChangesAsync(ct);
            accountId = account.Id;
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

        // A separate HTTP host with a new service provider shares only PostgreSQL.
        using var secondHost = Host(factory, postgres.GetConnectionString());
        using var second = Client(secondHost);
        using var valid = await Send(second, HttpMethod.Get, Session, live, ct);
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.True(JsonNode.DeepEquals(loginBody, await Body(valid, ct)), "Session must survive another host instance.");
        using var check = await Send(second, HttpMethod.Get, "/auth/", live, ct);
        Assert.Equal(HttpStatusCode.OK, check.StatusCode);
        using var roles = await Send(second, HttpMethod.Get, Roles, live, ct);
        Assert.Equal(HttpStatusCode.OK, roles.StatusCode);
        var roleBody = await Body(roles, ct);
        Assert.Equal("view", roleBody["roles"]!["part"]![0]!.GetValue<string>());
        Assert.Null(roleBody["roles"]!["stock"]);
        Assert.Null(roleBody["permissions"]!["stock"]);
        using var me = await Send(second, HttpMethod.Get, Me, live, ct);
        Assert.Equal(accountId, (await Body(me, ct))["pk"]!.GetValue<long>());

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
        using var development = Client(developmentHost, https: false);
        using var local = await development.GetAsync(Session, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, local.StatusCode);
        _ = ReadCookies(local, secure: false);
    }
}
