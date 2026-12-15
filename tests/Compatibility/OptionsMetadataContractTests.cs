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
            db.CatalogParts.Add(new CatalogPart { Id = 44, Name = "Unauthorized existing Part" });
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
        // The captured root metadata is identical across anonymous and both
        // authenticated actors, independent of the permission/session store.
        JsonNode? rootMetadata = null;
        foreach (var actorClient in new[] { anon, reader, restricted, editor })
        {
            using var rootOptions = await Options(actorClient, ct, route: "/api/");
            Assert.Equal(HttpStatusCode.OK, rootOptions.StatusCode);
            Assert.False(rootOptions.Headers.Contains("Set-Cookie"));
            Assert.True(rootOptions.Headers.CacheControl?.NoStore == true);
            var rootBody = await Body(rootOptions, ct);
            if (rootMetadata is null) rootMetadata = rootBody;
            else Assert.True(JsonNode.DeepEquals(rootMetadata, rootBody));
        }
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
        Assert.Equal(36, globalBody.Count);
        Assert.True(globalLookup["PART_COMPONENT"]["value"]!.GetValue<bool>());
        Assert.False(globalLookup["LABEL_ENABLE"]["value"]!.GetValue<bool>());
        Assert.False(globalLookup["STOCK_ENABLE_EXPIRY"]["value"]!.GetValue<bool>());
        Assert.All(globalBody, setting => Assert.True(setting!["read_only"]!.GetValue<bool>()));
        Assert.DoesNotContain(globalLookup.Keys, key => key.Contains("PASSWORD", StringComparison.OrdinalIgnoreCase));
        using var me = await editor.GetAsync("/api/user/me/?roles=true", ct);
        var actorId = (await Body(me, ct))["pk"]!.GetValue<long>();
        using var userSettings = await editor.GetAsync("/api/settings/user/?user=999", ct);
        var preferences = (await Body(userSettings, ct)).AsArray();
        Assert.Equal(17, preferences.Count);
        Assert.All(preferences, row =>
        {
            Assert.Equal(actorId, row!["user"]!.GetValue<long>());
            Assert.True(row["read_only"]!.GetValue<bool>());
        });
        Assert.Equal("YYYY-MM-DD", preferences.Single(row => row!["key"]!.GetValue<string>() == "DATE_DISPLAY_FORMAT")!["value"]!.GetValue<string>());
        using var statusResponse = await editor.GetAsync("/api/generic/status/", ct);
        var statuses = (await Body(statusResponse, ct)).AsObject();
        // Independent numeric vocabulary extracted from the reviewed live
        // capture artifact 16796353238 (run 49367246545), not production replay.
        var statusOracle = JsonNode.Parse("""
            {
              "LabelPrinterStatus":{"CONNECTED":100,"UNKNOWN":101,"PRINTING":110,"WARNING":200,"NO_MEDIA":301,"PAPER_JAM":302,"DISCONNECTED":400,"ERROR":500},
              "ReturnOrderStatus":{"PENDING":10,"IN_PROGRESS":20,"ON_HOLD":25,"COMPLETE":30,"CANCELLED":40},
              "MachineStatus":{},
              "PurchaseOrderStatus":{"PENDING":10,"PLACED":20,"ON_HOLD":25,"COMPLETE":30,"CANCELLED":40,"LOST":50,"RETURNED":60},
              "StockHistoryCode":{"LEGACY":0,"CREATED":1,"EDITED":5,"ASSIGNED_SERIAL":6,"STOCK_COUNT":10,"STOCK_ADD":11,"STOCK_REMOVE":12,"STOCK_SERIALIZED":13,"RETURNED_TO_STOCK":15,"STOCK_MOVE":20,"STOCK_UPDATE":25,"INSTALLED_INTO_ASSEMBLY":30,"REMOVED_FROM_ASSEMBLY":31,"INSTALLED_CHILD_ITEM":35,"REMOVED_CHILD_ITEM":36,"SPLIT_FROM_PARENT":40,"SPLIT_CHILD_ITEM":42,"MERGED_STOCK_ITEMS":45,"DISASSEMBLED":46,"CREATED_FROM_DISASSEMBLY":47,"CONVERTED_TO_VARIANT":48,"BUILD_OUTPUT_CREATED":50,"BUILD_OUTPUT_COMPLETED":55,"BUILD_OUTPUT_REJECTED":56,"BUILD_CONSUMED":57,"SHIPPED_AGAINST_SALES_ORDER":60,"RECEIVED_AGAINST_PURCHASE_ORDER":70,"RETURNED_AGAINST_RETURN_ORDER":80,"SENT_TO_CUSTOMER":100,"RETURNED_FROM_CUSTOMER":105},
              "DataImportStatusCode":{"INITIAL":0,"MAPPING":10,"IMPORTING":20,"PROCESSING":30,"COMPLETE":40},
              "ReturnOrderLineStatus":{"PENDING":10,"RETURN":20,"REPAIR":30,"REPLACE":40,"REFUND":50,"REJECT":60},
              "TransferOrderStatus":{"PENDING":10,"ISSUED":20,"ON_HOLD":25,"COMPLETE":30,"CANCELLED":40},
              "SalesOrderStatus":{"PENDING":10,"IN_PROGRESS":15,"SHIPPED":20,"ON_HOLD":25,"COMPLETE":30,"CANCELLED":40,"LOST":50,"RETURNED":60},
              "BuildStatus":{"PENDING":10,"PRODUCTION":20,"ON_HOLD":25,"CANCELLED":30,"COMPLETE":40},
              "StockStatus":{"OK":10,"ATTENTION":50,"DAMAGED":55,"DESTROYED":60,"REJECTED":65,"LOST":70,"QUARANTINED":75,"RETURNED":85}
            }
            """)!.AsObject();
        Assert.Equal(statusOracle.Select(x => x.Key).Order(), statuses.Select(x => x.Key).Order());
        foreach (var (group, expectedValues) in statusOracle)
        {
            var actualGroup = statuses[group]!.AsObject();
            Assert.Equal(group, actualGroup["status_class"]!.GetValue<string>());
            var actualValues = actualGroup["values"]!.AsObject();
            Assert.Equal(expectedValues!.AsObject().Select(x => x.Key).Order(),
                actualValues.Select(x => x.Key).Order());
            foreach (var (key, code) in expectedValues.AsObject())
            {
                Assert.Equal(code!.GetValue<int>(), actualValues[key]!["key"]!.GetValue<int>());
                Assert.Equal(key, actualValues[key]!["name"]!.GetValue<string>());
            }
        }
        Assert.Equal(11, statuses.Count);
        Assert.Equal(87, statusOracle.Sum(x => x.Value!.AsObject().Count));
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
        var currencyChoices = globalLookup["INVENTREE_DEFAULT_CURRENCY"]["choices"]!.AsArray();
        Assert.Equal(8, currencyChoices.Count);
        Assert.True(JsonNode.DeepEquals(
            expected["actions"]!["POST"]!["price_breaks"]!["child"]!["children"]!["price_currency"]!["choices"],
            currencyChoices));
        Assert.Equal("USD", globalLookup["INVENTREE_DEFAULT_CURRENCY"]["value"]!.GetValue<string>());
        Assert.Equal(new[] { "GET", "HEAD", "OPTIONS", "POST" }, response.Content.Headers.Allow.Order().ToArray());
        Assert.Equal("application/json", Assert.Single(body["renders"]!.AsArray())!.GetValue<string>());
        Assert.Equal("application/json", Assert.Single(body["parses"]!.AsArray())!.GetValue<string>());
        foreach (var key in new[] { "name", "description", "model" })
            Assert.True(JsonNode.DeepEquals(expected[key], body[key]));
        // Explicit Task 12 stage delta: canonical fixture remains untouched.
        // Keep exact selected field schemas (except read_only on GET and the safe
        // integer bound), no bulk PUT, no advertising unimplemented effects.
        string[] scalarFields = ["name", "IPN", "description", "revision", "units", "keywords", "link",
            "active", "assembly", "component", "purchaseable", "salable", "testable", "trackable", "virtual",
            "consumable", "is_template", "locked", "default_expiry", "minimum_stock", "maximum_stock", "category",
            "pk", "creation_date", "full_name", "category_name", "category_path", "category_detail"];
        void AssertSelectedFields(JsonNode oracle, JsonNode actual, string method)
        {
            var fields = oracle.AsObject();
            var selected = fields.Where(kv => scalarFields.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value!.DeepClone());
            foreach (var field in selected.Values)
                if (method == "GET") field["read_only"] = true;
            selected["default_expiry"]["max_value"] = 9007199254740991L;
            if (method != "GET") selected["category"]["read_only"] = true; // test actor lacks Category collection view
            if (selected["category_detail"]["children"] is JsonObject children)
                foreach (var key in new[] { "default_location", "parent_default_location", "parameters", "starred" })
                    children.Remove(key);
            if (method == "POST")
            {
                var copy = actual["copy_category_parameters"]!;
                Assert.True(copy["read_only"]!.GetValue<bool>());
                Assert.False(copy["default"]!.GetValue<bool>());
                selected["copy_category_parameters"] = copy.DeepClone();
            }
            Assert.Equal(selected.Keys.Order(), actual.AsObject().Select(kv => kv.Key).Order());
            foreach (var (key, field) in selected) AssertSchema(field, actual[key]!, method + "." + key);
        }
        Assert.Equal(new[] { "GET", "POST" }, body["actions"]!.AsObject().Select(x => x.Key).Order());
        foreach (var method in new[] { "GET", "POST" })
            AssertSelectedFields(expected["actions"]![method]!, body["actions"]![method]!, method);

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
        // Assert the OPTIONS adapter's own parser/size bounds (not only the
        // disabled trace endpoint tested above). Whitespace is valid JSON.
        foreach (var chunked in new[] { false, true })
        foreach (var size in new[] { 16384, 16385 })
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(new string(' ', size - 2) + "{}");
            using var bounded = new HttpRequestMessage(HttpMethod.Options, Route);
            bounded.Content = chunked
                ? new StreamContent(new NonSeekableMemoryStream(bytes))
                : new ByteArrayContent(bytes);
            bounded.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            if (chunked)
            {
                bounded.Headers.TransferEncodingChunked = true;
                Assert.Null(bounded.Content.Headers.ContentLength);
            }
            using var result = await editor.SendAsync(bounded, ct);
            Assert.Equal(size == 16384 ? HttpStatusCode.OK : HttpStatusCode.RequestEntityTooLarge,
                result.StatusCode);
        }
        var deepJson = string.Concat(Enumerable.Repeat("{\"x\":", 40)) + "0" + new string('}', 40);
        foreach (var (payload, media, expectedStatus) in new[]
        {
            ("{invalid", "application/json", HttpStatusCode.BadRequest),
            (deepJson, "application/json", HttpStatusCode.BadRequest),
            ("{}", "text/plain", HttpStatusCode.UnsupportedMediaType)
        })
        {
            using var bad = new HttpRequestMessage(HttpMethod.Options, Route)
            {
                Content = new StringContent(payload, System.Text.Encoding.UTF8, media)
            };
            using var result = await editor.SendAsync(bad, ct);
            Assert.Equal(expectedStatus, result.StatusCode);
        }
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
        Assert.Equal(new[] { "GET", "PUT" }, metadata["actions"]!.AsObject().Select(x => x.Key).Order());
        // Active Part cannot be deleted even when an exact delete grant exists.
        foreach (var method in new[] { "GET", "PUT" })
            AssertSelectedFields(detailFixture["actions"]![method]!, metadata["actions"]![method]!, method);
        Assert.Null(metadata["actions"]!["PUT"]!["initial_stock"]);
        Assert.Null(metadata["actions"]!["PUT"]!["variant_of"]);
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
        Assert.Equal(HttpStatusCode.NotFound, aliasDenied.StatusCode);
        using var aliasOptionsDenied = await Options(reader, ct, route: "/api/part/042/");
        Assert.Equal(HttpStatusCode.NotFound, aliasOptionsDenied.StatusCode);
        using var missing = await editor.GetAsync("/api/part/43/", ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var missingOptions = await Options(editor, ct, route: "/api/part/43/");
        Assert.Equal(HttpStatusCode.NotFound, missingOptions.StatusCode);
        using var deniedRead = await reader.GetAsync("/api/part/42/", ct);
        Assert.Equal(HttpStatusCode.NotFound, deniedRead.StatusCode);
        using var deniedDetail = await Options(reader, ct, new { pk = 42 }, "/api/part/42/");
        Assert.Equal(HttpStatusCode.NotFound, deniedDetail.StatusCode);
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
        // Editor has view on 42 and nonexistent 43, but no grant for 44/45.
        // Verify every item is authorized, not merely the first authorized one.
        foreach (var items in new[] { new[] { 42, 44 }, new[] { 44, 42 }, new[] { 42, 45 } })
        {
            labelForm["items"] = new JsonArray(items.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());
            using var mixed = await Options(editor, ct, labelForm, labelRoute);
            Assert.Equal(HttpStatusCode.Forbidden, mixed.StatusCode);
        }
        foreach (var items in new[] { new[] { 42, 43 }, new[] { 42, 42 }, new[] { 0 }, Array.Empty<int>() })
        {
            labelForm["items"] = new JsonArray(items.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());
            using var invalidItems = await Options(editor, ct, labelForm, labelRoute);
            Assert.Equal(HttpStatusCode.BadRequest, invalidItems.StatusCode);
            Assert.NotNull((await Body(invalidItems, ct))["items"]);
        }
        labelForm["items"] = new JsonArray(42);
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
            if (route == Route && method == HttpMethod.Post ||
                route == "/api/part/42/")
                Assert.Equal(HttpStatusCode.BadRequest, deniedWrite.StatusCode); // invalid/unsupported payload, no mutation
            else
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
