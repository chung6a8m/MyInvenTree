using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyInvenTree.Infrastructure.Persistence;
using Testcontainers.PostgreSql;
using Xunit;

namespace MyInvenTree.CompatibilityTests;

public sealed class OptionsMetadataContractTests
{
    private const string Route = "/api/part/";
    private static async Task<JsonNode> Body(HttpResponseMessage response, CancellationToken ct)
        => JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;

    private static async Task<JsonNode> Fixture(string name, CancellationToken ct)
        => JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures",
            "part-form", name + ".json"), ct))!["expected"]!;

    private static async Task<HttpResponseMessage> Options(HttpClient client, CancellationToken ct, object? payload = null, string route = Route)
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, route);
        if (payload is not null) request.Content = JsonContent.Create(payload);
        return await client.SendAsync(request, ct);
    }

    private static void AssertSchema(JsonNode expected, JsonNode actual, string path)
    {
        // Original P0 JS importer rounded Int64.MaxValue in these descriptors.
        // Normalize only the known max_value property; verify the exact bound in
        // the actual response, including recursively nested model_id fields.
        if (expected is JsonObject eo && actual is JsonObject ao)
        {
            Assert.Equal(eo.Select(x => x.Key).Order(), ao.Select(x => x.Key).Order());
            foreach (var (key, value) in eo)
            {
                if (key == "max_value" && value?.ToJsonString() == "9223372036854776000" &&
                    (path.EndsWith(".default_expiry", StringComparison.Ordinal) ||
                     path.EndsWith(".model_id", StringComparison.Ordinal)))
                {
                    Assert.Equal(long.MaxValue, ao[key]!.GetValue<long>());
                    continue;
                }
                if (value is not null && ao[key] is not null)
                    AssertSchema(value, ao[key]!, path + "." + key);
                else
                    Assert.True(JsonNode.DeepEquals(value, ao[key]), path + "." + key);
            }
            return;
        }
        if (expected is JsonArray ea && actual is JsonArray aa)
        {
            Assert.Equal(ea.Count, aa.Count);
            for (int index = 0; index < ea.Count; index++)
                if (ea[index] is not null && aa[index] is not null)
                    AssertSchema(ea[index]!, aa[index]!, path + "[" + index + "]");
                else
                    Assert.True(JsonNode.DeepEquals(ea[index], aa[index]), path + "[" + index + "]");
            return;
        }
        Assert.True(JsonNode.DeepEquals(expected, actual), path);
    }

    private static async Task<string> Login(HttpClient client, string username, string password, CancellationToken ct)
    {
        using var session = await client.GetAsync("/api/auth/v1/auth/session", ct);
        Assert.Equal(HttpStatusCode.Unauthorized, session.StatusCode);
        var csrf = session.Headers.GetValues("Set-Cookie").Single(x => x.StartsWith("csrftoken="))
            .Split(';')[0].Split('=', 2)[1];
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/auth/v1/auth/login")
        {
            Content = JsonContent.Create(new { username, password })
        };
        req.Headers.Add("Origin", "https://localhost");
        req.Headers.Add("X-CSRFToken", csrf);
        using var login = await client.SendAsync(req, ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return login.Headers.GetValues("Set-Cookie").Single(x => x.StartsWith("csrftoken="))
            .Split(';')[0].Split('=', 2)[1];
    }

    [Fact]
    public async Task CollectionMetadata_UsesActualSessionAndGrants_AndDoesNotMutate()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:17-bookworm")
            .WithDatabase("myinventree").WithUsername("myinventree")
            .WithPassword(Guid.NewGuid().ToString("N")).Build();
        await postgres.StartAsync(ct);
        using var root = new WebApplicationFactory<Program>();
        using var factory = root.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:MyInvenTree"] = postgres.GetConnectionString(),
                ["Authentication:PublicOrigin"] = "https://localhost",
                ["Compatibility:LabelMetadata:TemplateIds:0"] = "1",
                ["Compatibility:LabelMetadata:Profiles:0:Id"] = "00000000-0000-4000-8000-000000000001",
                ["Compatibility:LabelMetadata:Profiles:0:Name"] = "P0 test label A",
                ["Compatibility:LabelMetadata:Profiles:0:MediaWidths:0"] = "12",
                ["Compatibility:LabelMetadata:Profiles:0:MediaWidths:1"] = "18",
                ["Compatibility:LabelMetadata:Profiles:0:MediaWidths:2"] = "24",
                ["Compatibility:LabelMetadata:Profiles:0:DefaultWidth"] = "12",
                ["Compatibility:LabelMetadata:Profiles:1:Id"] = "00000000-0000-4000-8000-000000000002",
                ["Compatibility:LabelMetadata:Profiles:1:Name"] = "P0 test label B",
                ["Compatibility:LabelMetadata:Profiles:1:MediaWidths:0"] = "12",
                ["Compatibility:LabelMetadata:Profiles:1:MediaWidths:1"] = "18",
                ["Compatibility:LabelMetadata:Profiles:1:MediaWidths:2"] = "24",
                ["Compatibility:LabelMetadata:Profiles:1:DefaultWidth"] = "24"
            })));
        var password = Guid.NewGuid().ToString("N");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            await db.Database.MigrateAsync(ct);
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AuthUser>>();
            db.CatalogParts.Add(new CatalogPart { Id = 42, Name = "Persisted edit example",
                Description = "Read from PostgreSQL", InternalPartNumber = "ABC-42", Revision = "B",
                MinimumStock = 1.234567m, CreationDate = new DateOnly(2026, 12, 14) });
            await db.SaveChangesAsync(ct);
            foreach (var (username, grants) in new[] {
                ("editor", new[] { "view", "add", "change" }),
                ("reader", new[] { "view" }),
                ("restricted", Array.Empty<string>()) })
            {
                var user = new AuthUser { Username = username, NormalizedUsername = username.ToUpperInvariant(),
                    DisplayName = username, Email = username + "@example.invalid", PasswordHash = "" };
                user.PasswordHash = hasher.HashPassword(user, password);
                db.AuthUsers.Add(user);
                await db.SaveChangesAsync(ct);
                db.AuthPermissionGrants.AddRange(grants.Select(a => new AuthPermissionGrant
                    { AccountId = user.Id, Resource = "part", Action = a }));
                if (username is "editor" or "reader")
                    db.AuthPermissionGrants.Add(new AuthPermissionGrant
                        { AccountId = user.Id, Resource = "label_metadata", Action = "view" });
                // A noncanonical grant must never authorize a different numeric Part.
                if (username == "reader")
                    db.AuthPermissionGrants.Add(new AuthPermissionGrant
                        { AccountId = user.Id, Resource = "part", Action = "view", ResourceId = "042" });
                if (username == "editor")
                    foreach (var resourceId in new[] { "42", "43" })
                        db.AuthPermissionGrants.AddRange(new[] { "view", "change", "delete" }
                            .Select(a => new AuthPermissionGrant { AccountId = user.Id, Resource = "part",
                                Action = a, ResourceId = resourceId }));
                await db.SaveChangesAsync(ct);
            }
        }

        HttpClient Client() => factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });

        using var anon = Client();
        using var unauthorized = await Options(anon, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        using var editor = Client();
        using var reader = Client();
        using var restricted = Client();
        var editorCsrf = await Login(editor, "editor", password, ct);
        await Login(reader, "reader", password, ct);
        await Login(restricted, "restricted", password, ct);

        async Task<string> Snapshot()
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var sessions = await db.AuthSessions.AsNoTracking().OrderBy(x => x.SessionKeyHash)
                .Select(x => new { x.SessionKeyHash, x.CsrfTokenHash, x.AccountId, x.CreatedAtUtc,
                    x.ExpiresAtUtc, x.AuthenticatedAtUtc, x.RevokedAtUtc }).ToListAsync(ct);
            var grants = await db.AuthPermissionGrants.AsNoTracking().OrderBy(x => x.AccountId)
                .ThenBy(x => x.Resource).ThenBy(x => x.Action).ThenBy(x => x.ResourceId)
                .Select(x => new { x.AccountId, x.Resource, x.Action, x.ResourceId }).ToListAsync(ct);
            // Hash the projection in memory; never put session digests into assertion output.
            var parts = await db.CatalogParts.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
            var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { sessions, grants, parts });
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        }

        var before = await Snapshot();
        foreach (var startupRoute in new[] { "/api/settings/global/", "/api/settings/user/", "/api/generic/status/" })
        {
            using var unauthorizedStartup = await anon.GetAsync(startupRoute, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, unauthorizedStartup.StatusCode);
            using var allowedStartup = await restricted.GetAsync(startupRoute, ct);
            Assert.Equal(HttpStatusCode.OK, allowedStartup.StatusCode);
            Assert.True(allowedStartup.Headers.CacheControl?.NoStore == true);
        }
        using var global = await editor.GetAsync("/api/settings/global/", ct);
        var globalBody = (await Body(global, ct)).AsArray();
        var globalLookup = globalBody.ToDictionary(x => x!["key"]!.GetValue<string>(), x => x!);
        Assert.True(globalLookup["PART_COMPONENT"]["value"]!.GetValue<bool>());
        Assert.False(globalLookup["LABEL_ENABLE"]["value"]!.GetValue<bool>());
        Assert.False(globalLookup["STOCK_ENABLE_EXPIRY"]["value"]!.GetValue<bool>());
        Assert.All(globalBody, setting => Assert.True(setting!["read_only"]!.GetValue<bool>()));
        Assert.DoesNotContain(globalLookup.Keys, key => key.Contains("PASSWORD", StringComparison.OrdinalIgnoreCase));
        using var me = await editor.GetAsync("/api/user/me/?roles=true", ct);
        var actorId = (await Body(me, ct))["pk"]!.GetValue<long>();
        using var userSettings = await editor.GetAsync("/api/settings/user/?user=999", ct);
        var preferences = (await Body(userSettings, ct)).AsArray();
        Assert.NotEmpty(preferences);
        Assert.All(preferences, row =>
        {
            Assert.Equal(actorId, row!["user"]!.GetValue<long>());
            Assert.True(row["read_only"]!.GetValue<bool>());
        });
        Assert.Equal("YYYY-MM-DD", preferences.Single(row => row!["key"]!.GetValue<string>() == "DATE_DISPLAY_FORMAT")!["value"]!.GetValue<string>());
        using var statusResponse = await editor.GetAsync("/api/generic/status/", ct);
        var statuses = (await Body(statusResponse, ct)).AsObject();
        Assert.Equal(11, statuses.Count);
        Assert.Equal(30, statuses["StockHistoryCode"]!["values"]!.AsObject().Count);
        Assert.Equal(10, statuses["StockStatus"]!["values"]!["OK"]!["key"]!.GetValue<int>());
        Assert.Equal("success", statuses["StockStatus"]!["values"]!["OK"]!["color"]!.GetValue<string>());
        Assert.Empty(statuses["MachineStatus"]!["values"]!.AsObject());
        const string traceRoute = "/api/system-internal/observability/end";
        using var traceRequest = new HttpRequestMessage(HttpMethod.Post, traceRoute)
        { Content = JsonContent.Create(new { traceid = "00-00000000000000000000000000000001-0000000000000001-01" }) };
        traceRequest.Headers.Add("Origin", "https://localhost");
        traceRequest.Headers.Add("X-CSRFToken", editorCsrf);
        using var trace = await editor.SendAsync(traceRequest, ct);
        Assert.Equal(HttpStatusCode.OK, trace.StatusCode);
        Assert.Equal("ok", (await Body(trace, ct))["status"]!.GetValue<string>());
        using var invalidTrace = await editor.PostAsJsonAsync(traceRoute, new { traceid = "untrusted" }, ct);
        Assert.Equal(HttpStatusCode.Forbidden, invalidTrace.StatusCode);
        foreach (var chunked in new[] { false, true })
        {
            foreach (var size in new[] { 16384, 16385 })
            {
                using var oversized = new HttpRequestMessage(HttpMethod.Post, traceRoute);
                oversized.Content = chunked
                    ? new StreamContent(new NonSeekableMemoryStream(new byte[size]))
                    : new ByteArrayContent(new byte[size]);
                oversized.Headers.Add("Origin", "https://localhost");
                oversized.Headers.Add("X-CSRFToken", editorCsrf);
                if (chunked)
                {
                    oversized.Headers.TransferEncodingChunked = true;
                    Assert.Null(oversized.Content.Headers.ContentLength);
                }
                using var result = await editor.SendAsync(oversized, ct);
                Assert.Equal(size == 16384 ? HttpStatusCode.OK : HttpStatusCode.RequestEntityTooLarge,
                    result.StatusCode);
            }
        }
        using var response = await Options(editor, ct);
        var fixture = await Fixture("part-form-options-01", ct);
        Assert.Equal((HttpStatusCode)fixture["status"]!.GetValue<int>(), response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore == true);
        var body = await Body(response, ct);
        var expected = fixture["body"]!;
        foreach (var key in new[] { "name", "description", "model" })
            Assert.True(JsonNode.DeepEquals(expected[key], body[key]));
        var fields = expected["actions"]!["POST"]!.AsObject().Select(x => x.Key).ToArray();
        Assert.Equal(64, fields.Length);
        Assert.Equal(new[] { "GET", "POST", "PUT" }, body["actions"]!.AsObject().Select(x => x.Key).Order());
        foreach (var method in new[] { "GET", "POST", "PUT" })
        {
            var actual = body["actions"]![method]!.AsObject();
            Assert.Equal(fields.Order(), actual.Select(x => x.Key).Order());
            AssertSchema(expected["actions"]![method]!, actual, method);
        }

        using var forged = await Options(reader, ct, new { actor = "editor", action = "POST", id = 1, name = "untrusted" });
        Assert.Equal(HttpStatusCode.OK, forged.StatusCode);
        var readerBody = await Body(forged, ct);
        Assert.Equal("GET", Assert.Single(readerBody["actions"]!.AsObject()).Key);
        using var denied = await Options(restricted, ct, new { actor = "editor", action = "PUT" });
        var denial = await Fixture("part-form-permission-01", ct);
        Assert.Equal((HttpStatusCode)denial["status"]!.GetValue<int>(), denied.StatusCode);
        Assert.True(JsonNode.DeepEquals(denial["body"], await Body(denied, ct)));
        using var unknown = await Options(editor, ct, new { actor = "other", action = "unknown", unknown_field = true });
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
        Assert.True(JsonNode.DeepEquals(body, await Body(unknown, ct)));
        using var invalid = await Options(editor, ct, new[] { "not an object" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var detail = await editor.GetAsync("/api/part/42/", ct);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var read = await Body(detail, ct);
        Assert.Equal(42L, read["pk"]!.GetValue<long>());
        Assert.Equal("Persisted edit example", read["name"]!.GetValue<string>());
        Assert.Equal("Read from PostgreSQL", read["description"]!.GetValue<string>());
        Assert.Equal("ABC-42", read["IPN"]!.GetValue<string>());
        Assert.Equal("ABC-42 | Persisted edit example | B", read["full_name"]!.GetValue<string>());
        Assert.Equal(1.234567m, read["minimum_stock"]!.GetValue<decimal>());
        Assert.False(read.AsObject().ContainsKey("in_stock"));
        using var headRequest = new HttpRequestMessage(HttpMethod.Head, "/api/part/42/");
        using var head = await editor.SendAsync(headRequest, ct);
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.Empty(await head.Content.ReadAsByteArrayAsync(ct));
        using var noSlash = await editor.GetAsync("/api/part/42", ct);
        Assert.Equal(HttpStatusCode.NotFound, noSlash.StatusCode);
        using var detailOptions = await Options(editor, ct, new { pk = 43, actor = "restricted" }, "/api/part/42/");
        Assert.Equal(HttpStatusCode.OK, detailOptions.StatusCode);
        var metadata = await Body(detailOptions, ct);
        var detailFixture = (await Fixture("part-form-edit-options-01", ct))["body"]!;
        Assert.Equal(detailFixture["name"]!.GetValue<string>(), metadata["name"]!.GetValue<string>());
        Assert.Equal(new[] { "DELETE", "GET", "PUT" }, metadata["actions"]!.AsObject().Select(x => x.Key).Order());
        Assert.Equal(42L, metadata["actions"]!["PUT"]!["variant_of"]!["instance_filters"]!["exclude_tree"]!.GetValue<long>());
        foreach (var method in new[] { "GET", "PUT" })
        {
            var oracle = detailFixture["actions"]![method]!.DeepClone();
            Assert.Equal(60, oracle.AsObject().Count);
            Assert.Equal(1L, oracle["variant_of"]!["instance_filters"]!["exclude_tree"]!.GetValue<long>());
            oracle["variant_of"]!["instance_filters"]!["exclude_tree"] = 42L;
            AssertSchema(oracle, metadata["actions"]![method]!, "detail." + method);
        }
        Assert.Empty(metadata["actions"]!["DELETE"]!.AsObject());
        Assert.Null(metadata["actions"]!["PUT"]!["initial_stock"]);
        foreach (var query in new[] { "true", "True", "1", "yes", "ON", "ok", "false&context=true" })
        {
            using var context = await Options(editor, ct, route: "/api/part/42/?context=" + query);
            Assert.Equal(HttpStatusCode.OK, context.StatusCode);
            Assert.Empty((await Body(context, ct))["context"]!.AsObject());
        }
        foreach (var query in new[] { "false", "0", "unknown", "true&context=false" })
        {
            using var context = await Options(editor, ct, route: "/api/part/42/?context=" + query);
            Assert.Equal(HttpStatusCode.OK, context.StatusCode);
            Assert.False((await Body(context, ct)).AsObject().ContainsKey("context"));
        }
        using var aliasRead = await editor.GetAsync("/api/part/042/", ct);
        Assert.Equal(HttpStatusCode.OK, aliasRead.StatusCode);
        Assert.Equal(42L, (await Body(aliasRead, ct))["pk"]!.GetValue<long>());
        using var aliasOptions = await Options(editor, ct, route: "/api/part/042/");
        Assert.Equal(HttpStatusCode.OK, aliasOptions.StatusCode);
        Assert.True(JsonNode.DeepEquals(metadata, await Body(aliasOptions, ct)));
        using var aliasDenied = await reader.GetAsync("/api/part/042/", ct);
        Assert.Equal(HttpStatusCode.Forbidden, aliasDenied.StatusCode);
        using var aliasOptionsDenied = await Options(reader, ct, route: "/api/part/042/");
        Assert.Equal(HttpStatusCode.Forbidden, aliasOptionsDenied.StatusCode);
        using var missing = await editor.GetAsync("/api/part/43/", ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var missingOptions = await Options(editor, ct, route: "/api/part/43/");
        Assert.Equal(HttpStatusCode.OK, missingOptions.StatusCode);
        Assert.Null((await Body(missingOptions, ct))["actions"]!["PUT"]);
        using var deniedRead = await reader.GetAsync("/api/part/42/", ct);
        Assert.Equal(HttpStatusCode.Forbidden, deniedRead.StatusCode);
        using var deniedDetail = await Options(reader, ct, new { pk = 42 }, "/api/part/42/");
        Assert.Equal(HttpStatusCode.Forbidden, deniedDetail.StatusCode);
        using var anonDetail = await anon.GetAsync("/api/part/42/", ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonDetail.StatusCode);
        var labelOracle = JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "part-form", "part-form-dependent-01.json"), ct))!;
        const string labelRoute = "/api/label/print/";
        var labelForm = new JsonObject
        {
            ["plugin"] = "inventreelabelmachine", ["template"] = 1, ["items"] = new JsonArray(42)
        };
        foreach (var (suffix, labelExpected) in new[] {
            ("1", labelOracle["comparison"]!["expected"]!),
            ("2", labelOracle["expected"]!) })
        {
            labelForm["machine"] = "00000000-0000-4000-8000-00000000000" + suffix;
            using var labelResponse = await Options(editor, ct, labelForm, labelRoute);
            Assert.Equal((HttpStatusCode)labelExpected["status"]!.GetValue<int>(), labelResponse.StatusCode);
            var actual = await Body(labelResponse, ct);
            Assert.True(JsonNode.DeepEquals(labelExpected["body"]!["actions"], actual["actions"]));
            Assert.Equal("Label Print", actual["name"]!.GetValue<string>());
            Assert.Equal("OPTIONS", Assert.Single(labelResponse.Content.Headers.Allow));
        }
        labelForm.Remove("machine");
        using var defaultMachine = await Options(editor, ct, labelForm, labelRoute);
        Assert.Equal(HttpStatusCode.OK, defaultMachine.StatusCode);
        Assert.True(JsonNode.DeepEquals(labelOracle["comparison"]!["expected"]!["body"]!["actions"],
            (await Body(defaultMachine, ct))["actions"]));
        labelForm["machine"] = "00000000-0000-4000-8000-000000000099";
        using var invalidMachine = await Options(editor, ct, labelForm, labelRoute);
        Assert.Equal(HttpStatusCode.BadRequest, invalidMachine.StatusCode);
        Assert.NotNull((await Body(invalidMachine, ct))["machine"]);
        labelForm.Remove("machine");
        using var wrongItemPermission = await Options(reader, ct, labelForm, labelRoute);
        Assert.Equal(HttpStatusCode.Forbidden, wrongItemPermission.StatusCode);
        using var noLabelPermission = await Options(restricted, ct, labelForm, labelRoute);
        Assert.Equal(HttpStatusCode.Forbidden, noLabelPermission.StatusCode);
        using var anonymousLabel = await Options(anon, ct, labelForm, labelRoute);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousLabel.StatusCode);
        // Prove valid CSRF does not unlock any deferred write route; the old
        // print-only test could succeed solely because the CSRF header was missing.
        foreach (var (method, route) in new[]
        {
            (HttpMethod.Post, labelRoute), (HttpMethod.Post, Route),
            (HttpMethod.Put, Route), (HttpMethod.Patch, "/api/part/42/"),
            (HttpMethod.Put, "/api/part/42/"), (HttpMethod.Delete, "/api/part/42/"),
            (HttpMethod.Patch, "/api/settings/user/DATE_DISPLAY_FORMAT/"),
            (HttpMethod.Patch, "/api/settings/global/PART_COMPONENT/")
        })
        {
            using var write = new HttpRequestMessage(method, route)
            { Content = JsonContent.Create(labelForm) };
            write.Headers.Add("Origin", "https://localhost");
            write.Headers.Add("X-CSRFToken", editorCsrf);
            using var deniedWrite = await editor.SendAsync(write, ct);
            // Task 7 fallback authorization may reject a synthetic 405 endpoint.
            Assert.Contains(deniedWrite.StatusCode, new[] { HttpStatusCode.Forbidden,
                HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
            Assert.DoesNotContain("CSRF verification failed", await deniedWrite.Content.ReadAsStringAsync(ct));
        }
        Assert.Equal(before, await Snapshot());
    }

    private sealed class NonSeekableMemoryStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }
}
