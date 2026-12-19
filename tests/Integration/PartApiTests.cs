using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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

// First independent RED tests for owner-approved stage boundaries and the real
// PostgreSQL/HTTP pipeline. No fixture replay, no production changes in this commit.
// Owning-task capture may refine serializer-specific expectations in later tests.
public sealed class PartApiTests
{
    private const string Route = "/api/part/";
    private const string Session = "/api/auth/v1/auth/session";
    private const string Login = "/api/auth/v1/auth/login";
    private const string Resource = "part";
    private static readonly HttpMethod Options = new("OPTIONS");
    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);
    private static string Detail(long id) => Route + Id(id) + "/";
    private static async Task<JsonNode> Body(HttpResponseMessage response, CancellationToken ct) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;
    private static void Status(HttpStatusCode expected, HttpResponseMessage response) =>
        Assert.Equal(expected, response.StatusCode);

    [Fact]
    public async Task CreateEditSearchDelete_PersistsAndProvisionsExactGrants()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var category = await f.SeedCategory("Visible category", "editor", ct);
        var pk = await f.Create(editor, new
        {
            name = "Part T12 lifecycle", IPN = "T12-LIFE", revision = "A", category,
            description = "First description", units = "pcs", purchaseable = true,
            copy_category_parameters = false
        }, ct);
        Assert.Equal(new[] { "change", "view" }, await f.ExactActions("editor", pk, ct));
        var saved = await f.Persisted(pk, ct);
        Assert.NotNull(saved);
        Assert.Equal(category, saved.CategoryId);
        Assert.Equal("T12-LIFE", saved.InternalPartNumber);
        using (var read = await f.Send(HttpMethod.Get, Detail(pk), editor, ct))
        {
            Status(HttpStatusCode.OK, read);
            Assert.Equal(category, (await Body(read, ct))["category"]!.GetValue<long>());
        }
        using (var edit = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct,
            new { name = "Part T12 renamed", revision = "B", description = "Edited description" }))
            Status(HttpStatusCode.OK, edit);
        saved = await f.Persisted(pk, ct);
        Assert.NotNull(saved);
        Assert.Equal("Part T12 renamed", saved.Name);
        Assert.Equal("B", saved.Revision);
        Assert.Equal("T12-LIFE", saved.InternalPartNumber);
        Assert.Equal(category, saved.CategoryId);
        // Search after a separate real login, not the response of the mutation.
        var fresh = await f.SignIn("editor", ct);
        using (var list = await f.Send(HttpMethod.Get, Route + "?search=T12%20renamed&category=" + Id(category) + "&cascade=false&limit=1", fresh, ct))
        {
            Status(HttpStatusCode.OK, list);
            var body = await Body(list, ct);
            Assert.Equal(1, body["count"]!.GetValue<int>());
            Assert.Equal(pk, Assert.Single(body["results"]!.AsArray())!["pk"]!.GetValue<long>());
        }
        using (var denied = await f.Send(HttpMethod.Delete, Detail(pk), fresh, ct))
            Status(HttpStatusCode.Forbidden, denied);
        await f.Grant("editor", "delete", pk, ct);
        using (var active = await f.Send(HttpMethod.Delete, Detail(pk), fresh, ct))
            Status(HttpStatusCode.BadRequest, active);
        using (var inactive = await f.Send(HttpMethod.Patch, Detail(pk), fresh, ct, new { active = false }))
            Status(HttpStatusCode.OK, inactive);
        using (var delete = await f.Send(HttpMethod.Delete, Detail(pk), fresh, ct))
            Status(HttpStatusCode.NoContent, delete);
        Assert.Null(await f.Persisted(pk, ct));
        Assert.Empty(await f.ExactActions("editor", pk, ct));
        using var gone = await f.Send(HttpMethod.Get, Detail(pk), fresh, ct);
        Status(HttpStatusCode.NotFound, gone);
    }

    [Fact]
    public async Task CollectionAndDetail_HideUnauthorizedPartAndCategoryAncestorsBeforePaging()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var root = await f.SeedCategory("Hidden root", "editor", ct);
        var child = await f.SeedCategory("Visible child with hidden ancestor", "reader", ct, root);
        var hidden = await f.SeedPart("Part T12 hidden", child, "reader", ct);
        var visible = await f.SeedPart("Part T12 visible", null, "reader", ct);
        _ = await f.SeedPart("Part T12 ungranted", null, "editor", ct);
        var reader = await f.SignIn("reader", ct);
        using (var list = await f.Send(HttpMethod.Get, Route + "?search=T12&limit=1", reader, ct))
        {
            Status(HttpStatusCode.OK, list);
            var body = await Body(list, ct);
            Assert.Equal(1, body["count"]!.GetValue<int>());
            Assert.Equal(visible, Assert.Single(body["results"]!.AsArray())!["pk"]!.GetValue<long>());
            Assert.Null(body["next"]);
        }
        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Head, Options })
        {
            using var denied = await f.Send(method, Detail(hidden), reader, ct);
            Status(HttpStatusCode.NotFound, denied);
        }
        using (var detail = await f.Send(HttpMethod.Get, Detail(visible), reader, ct))
            Status(HttpStatusCode.OK, detail);
        using (var forbidden = await f.Send(HttpMethod.Get, Route, await f.SignIn("restricted", ct), ct))
            Status(HttpStatusCode.Forbidden, forbidden);
        using var anon = await f.Send(HttpMethod.Get, Route, null, ct);
        Status(HttpStatusCode.Unauthorized, anon);
    }

    [Fact]
    public async Task UnsupportedCrossModuleEffects_RejectAtomicallyEvenWhenCalledDirectly()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var before = await f.Counts(ct);
        var requests = new object[]
        {
            new { name = "Part T12 stock", initial_stock = new { quantity = 1 } },
            new { name = "Part T12 supplier", initial_supplier = new { supplier = 1, sku = "X" } },
            new { name = "Part T12 duplicate", duplicate = new { original = 1, copy_bom = true } },
            new { name = "Part T12 revision", revision_of = 1, revision = "A" },
            new { name = "Part T12 variant", variant_of = 1 },
            new { name = "Part T12 location", default_location = 1 }
        };
        foreach (var request in requests)
        {
            using var rejected = await f.Send(HttpMethod.Post, Route, editor, ct, request);
            Status(HttpStatusCode.BadRequest, rejected);
            Assert.Equal(before, await f.Counts(ct));
        }
    }

    [Fact]
    public async Task Create_RejectsStructuralHiddenAndMissingCategoriesAndInvalidName()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var structural = await f.SeedCategory("Structural", "editor", ct, structural: true);
        var hidden = await f.SeedCategory("Hidden", "second", ct);
        var before = await f.Counts(ct);
        foreach (var category in new[] { structural, hidden, 2147483647L })
        {
            using var invalid = await f.Send(HttpMethod.Post, Route, editor, ct,
                new { name = "Part T12 invalid category", category, copy_category_parameters = false });
            Status(HttpStatusCode.BadRequest, invalid);
            Assert.NotNull((await Body(invalid, ct))["category"]);
            Assert.Equal(before, await f.Counts(ct));
        }
        using var invalidName = await f.Send(HttpMethod.Post, Route, editor, ct,
            new { name = " ", copy_category_parameters = false });
        Status(HttpStatusCode.BadRequest, invalidName);
        Assert.NotNull((await Body(invalidName, ct))["name"]);
        Assert.Equal(before, await f.Counts(ct));
    }

    [Fact]
    public async Task ConcurrentDuplicateTuple_OnlyOnePartAndCreatorGrantSetCommits()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var second = await f.SignIn("second", ct);
        var payload = new { name = "Part T12 duplicate tuple", IPN = "T12-DUP", revision = "A",
            copy_category_parameters = false };
        var pending = new[] { f.Send(HttpMethod.Post, Route, editor, ct, payload),
                              f.Send(HttpMethod.Post, Route, second, ct, payload) };
        var results = await Task.WhenAll(pending);
        try
        {
            var success = Assert.Single(results.Where(r => r.StatusCode == HttpStatusCode.Created));
            Assert.Single(results.Where(r => r.StatusCode == HttpStatusCode.BadRequest));
            var pk = (await Body(success, ct))["pk"]!.GetValue<long>();
            Assert.Equal(1, (await f.Counts(ct)).Parts);
            var winner = ReferenceEquals(success, results[0]) ? "editor" : "second";
            var loser = winner == "editor" ? "second" : "editor";
            Assert.Equal(new[] { "change", "view" }, await f.ExactActions(winner, pk, ct));
            Assert.Empty(await f.ExactActions(loser, pk, ct));
        }
        finally { foreach (var result in results) result.Dispose(); }
    }

    [Fact]
    public async Task Update_ValidatesAuthorizationCsrfAndPayloadWithoutPartialMutation()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var pk = await f.SeedPart("Part T12 original", null, "editor", ct);
        await f.Grant("editor", "change", pk, ct);
        await f.Grant("reader", "view", pk, ct);
        var editor = await f.SignIn("editor", ct);
        var reader = await f.SignIn("reader", ct);
        var second = await f.SignIn("second", ct);
        var before = await f.Counts(ct);
        using (var hidden = await f.Send(HttpMethod.Patch, Detail(pk), second, ct, "invalid body"))
            Status(HttpStatusCode.NotFound, hidden);
        using (var denied = await f.Send(HttpMethod.Patch, Detail(pk), reader, ct, new { name = "Forbidden" }))
            Status(HttpStatusCode.Forbidden, denied);
        using (var csrf = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct, new { name = "Forged" }, csrf: false))
            Status(HttpStatusCode.Forbidden, csrf);
        using (var invalid = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct,
            new { name = "Must roll back", category = 2147483647 }))
            Status(HttpStatusCode.BadRequest, invalid);
        Assert.Equal("Part T12 original", (await f.Persisted(pk, ct))!.Name);
        Assert.Equal(before, await f.Counts(ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IpnPolicy_RespectsDistinctTupleAndCaseInsensitiveUniqueSetting(bool unique)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct, unique);
        var editor = await f.SignIn("editor", ct);
        var second = await f.SignIn("second", ct);
        var first = await f.Create(editor, new { name = "First", IPN = "T12-IPN", revision = "A" }, ct);
        using (var duplicate = await f.Send(HttpMethod.Post, Route, editor, ct, new { name = "First", IPN = "T12-IPN", revision = "A" }))
            Status(HttpStatusCode.BadRequest, duplicate);
        using (var caseVariant = await f.Send(HttpMethod.Post, Route, second, ct,
            new { name = "Second", IPN = " t12-ipn " }))
            Status(unique ? HttpStatusCode.BadRequest : HttpStatusCode.Created, caseVariant);
        Assert.Equal("T12-IPN", (await f.Persisted(first, ct))!.InternalPartNumber);
        _ = await f.Create(editor, new { name = "Blank", IPN = "", revision = (string?)null }, ct);
        _ = await f.Create(editor, new { name = "Blank", IPN = "", revision = (string?)null }, ct);
        var p = new { name = "Race one", IPN = "RACE-T12" };
        var q = new { name = "Race two", IPN = "race-t12" };
        var responses = await Task.WhenAll(f.Send(HttpMethod.Post, Route, editor, ct, p),
            f.Send(HttpMethod.Post, Route, second, ct, q));
        try
        {
            Assert.Equal(unique ? 1 : 2, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
            if (unique) Assert.Single(responses.Where(r => r.StatusCode == HttpStatusCode.BadRequest));
        }
        finally { foreach (var response in responses) response.Dispose(); }
    }

    [Fact]
    public async Task Lifecycle_Metadata_NullAndLockStateAreEnforced()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var pk = await f.Create(editor, new { name = "Lockable", IPN = "LOCK", revision = "A", units = "pcs" }, ct);
        await f.Grant("editor", "delete", pk, ct);
        using (var options = await f.Send(Options, Detail(pk), editor, ct))
        {
            Status(HttpStatusCode.OK, options);
            var actions = (await Body(options, ct))["actions"]!.AsObject();
            Assert.Contains("PUT", actions.Select(a => a.Key));
            Assert.DoesNotContain("DELETE", actions.Select(a => a.Key));
        }
        using (var patch = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct,
            new { active = false, locked = true, revision = (string?)null, units = (string?)null }))
            Status(HttpStatusCode.OK, patch);
        using (var lockedEdit = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct, new { description = "Edited while locked" }))
            Status(HttpStatusCode.OK, lockedEdit);
        using (var delete = await f.Send(HttpMethod.Delete, Detail(pk), editor, ct)) Status(HttpStatusCode.BadRequest, delete);
        var saved = await f.Persisted(pk, ct);
        Assert.NotNull(saved);
        Assert.Null(saved.Revision);
        Assert.Null(saved.Units);
        Assert.Equal("LOCK", saved.InternalPartNumber);
        Assert.True(saved.Locked);
        using (var unlock = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct, new { locked = false }))
            Status(HttpStatusCode.OK, unlock);
        using (var options = await f.Send(Options, Detail(pk), editor, ct))
        {
            Status(HttpStatusCode.OK, options);
            Assert.NotNull((await Body(options, ct))["actions"]!["DELETE"]);
        }
        using var removed = await f.Send(HttpMethod.Delete, Detail(pk), editor, ct);
        Status(HttpStatusCode.NoContent, removed);
    }

    [Fact]
    public async Task TrustedGrantRevocation_LinearizesWithPartMutation()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var pk = await f.Create(editor, new { name = "Original Part" }, ct);
        var revoke = f.ManageGrant("second", "editor", "change", pk, false, ct);
        var write = f.Send(HttpMethod.Patch, Detail(pk), editor, ct, new { name = "Concurrent change" });
        await Task.WhenAll(revoke, write);
        Assert.True(await revoke);
        using var response = await write;
        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Forbidden });
        Assert.Equal(response.StatusCode == HttpStatusCode.OK ? "Concurrent change" : "Original Part",
            (await f.Persisted(pk, ct))!.Name);
        using var denied = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct, new { name = "After revoke" });
        Status(HttpStatusCode.Forbidden, denied);
        Assert.Equal(new[] { "view" }, await f.ExactActions("editor", pk, ct));
    }

    [Fact]
    public async Task SupplementalPutAndUnits_ValidateAndPersistExactCapturedSpellings()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var pk = await f.Create(editor, new { name = "T12 supplemental", IPN = "SUP-001", description = "Original" }, ct);
        var before = await f.Counts(ct);
        using (var put = await f.Send(HttpMethod.Put, Detail(pk), editor, ct, new { description = "Must not save" }))
        {
            Status(HttpStatusCode.BadRequest, put);
            Assert.NotNull((await Body(put, ct))["name"]);
        }
        Assert.Equal(before, await f.Counts(ct));
        Assert.Equal("Original", (await f.Persisted(pk, ct))!.Description);
        using (var put = await f.Send(HttpMethod.Put, Detail(pk), editor, ct,
            new { name = "T12 supplemental", description = "Full PUT" }))
            Status(HttpStatusCode.OK, put);
        Assert.Equal("SUP-001", (await f.Persisted(pk, ct))!.InternalPartNumber);
        foreach (var unit in new[] { "piece", "each", "ea", "pcs", "dozen", "dz", "m", "cm", "mm",
            "kg", "g", "mg", "L", "mL", "s", "A", "V", "ohm", "R", "F", "Hz", "W", "µF", "m/s", "kg/m^3" })
        {
            using var patch = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct, new { units = unit });
            Status(HttpStatusCode.OK, patch);
            Assert.Equal(unit, (await f.Persisted(pk, ct))!.Units);
        }
        var snapshot = await f.Counts(ct);
        foreach (var unit in new[] { "kOhm", "not_a_real_t12_unit", new string('x', 21) })
        {
            using var patch = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct,
                new { units = unit, description = "Must not save" });
            Status(HttpStatusCode.BadRequest, patch);
            Assert.NotNull((await Body(patch, ct))["units"]);
        }
        foreach (var input in new object[] { new { maximum_stock = "-1" }, new { minimum_stock = "0.0000001" },
            new { maximum_stock = "10000000000000" }, new { IPN = new string('x', 101) },
            new { revision = new string('x', 101) }, new { keywords = new string('x', 251) },
            new { description = new string('x', 251) }, new { link = "example.invalid/t12" },
            new { link = "ftp://example.invalid/t12" } })
        {
            using var patch = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct, input);
            Status(HttpStatusCode.BadRequest, patch);
        }
        Assert.Equal(snapshot, await f.Counts(ct));
        var saved = (await f.Persisted(pk, ct))!;
        Assert.Equal("kg/m^3", saved.Units);
        Assert.Equal("Full PUT", saved.Description);
    }

    [Fact]
    public async Task DisabledPartSettings_EnforceTargetPolicyAndAdvertiseReadOnlyFields()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct, allowEditIpn: false, enableRevision: false,
            enableLocking: false, ipnRegex: "^T12S-[0-9]+$");
        var editor = await f.SignIn("editor", ct);
        var pk = await f.Create(editor, new { name = "Settings", IPN = "T12S-001" }, ct);
        using (var metadata = await f.Send(Options, Detail(pk), editor, ct))
        {
            Status(HttpStatusCode.OK, metadata);
            var fields = (await Body(metadata, ct))["actions"]!["PUT"]!;
            foreach (var field in new[] { "IPN", "revision", "locked" })
                Assert.True(fields[field]!["read_only"]!.GetValue<bool>());
        }
        var before = await f.Counts(ct);
        foreach (var input in new object[] { new { IPN = "T12S-002" }, new { revision = "B" }, new { locked = true } })
        {
            using var patch = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct, input);
            Status(HttpStatusCode.BadRequest, patch);
        }
        foreach (var input in new object[] { new { name = "Invalid regex", IPN = "BAD" },
            new { name = "Blank regex", IPN = "" }, new { name = "Disabled revision", IPN = "T12S-002", revision = "B" },
            new { name = "Disabled locking", IPN = "T12S-003", locked = true } })
        {
            using var post = await f.Send(HttpMethod.Post, Route, editor, ct, input);
            Status(HttpStatusCode.BadRequest, post);
        }
        Assert.Equal(before, await f.Counts(ct));
        var saved = (await f.Persisted(pk, ct))!;
        Assert.Equal("T12S-001", saved.InternalPartNumber);
        Assert.Equal("", saved.Revision);
        Assert.False(saved.Locked);
        using (var unchanged = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct,
            new { description = "Other fields remain editable" }))
            Status(HttpStatusCode.OK, unchanged);
    }

    [Fact]
    public async Task CategoryAssignment_RequiresBothParentChangesAndSurvivesHostRestart()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await f.SignIn("editor", ct);
        var origin = await f.SeedCategory("Origin", "editor", ct);
        var destination = await f.SeedCategory("Destination", "editor", ct);
        var readOnly = await f.SeedCategory("View-only destination", "reader", ct);
        Assert.True(await f.ManageCategoryGrant("second", "editor", "view", readOnly, true, ct));
        var snapshot = await f.Counts(ct);
        using (var deniedCreate = await f.Send(HttpMethod.Post, Route, editor, ct,
            new { name = "Denied assignment", category = readOnly }))
            Status(HttpStatusCode.Forbidden, deniedCreate);
        Assert.Equal(snapshot, await f.Counts(ct));

        var pk = await f.Create(editor, new { name = "Moving Part", category = origin, IPN = "MOVE" }, ct);
        using (var moved = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct, new { category = destination }))
        {
            Status(HttpStatusCode.OK, moved);
            Assert.Equal(destination, (await Body(moved, ct))["category"]!.GetValue<long>());
        }
        snapshot = await f.Counts(ct);
        using (var deniedMove = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct,
            new { category = readOnly, description = "Must roll back" }))
            Status(HttpStatusCode.Forbidden, deniedMove);
        Assert.Equal(snapshot, await f.Counts(ct));
        Assert.Equal(destination, (await f.Persisted(pk, ct))!.CategoryId);
        Assert.True(await f.ManageCategoryGrant("second", "editor", "change", destination, false, ct));
        snapshot = await f.Counts(ct);
        foreach (var input in new object[] { new { category = origin }, new { category = (long?)null } })
        {
            using var denied = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct, input);
            Status(HttpStatusCode.Forbidden, denied);
        }
        Assert.Equal(snapshot, await f.Counts(ct));
        using (var options = await f.Send(Options, Detail(pk), editor, ct))
        {
            Status(HttpStatusCode.OK, options);
            Assert.True((await Body(options, ct))["actions"]!["PUT"]!["category"]!["read_only"]!.GetValue<bool>());
        }
        // Revoking parent change must not revoke unrelated scalar edits.
        using (var patch = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct,
            new { description = "Persisted across restart" }))
            Status(HttpStatusCode.OK, patch);

        // Dispose the original HTTP host and DI container; start a fresh
        // host over the same actual PostgreSQL database and replay the real
        // durable browser-session cookie, without reseeding any data.
        await f.RestartAsync();
        using (var read = await f.Send(HttpMethod.Get, Detail(pk) + "?category_detail=true&path_detail=true", editor, ct))
        {
            Status(HttpStatusCode.OK, read);
            var row = await Body(read, ct);
            Assert.Equal(destination, row["category"]!.GetValue<long>());
            Assert.Equal(destination, row["category_detail"]!["pk"]!.GetValue<long>());
            Assert.Equal("Persisted across restart", row["description"]!.GetValue<string>());
        }
        Assert.Equal(new[] { "change", "view" }, await f.ExactActions("editor", pk, ct));
        using (var stillDenied = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct, new { category = origin }))
            Status(HttpStatusCode.Forbidden, stillDenied);
        Assert.True(await f.ManageCategoryGrant("second", "editor", "change", destination, true, ct));
        using (var clear = await f.Send(HttpMethod.Patch, Detail(pk), editor, ct, new { category = (long?)null }))
            Status(HttpStatusCode.OK, clear);
        Assert.Null((await f.Persisted(pk, ct))!.CategoryId);
    }

    internal sealed record Cookies(string SessionKey, string CsrfToken);
    internal sealed record Counts(int Parts, int Grants, int Audit);

    internal sealed class Scenario : IAsyncDisposable
    {
        private readonly PostgreSqlContainer postgres;
        private WebApplicationFactory<Program> factory;
        private WebApplicationFactory<Program> host;
        private HttpClient client;
        private readonly Dictionary<string, string?> configurationValues;
        private readonly string password = Guid.NewGuid().ToString("N");

        private Scenario(PostgreSqlContainer postgres, bool uniqueIpn, bool allowEditIpn,
            bool enableRevision, bool enableLocking, string ipnRegex)
        {
            this.postgres = postgres;
            configurationValues = new Dictionary<string, string?>
            {
                ["ConnectionStrings:MyInvenTree"] = postgres.GetConnectionString(),
                ["Authentication:PublicOrigin"] = "https://localhost",
                ["Compatibility:Part:AllowDuplicateIpn"] = uniqueIpn ? "false" : "true",
                ["Compatibility:Part:AllowEditIpn"] = allowEditIpn ? "true" : "false",
                ["Compatibility:Part:EnableRevision"] = enableRevision ? "true" : "false",
                ["Compatibility:Part:EnableLocking"] = enableLocking ? "true" : "false",
                ["Compatibility:Part:IpnRegex"] = ipnRegex
            };
            (factory, host, client) = OpenHost();
        }

        private (WebApplicationFactory<Program>, WebApplicationFactory<Program>, HttpClient) OpenHost()
        {
            var root = new WebApplicationFactory<Program>();
            var app = root.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(configurationValues)));
            var http = app.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = false
            });
            return (root, app, http);
        }

        public async Task RestartAsync()
        {
            client.Dispose();
            await host.DisposeAsync();
            await factory.DisposeAsync();
            (factory, host, client) = OpenHost();
        }

        public static async Task<Scenario> Start(CancellationToken ct, bool uniqueIpn = false,
            bool allowEditIpn = true, bool enableRevision = true, bool enableLocking = true, string ipnRegex = "")
        {
            var postgres = new PostgreSqlBuilder("postgres:17-bookworm").WithDatabase("myinventree")
                .WithUsername("myinventree").WithPassword(Guid.NewGuid().ToString("N")).Build();
            await postgres.StartAsync(ct);
            var scenario = new Scenario(postgres, uniqueIpn, allowEditIpn, enableRevision, enableLocking, ipnRegex);
            try
            {
                await using var scope = scenario.host.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
                await db.Database.MigrateAsync(ct);
                var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AuthUser>>();
                foreach (var username in new[] { "editor", "second", "reader", "restricted" })
                {
                    var account = new AuthUser { Username = username, NormalizedUsername = username.ToUpperInvariant(),
                        DisplayName = username, Email = username + "@example.invalid", PasswordHash = "",
                        IsStaff = username == "restricted", IsSuperuser = username == "restricted" };
                    account.PasswordHash = hasher.HashPassword(account, scenario.password);
                    db.AuthUsers.Add(account);
                    await db.SaveChangesAsync(ct);
                    var actions = username is "editor" or "second" ? new[] { "view", "add", "change", "delete" } :
                        username == "reader" ? new[] { "view" } : Array.Empty<string>();
                    foreach (var resource in new[] { Resource, "partcategory" })
                        foreach (var action in actions)
                            db.AuthPermissionGrants.Add(new AuthPermissionGrant
                                { AccountId = account.Id, Resource = resource, Action = action });
                }
                await db.SaveChangesAsync(ct);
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
            // Preserve the uppercase IPN wire spelling; Web defaults would send ipn.
            if (payload is not null) request.Content = JsonContent.Create(payload, options: new JsonSerializerOptions());
            return await client.SendAsync(request, ct);
        }

        public async Task<long> Create(Cookies actor, object body, CancellationToken ct)
        {
            using var response = await Send(HttpMethod.Post, Route, actor, ct, body);
            Status(HttpStatusCode.Created, response);
            return (await Body(response, ct))["pk"]!.GetValue<long>();
        }

        // Synthetic fixture setup for negative/read tests only, never substitutes for
        // actual create/edit in the lifecycle acceptance case.
        public async Task<long> SeedCategory(string name, string actor, CancellationToken ct, long? parent = null, bool structural = false)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var category = new CatalogCategory { Name = name, ParentId = parent, Structural = structural };
            db.CatalogCategories.Add(category);
            await db.SaveChangesAsync(ct);
            var account = await db.AuthUsers.SingleAsync(u => u.Username == actor, ct);
            foreach (var action in actor == "reader" ? new[] { "view" } : new[] { "view", "change" })
                db.AuthPermissionGrants.Add(new AuthPermissionGrant { AccountId = account.Id, Resource = "partcategory",
                    Action = action, ResourceId = Id(category.Id) });
            await db.SaveChangesAsync(ct);
            return category.Id;
        }

        public async Task<long> SeedPart(string name, long? category, string actor, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var part = new CatalogPart { Name = name, CategoryId = category };
            db.CatalogParts.Add(part);
            await db.SaveChangesAsync(ct);
            var account = await db.AuthUsers.SingleAsync(u => u.Username == actor, ct);
            db.AuthPermissionGrants.Add(new AuthPermissionGrant { AccountId = account.Id, Resource = Resource,
                Action = "view", ResourceId = Id(part.Id) });
            await db.SaveChangesAsync(ct);
            return part.Id;
        }

        public async Task Grant(string username, string action, long pk, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var account = await db.AuthUsers.SingleAsync(u => u.Username == username, ct);
            db.AuthPermissionGrants.Add(new AuthPermissionGrant { AccountId = account.Id, Resource = Resource,
                Action = action, ResourceId = Id(pk) });
            await db.SaveChangesAsync(ct);
        }

        // Test-only explicit grants for Task 13; this does not extend production grant provisioning.
        internal async Task GrantResource(string username, string resource, string action, long? pk, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var account = await db.AuthUsers.SingleAsync(u => u.Username == username, ct);
            var resourceId = pk is long id ? Id(id) : "";
            if (!await db.AuthPermissionGrants.AnyAsync(g => g.AccountId == account.Id &&
                g.Resource == resource && g.Action == action && g.ResourceId == resourceId, ct))
            {
                db.AuthPermissionGrants.Add(new AuthPermissionGrant { AccountId = account.Id,
                    Resource = resource, Action = action, ResourceId = resourceId });
                await db.SaveChangesAsync(ct);
            }
        }

        internal async Task<string[]> ResourceActions(string username, string resource, long pk, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var account = await db.AuthUsers.SingleAsync(u => u.Username == username, ct);
            var id = Id(pk);
            return await db.AuthPermissionGrants.Where(g => g.AccountId == account.Id && g.Resource == resource &&
                g.ResourceId == id).OrderBy(g => g.Action).Select(g => g.Action).ToArrayAsync(ct);
        }

        public async Task<bool> ManageGrant(string op, string recipient, string action, long pk, bool enabled, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var opId = await db.AuthUsers.Where(u => u.Username == op).Select(u => u.Id).SingleAsync(ct);
            var recipientId = await db.AuthUsers.Where(u => u.Username == recipient).Select(u => u.Id).SingleAsync(ct);
            return await new MyInvenTree.Infrastructure.Security.PartGrantManager(db, TimeProvider.System)
                .SetAsync(opId, recipientId, action, pk, enabled, ct);
        }

        public async Task<bool> ManageParameterGrant(string op, string recipient, string resource, string action,
            long pk, bool enabled, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var opId = await db.AuthUsers.Where(u => u.Username == op).Select(u => u.Id).SingleAsync(ct);
            var recipientId = await db.AuthUsers.Where(u => u.Username == recipient).Select(u => u.Id).SingleAsync(ct);
            return await new MyInvenTree.Infrastructure.Security.ParameterGrantManager(db, TimeProvider.System)
                .SetAsync(opId, recipientId, resource, action, pk, enabled, ct);
        }

        public async Task<bool> ManageCategoryGrant(string op, string recipient, string action, long pk, bool enabled, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var opId = await db.AuthUsers.Where(u => u.Username == op).Select(u => u.Id).SingleAsync(ct);
            var recipientId = await db.AuthUsers.Where(u => u.Username == recipient).Select(u => u.Id).SingleAsync(ct);
            return await new MyInvenTree.Infrastructure.Security.CategoryGrantManager(db, TimeProvider.System)
                .SetAsync(opId, recipientId, action, pk, enabled, ct);
        }

        internal async Task<bool> ManageCompanyGrant(string op, string recipient, string action,
            long? companyId, bool enabled, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var opId = await db.AuthUsers.Where(u => u.Username == op).Select(u => u.Id).SingleAsync(ct);
            var recipientId = await db.AuthUsers.Where(u => u.Username == recipient).Select(u => u.Id).SingleAsync(ct);
            return await new MyInvenTree.Infrastructure.Security.CompanyGrantManager(db, TimeProvider.System)
                .SetAsync(opId, recipientId, action, companyId, enabled, ct);
        }


        internal async Task<bool> ManageSourcingGrant(string op, string recipient, string resource,
            string action, long? resourceId, bool enabled, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var opId = await db.AuthUsers.Where(u => u.Username == op).Select(u => u.Id).SingleAsync(ct);
            var recipientId = await db.AuthUsers.Where(u => u.Username == recipient).Select(u => u.Id).SingleAsync(ct);
            return await new MyInvenTree.Infrastructure.Security.SourcingGrantManager(db, TimeProvider.System)
                .SetAsync(opId, recipientId, resource, action, resourceId, enabled, ct);
        }

        internal async Task<string[]> ResourceAuditOperations(string username, string resource, long pk, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var recipientId = await db.AuthUsers.Where(u => u.Username == username).Select(u => u.Id).SingleAsync(ct);
            var id = Id(pk);
            return await db.CatalogAuditEvents.AsNoTracking().Where(e => e.RecipientId == recipientId &&
                e.Resource == resource && e.ResourceId == id).Select(e => e.Operation).ToArrayAsync(ct);
        }

        public async Task<string[]> ExactActions(string username, long pk, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var account = await db.AuthUsers.SingleAsync(u => u.Username == username, ct);
            var id = Id(pk);
            return await db.AuthPermissionGrants.Where(g => g.AccountId == account.Id && g.Resource == Resource && g.ResourceId == id)
                .OrderBy(g => g.Action).Select(g => g.Action).ToArrayAsync(ct);
        }

        public async Task<CatalogPart?> Persisted(long pk, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            return await db.CatalogParts.AsNoTracking().SingleOrDefaultAsync(p => p.Id == pk, ct);
        }

        public async Task<Counts> Counts(CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            return new Counts(await db.CatalogParts.CountAsync(ct), await db.AuthPermissionGrants.CountAsync(ct),
                await db.CatalogAuditEvents.CountAsync(ct));
        }

        // Test-only database fault: fail the promotion phase after the previous
        // primary slot has been cleared. The trigger is installed outside the request.
        internal async Task SetSourcingPromotionFault(bool enabled, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            if (enabled)
                await db.Database.ExecuteSqlRawAsync("""
                    CREATE FUNCTION task15_fail_promotion() RETURNS trigger LANGUAGE plpgsql AS $
                    BEGIN
                        IF NEW.is_primary AND NOT OLD.is_primary THEN
                            RAISE EXCEPTION 'synthetic promotion failure' USING ERRCODE = '23514';
                        END IF;
                        RETURN NEW;
                    END;
                    $;
                    CREATE TRIGGER task15_fail_promotion BEFORE UPDATE ON catalog_supplier_parts
                    FOR EACH ROW EXECUTE FUNCTION task15_fail_promotion();
                    """, ct);
            else
                await db.Database.ExecuteSqlRawAsync("""
                    DROP TRIGGER IF EXISTS task15_fail_promotion ON catalog_supplier_parts;
                    DROP FUNCTION IF EXISTS task15_fail_promotion();
                    """, ct);
        }

        // Independent SQL observation of all domain tables, including new tables
        // introduced by Task 13. Exclude authentication secrets/session bookkeeping.
        internal async Task<string> DomainSnapshot(CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            await db.Database.OpenConnectionAsync(ct);
            var connection = db.Database.GetDbConnection();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT quote_ident(tablename) FROM pg_tables WHERE schemaname = 'public' "
                + "AND tablename NOT IN ('auth_users', 'auth_sessions', '__EFMigrationsHistory') ORDER BY tablename";
            var tables = new List<string>();
            await using (var reader = await command.ExecuteReaderAsync(ct))
                while (await reader.ReadAsync(ct))
                    tables.Add(reader.GetString(0));
            var snapshots = new List<string>();
            foreach (var table in tables)
            {
                command.CommandText = $"SELECT COALESCE(jsonb_agg(to_jsonb(t) ORDER BY to_jsonb(t)::text), '[]'::jsonb)::text FROM public.{table} AS t";
                snapshots.Add(table + ":" + (string)(await command.ExecuteScalarAsync(ct))!);
            }
            return string.Join("\n", snapshots);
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
