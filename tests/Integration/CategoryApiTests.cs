using System.Globalization;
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

// Owning-task contract tests run against the real HTTP pipeline and disposable PostgreSQL.
// Initially committed without a production Category endpoint to obtain independent RED evidence.
public sealed class CategoryApiTests
{
    private const string Route = "/api/part/category/";
    private const string Resource = "partcategory";
    private const string Session = "/api/auth/v1/auth/session";
    private const string Login = "/api/auth/v1/auth/login";
    private static readonly HttpMethod Options = new("OPTIONS");
    private static readonly object SafeDelete = new { delete_parts = false, delete_child_categories = false };
    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);
    private static string Detail(long id) => Route + Id(id) + "/";
    private static async Task<JsonNode> Body(HttpResponseMessage r, CancellationToken ct) =>
        JsonNode.Parse(await r.Content.ReadAsStringAsync(ct))!;
    private static void Status(HttpStatusCode expected, HttpResponseMessage response) =>
        Assert.Equal(expected, response.StatusCode);

    [Fact]
    public async Task Lifecycle_PersistsAndGrantsOnlyViewAndChange()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var root = await f.Create(editor, new { name = "Root", description = "Root description" }, ct);
        var child = await f.Create(editor, new { name = "Child", parent = root, default_keywords = "keywords" }, ct);
        var alternate = await f.Create(editor, new { name = "Alternate", structural = true }, ct);
        // A creator never receives delete or other objects' rights automatically.
        Assert.Equal(new[] { "change", "view" }, await f.ExactActions("editor", child, ct));
        using (var denied = await f.Send(HttpMethod.Delete, Detail(child), editor, ct, SafeDelete))
            Status(HttpStatusCode.Forbidden, denied);
        using (var get = await f.Send(HttpMethod.Get, Detail(child) + "?path_detail=true", editor, ct))
        {
            Status(HttpStatusCode.OK, get);
            var row = await Body(get, ct);
            Assert.Equal("Root/Child", row["pathstring"]!.GetValue<string>());
            Assert.Equal(root, row["parent"]!.GetValue<long>());
            Assert.Equal(new[] { root, child }, row["path"]!.AsArray().Select(n => n!["pk"]!.GetValue<long>()));
        }
        using (var patch = await f.Send(HttpMethod.Patch, Detail(child), editor, ct,
            new { name = "Renamed", parent = alternate, default_keywords = (string?)null }))
            Status(HttpStatusCode.OK, patch);
        using (var get = await f.Send(HttpMethod.Get, Detail(child) + "?path_detail=true", editor, ct))
        {
            Status(HttpStatusCode.OK, get);
            var row = await Body(get, ct);
            Assert.Equal("Alternate/Renamed", row["pathstring"]!.GetValue<string>());
            Assert.Null(row["default_keywords"]);
        }
        await f.Grant("editor", "delete", child, ct);
        using (var delete = await f.Send(HttpMethod.Delete, Detail(child), editor, ct, SafeDelete))
            Status(HttpStatusCode.NoContent, delete);
        using (var missing = await f.Send(HttpMethod.Get, Detail(child), editor, ct))
            Status(HttpStatusCode.NotFound, missing);
        Assert.Empty(await f.ExactActions("editor", child, ct));
        var next = await f.Create(editor, new { name = "Next" }, ct);
        Assert.True(next > child, "Deleted identifiers must not be reused.");
    }

    [Fact]
    public async Task CollectionAndObjectVisibility_ProtectsAncestorsCountsAndHead()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var reader = await f.SignIn("reader", ct);
        var restricted = await f.SignIn("restricted", ct);
        var root = await f.Create(editor, new { name = "Visible root" }, ct);
        var hidden = await f.Create(editor, new { name = "Hidden child", parent = root }, ct);
        var grand = await f.Create(editor, new { name = "Hidden grand", parent = hidden }, ct);
        await f.Grant("reader", "view", grand, ct);
        using (var list = await f.Send(HttpMethod.Get, Route + "?cascade=true&limit=20", reader, ct))
        {
            Status(HttpStatusCode.OK, list);
            var body = await Body(list, ct);
            Assert.Equal(0, body["count"]!.GetValue<int>());
            Assert.Empty(body["results"]!.AsArray());
        }
        await f.Grant("reader", "view", root, ct);
        using (var list = await f.Send(HttpMethod.Get, Route + "?cascade=true&limit=20", reader, ct))
        {
            Status(HttpStatusCode.OK, list);
            var body = await Body(list, ct);
            Assert.Equal(1, body["count"]!.GetValue<int>());
            var row = Assert.Single(body["results"]!.AsArray())!;
            Assert.Equal(root, row["pk"]!.GetValue<long>());
            Assert.Equal(0, row["subcategories"]!.GetValue<int>());
        }
        using (var tree = await f.Send(HttpMethod.Get, Route + "tree/?search=Hidden&expand_to=" + Id(grand), reader, ct))
        {
            Status(HttpStatusCode.OK, tree);
            Assert.Empty((await Body(tree, ct)).AsArray());
        }
        using (var head = await f.Send(HttpMethod.Head, Detail(root), reader, ct))
        {
            Status(HttpStatusCode.OK, head);
            Assert.Empty(await head.Content.ReadAsByteArrayAsync(ct));
        }
        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Head, Options })
        {
            using var denied = await f.Send(method, Detail(grand), reader, ct);
            Status(HttpStatusCode.NotFound, denied);
            using var forbidden = await f.Send(method, Detail(root), restricted, ct);
            Status(HttpStatusCode.Forbidden, forbidden);
        }
        using (var meta = await f.Send(Options, Detail(root) + "?context=true", reader, ct))
        {
            Status(HttpStatusCode.OK, meta);
            var actions = (await Body(meta, ct))["actions"]!.AsObject();
            Assert.Equal(new[] { "GET" }, actions.Select(x => x.Key).OrderBy(x => x));
        }
        using (var noCsrf = await f.Send(HttpMethod.Patch, Detail(root), editor, ct, new { name = "Forged" }, csrf: false))
            Status(HttpStatusCode.Forbidden, noCsrf);
        using (var noWrite = await f.Send(HttpMethod.Patch, Detail(root), reader, ct, new { name = "Forged" }))
            Status(HttpStatusCode.Forbidden, noWrite);
        using (var anon = await f.Send(HttpMethod.Get, Route, null, ct))
            Status(HttpStatusCode.Unauthorized, anon);
    }

    [Fact]
    public async Task Query_RespectsTreeAliasesPageTiesAndIntersectingFilters()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var rootZ = await f.Create(editor, new { name = "Z root" }, ct);
        var rootA = await f.Create(editor, new { name = "A root" }, ct);
        var leafA = await f.Create(editor, new { name = "A leaf", parent = rootZ }, ct);
        var leafZ = await f.Create(editor, new { name = "Z leaf", parent = rootA }, ct);
        var same1 = await f.Create(editor, new { name = "Same", parent = rootZ }, ct);
        var same2 = await f.Create(editor, new { name = "Same", parent = rootA }, ct);
        using (var tree = await f.Send(HttpMethod.Get, Route + "tree/?ordering=level", editor, ct))
        {
            Status(HttpStatusCode.OK, tree);
            Assert.Equal(new[] { rootA, rootZ, leafA, same1, same2, leafZ },
                (await Body(tree, ct)).AsArray().Select(n => n!["pk"]!.GetValue<long>()));
        }
        foreach (var (order, expected) in new[] { ("name", new[] { same1, same2 }), ("-name", new[] { same2, same1 }) })
            for (var offset = 0; offset < 2; offset++)
            {
                using var page = await f.Send(HttpMethod.Get,
                    Route + "?cascade=true&name=Same&ordering=" + order + "&limit=1&offset=" + offset, editor, ct);
                Status(HttpStatusCode.OK, page);
                var body = await Body(page, ct);
                Assert.Equal(2, body["count"]!.GetValue<int>());
                Assert.Equal(expected[offset], Assert.Single(body["results"]!.AsArray())!["pk"]!.GetValue<long>());
                Assert.Equal(offset == 0, body["next"] is not null);
                Assert.Equal(offset == 1, body["previous"] is not null);
            }
        using (var intersection = await f.Send(HttpMethod.Get,
            Route + "?parent=" + Id(rootZ) + "&top_level=true&cascade=false", editor, ct))
        {
            Status(HttpStatusCode.OK, intersection);
            Assert.Empty((await Body(intersection, ct)).AsArray());
        }
        using (var unsupported = await f.Send(HttpMethod.Get, Route + "?starred=true", editor, ct))
        {
            Status(HttpStatusCode.BadRequest, unsupported);
            Assert.NotNull((await Body(unsupported, ct))["starred"]);
        }
    }

    [Fact]
    public async Task ReferencedCategory_RestrictsStructuralAndDeleteAndHidesUnseenPartCounts()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var reader = await f.SignIn("reader", ct);
        var root = await f.Create(editor, new { name = "Referenced root" }, ct);
        var child = await f.Create(editor, new { name = "Referenced child", parent = root }, ct);
        await f.SeedVisiblePart(child, "editor", ct);
        await f.Grant("reader", "view", root, ct);
        await f.Grant("reader", "view", child, ct);
        await f.Grant("editor", "delete", child, ct);
        using (var visible = await f.Send(HttpMethod.Get, Detail(root), editor, ct))
        {
            Status(HttpStatusCode.OK, visible);
            Assert.Equal(1, (await Body(visible, ct))["part_count"]!.GetValue<int>());
        }
        using (var hiddenCount = await f.Send(HttpMethod.Get, Detail(root), reader, ct))
        {
            Status(HttpStatusCode.OK, hiddenCount);
            Assert.Equal(0, (await Body(hiddenCount, ct))["part_count"]!.GetValue<int>());
        }
        using (var structuralParent = await f.Send(HttpMethod.Patch, Detail(root), editor, ct, new { structural = true }))
            Status(HttpStatusCode.OK, structuralParent);
        using (var structuralChild = await f.Send(HttpMethod.Patch, Detail(child), editor, ct, new { structural = true }))
            Status(HttpStatusCode.BadRequest, structuralChild);
        using (var delete = await f.Send(HttpMethod.Delete, Detail(child), editor, ct, SafeDelete))
            Status(HttpStatusCode.BadRequest, delete);
        using var retained = await f.Send(HttpMethod.Get, Detail(child), editor, ct);
        Status(HttpStatusCode.OK, retained);
        var row = await Body(retained, ct);
        Assert.False(row["structural"]!.GetValue<bool>());
        Assert.Equal(1, row["part_count"]!.GetValue<int>());
    }

    [Fact]
    public async Task InvalidBody_PreservesAuthorizationAndHiddenObjectPrecedence()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var reader = await f.SignIn("reader", ct);
        var restricted = await f.SignIn("restricted", ct);
        var root = await f.Create(editor, new { name = "Visible only to editor" }, ct);
        // A JSON string rather than an object must not reveal hidden existence.
        using (var hidden = await f.Send(HttpMethod.Patch, Detail(root), reader, ct, "invalid body"))
            Status(HttpStatusCode.NotFound, hidden);
        using (var denied = await f.Send(HttpMethod.Patch, Detail(root), restricted, ct, "invalid body"))
            Status(HttpStatusCode.Forbidden, denied);
        await f.Grant("reader", "view", root, ct);
        using (var noWrite = await f.Send(HttpMethod.Patch, Detail(root), reader, ct, "invalid body"))
            Status(HttpStatusCode.Forbidden, noWrite);
        using (var malformed = await f.Send(HttpMethod.Patch, Detail(root), editor, ct, "invalid body"))
        {
            Status(HttpStatusCode.BadRequest, malformed);
            Assert.NotNull((await Body(malformed, ct))["non_field_errors"]);
        }
        using var unchanged = await f.Send(HttpMethod.Get, Detail(root), editor, ct);
        Status(HttpStatusCode.OK, unchanged);
        Assert.Equal("Visible only to editor", (await Body(unchanged, ct))["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task Hierarchy_RejectsCyclesDuplicatesAndDestructiveFlags()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var root = await f.Create(editor, new { name = "Root" }, ct);
        var child = await f.Create(editor, new { name = "Child", parent = root }, ct);
        var alternate = await f.Create(editor, new { name = "Alternate" }, ct);
        _ = await f.Create(editor, new { name = "Child", parent = alternate }, ct);
        _ = await f.Create(editor, new { name = "child", parent = root }, ct);
        using (var duplicate = await f.Send(HttpMethod.Post, Route, editor, ct, new { name = "Child", parent = root }))
            Status(HttpStatusCode.BadRequest, duplicate);
        using (var duplicate = await f.Send(HttpMethod.Post, Route, editor, ct, new { name = "Root" }))
            Status(HttpStatusCode.BadRequest, duplicate);
        using (var cycle = await f.Send(HttpMethod.Patch, Detail(root), editor, ct, new { parent = child }))
        {
            Status(HttpStatusCode.BadRequest, cycle);
            Assert.NotNull((await Body(cycle, ct))["parent"]);
        }
        await f.Grant("editor", "delete", root, ct);
        await f.Grant("editor", "delete", alternate, ct);
        foreach (var flags in new[] { SafeDelete, new { delete_parts = true, delete_child_categories = false },
            new { delete_parts = false, delete_child_categories = true }, new { delete_parts = true, delete_child_categories = true } })
        {
            using var refused = await f.Send(HttpMethod.Delete, Detail(root), editor, ct, flags);
            Status(HttpStatusCode.BadRequest, refused);
        }
        using (var detail = await f.Send(HttpMethod.Get, Detail(child), editor, ct))
        {
            Status(HttpStatusCode.OK, detail);
            Assert.Equal(root, (await Body(detail, ct))["parent"]!.GetValue<long>());
        }
        using (var partWrite = await f.Send(HttpMethod.Post, "/api/part/", editor, ct, new { name = "Not Task 11" }))
            Assert.False(partWrite.IsSuccessStatusCode);
    }

    [Fact]
    public async Task ConcurrentConflicts_NeverCommitBothCyclesOrDuplicates()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var a = await f.Create(editor, new { name = "A" }, ct);
        var b = await f.Create(editor, new { name = "B" }, ct);
        // Two authenticated accounts ensure the tree lock, not only account locking, is exercised.
        var second = await f.SignIn("second", ct);
        foreach (var pk in new[] { a, b })
            foreach (var action in new[] { "view", "change" })
                await f.Grant("second", action, pk, ct);
        var moves = await Task.WhenAll(
            f.Send(HttpMethod.Patch, Detail(a), editor, ct, new { parent = b }),
            f.Send(HttpMethod.Patch, Detail(b), second, ct, new { parent = a }));
        try
        {
            Assert.Single(moves.Where(x => x.StatusCode == HttpStatusCode.OK));
            Assert.Single(moves.Where(x => x.StatusCode == HttpStatusCode.BadRequest));
        }
        finally { foreach (var response in moves) response.Dispose(); }
        using (var tree = await f.Send(HttpMethod.Get, Route + "tree/", editor, ct))
        {
            Status(HttpStatusCode.OK, tree);
            var rows = (await Body(tree, ct)).AsArray();
            Assert.Equal(2, rows.Count);
            Assert.Single(rows.Where(r => r!["parent"] is null));
        }
        var duplicates = await Task.WhenAll(
            f.Send(HttpMethod.Post, Route, editor, ct, new { name = "Same" }),
            f.Send(HttpMethod.Post, Route, second, ct, new { name = "Same" }));
        try
        {
            Assert.Single(duplicates.Where(x => x.StatusCode == HttpStatusCode.Created));
            Assert.Single(duplicates.Where(x => x.StatusCode == HttpStatusCode.BadRequest));
        }
        finally { foreach (var response in duplicates) response.Dispose(); }
    }

    [Fact]
    public async Task ParentDeleteRacingChildCreate_CannotLeaveOrphans()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var second = await f.SignIn("second", ct);
        var parent = await f.Create(editor, new { name = "Parent" }, ct);
        await f.Grant("editor", "delete", parent, ct);
        await f.Grant("second", "view", parent, ct);
        await f.Grant("second", "change", parent, ct);
        var responses = await Task.WhenAll(
            f.Send(HttpMethod.Delete, Detail(parent), editor, ct, SafeDelete),
            f.Send(HttpMethod.Post, Route, second, ct, new { name = "Child", parent }));
        try
        {
            var delete = responses[0].StatusCode;
            var create = responses[1].StatusCode;
            if (delete == HttpStatusCode.NoContent)
                Assert.Contains(create, new[] { HttpStatusCode.BadRequest, HttpStatusCode.NotFound });
            else
            {
                Assert.Equal(HttpStatusCode.BadRequest, delete);
                Assert.Equal(HttpStatusCode.Created, create);
            }
            using var tree = await f.Send(HttpMethod.Get, Route + "tree/", second, ct);
            Status(HttpStatusCode.OK, tree);
            var rows = (await Body(tree, ct)).AsArray();
            var visibleIds = rows.Select(row => row!["pk"]!.GetValue<long>()).ToHashSet();
            Assert.All(rows, row =>
            {
                if (row!["parent"] is JsonNode parentNode)
                    Assert.Contains(parentNode.GetValue<long>(), visibleIds);
            });
        }
        finally { foreach (var response in responses) response.Dispose(); }
    }

    [Fact]
    public async Task OfflineGrantManager_RevocationLinearizesWithMutationAndAudits()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var root = await f.Create(editor, new { name = "Grant race" }, ct);
        Assert.Equal(new[] { "change", "view" }, await f.ExactActions("editor", root, ct));
        Assert.True(await f.ManageGrant("second", "editor", "delete", root, true, ct));
        Assert.False(await f.ManageGrant("second", "editor", "delete", root, true, ct));
        var revoke = f.ManageGrant("second", "editor", "change", root, false, ct);
        var mutation = f.Send(HttpMethod.Patch, Detail(root), editor, ct, new { name = "Concurrent name" });
        await Task.WhenAll(revoke, mutation);
        Assert.True(await revoke);
        using var response = await mutation;
        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Forbidden });
        using var after = await f.Send(HttpMethod.Get, Detail(root), editor, ct);
        Status(HttpStatusCode.OK, after);
        Assert.Equal(response.StatusCode == HttpStatusCode.OK ? "Concurrent name" : "Grant race",
            (await Body(after, ct))["name"]!.GetValue<string>());
        using var denied = await f.Send(HttpMethod.Patch, Detail(root), editor, ct, new { name = "After revoke" });
        Status(HttpStatusCode.Forbidden, denied);
        Assert.Equal(new[] { "grant", "revoke" }, await f.GrantAudit(root, ct));
        Assert.Equal(new[] { "delete", "view" }, await f.ExactActions("editor", root, ct));
    }

    private sealed record Cookies(string SessionKey, string CsrfToken);
    private sealed class Scenario : IAsyncDisposable
    {
        private readonly PostgreSqlContainer postgres;
        private readonly WebApplicationFactory<Program> factory;
        private readonly WebApplicationFactory<Program> host;
        private readonly HttpClient client;
        private readonly string password = Guid.NewGuid().ToString("N");
        private Scenario(PostgreSqlContainer postgres)
        {
            this.postgres = postgres;
            factory = new WebApplicationFactory<Program>();
            host = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:MyInvenTree"] = postgres.GetConnectionString(),
                    ["Authentication:PublicOrigin"] = "https://localhost"
                })));
            client = host.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = false
            });
        }
        public static async Task<Scenario> Start(CancellationToken ct)
        {
            var db = new PostgreSqlBuilder("postgres:17-bookworm").WithDatabase("myinventree")
                .WithUsername("myinventree").WithPassword(Guid.NewGuid().ToString("N")).Build();
            await db.StartAsync(ct);
            var scenario = new Scenario(db);
            try
            {
                await using var scope = scenario.host.Services.CreateAsyncScope();
                var context = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
                await context.Database.MigrateAsync(ct);
                var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AuthUser>>();
                foreach (var username in new[] { "editor", "second", "reader", "restricted" })
                {
                    var account = new AuthUser { Username = username, NormalizedUsername = username.ToUpperInvariant(),
                        DisplayName = username, Email = username + "@example.invalid", PasswordHash = "",
                        IsStaff = username == "restricted", IsSuperuser = username == "restricted" };
                    account.PasswordHash = hasher.HashPassword(account, scenario.password);
                    context.AuthUsers.Add(account);
                    await context.SaveChangesAsync(ct);
                    var actions = username is "editor" or "second" ? new[] { "view", "add", "change", "delete" } :
                        username == "reader" ? new[] { "view" } : Array.Empty<string>();
                    foreach (var action in actions)
                        context.AuthPermissionGrants.Add(new AuthPermissionGrant
                        { AccountId = account.Id, Resource = Resource, Action = action });
                }
                await context.SaveChangesAsync(ct);
                return scenario;
            }
            catch { await scenario.DisposeAsync(); throw; }
        }
        public async Task<Cookies> SignIn(string username, CancellationToken ct)
        {
            using var pre = await Send(HttpMethod.Get, Session, null, ct);
            Status(HttpStatusCode.Unauthorized, pre);
            using var login = await Send(HttpMethod.Post, Login, ReadCookies(pre), ct, new { username, password });
            Status(HttpStatusCode.OK, login);
            return ReadCookies(login);
        }
        private static Cookies ReadCookies(HttpResponseMessage response)
        {
            var cookies = response.Headers.GetValues("Set-Cookie").ToArray();
            string Value(string key) => Assert.Single(cookies.Where(x => x.StartsWith(key + "=", StringComparison.Ordinal)))
                .Split(';')[0].Split('=', 2)[1];
            return new Cookies(Value("sessionid"), Value("csrftoken"));
        }
        public async Task<HttpResponseMessage> Send(HttpMethod method, string path, Cookies? cookies,
            CancellationToken ct, object? payload = null, bool csrf = true)
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.TryAddWithoutValidation("Origin", "https://localhost");
            if (cookies is not null)
            {
                request.Headers.TryAddWithoutValidation("Cookie", "sessionid=" + cookies.SessionKey + "; csrftoken=" + cookies.CsrfToken);
                if (csrf) request.Headers.TryAddWithoutValidation("X-CSRFToken", cookies.CsrfToken);
            }
            if (payload is not null) request.Content = JsonContent.Create(payload);
            return await client.SendAsync(request, ct);
        }
        public async Task<long> Create(Cookies actor, object body, CancellationToken ct)
        {
            using var response = await Send(HttpMethod.Post, Route, actor, ct, body);
            Status(HttpStatusCode.Created, response);
            return (await Body(response, ct))["pk"]!.GetValue<long>();
        }
        // Synthetic fixture setup only, not the production grant management path.
        public async Task Grant(string username, string action, long pk, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var account = await db.AuthUsers.SingleAsync(x => x.Username == username, ct);
            db.AuthPermissionGrants.Add(new AuthPermissionGrant
            { AccountId = account.Id, Resource = Resource, Action = action, ResourceId = Id(pk) });
            await db.SaveChangesAsync(ct);
        }
        // Synthetic referenced Part; Task 12 HTTP writes remain disabled.
        public async Task SeedVisiblePart(long categoryId, string username, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var accountId = await db.AuthUsers.Where(x => x.Username == username).Select(x => x.Id).SingleAsync(ct);
            var part = new CatalogPart { Name = "Synthetic referenced Part", CategoryId = categoryId };
            db.CatalogParts.Add(part);
            await db.SaveChangesAsync(ct);
            db.AuthPermissionGrants.AddRange(
                new AuthPermissionGrant { AccountId = accountId, Resource = "part", Action = "view" },
                new AuthPermissionGrant { AccountId = accountId, Resource = "part", Action = "view", ResourceId = Id(part.Id) });
            await db.SaveChangesAsync(ct);
        }
        public async Task<bool> ManageGrant(string op, string recipient, string action, long pk, bool enabled, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var opId = await db.AuthUsers.Where(u => u.Username == op).Select(u => u.Id).SingleAsync(ct);
            var recipientId = await db.AuthUsers.Where(u => u.Username == recipient).Select(u => u.Id).SingleAsync(ct);
            return await new MyInvenTree.Infrastructure.Security.CategoryGrantManager(db, TimeProvider.System)
                .SetAsync(opId, recipientId, action, pk, enabled, ct);
        }
        public async Task<string[]> GrantAudit(long pk, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var id = Id(pk);
            return await db.CatalogAuditEvents.Where(a => a.Resource == Resource && a.ResourceId == id &&
                (a.Operation == "grant" || a.Operation == "revoke")).OrderBy(a => a.Id)
                .Select(a => a.Operation).ToArrayAsync(ct);
        }
        public async Task<string[]> ExactActions(string username, long pk, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var account = await db.AuthUsers.SingleAsync(x => x.Username == username, ct);
            var id = Id(pk);
            return await db.AuthPermissionGrants.Where(x => x.AccountId == account.Id && x.Resource == Resource && x.ResourceId == id)
                .OrderBy(x => x.Action).Select(x => x.Action).ToArrayAsync(ct);
        }
        public async ValueTask DisposeAsync()
        {
            client.Dispose();
            await host.DisposeAsync();
            await factory.DisposeAsync();
            await postgres.DisposeAsync();
        }
    }
}
