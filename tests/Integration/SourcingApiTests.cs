using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using Scenario = MyInvenTree.IntegrationTests.PartApiTests.Scenario;
using Cookies = MyInvenTree.IntegrationTests.PartApiTests.Cookies;

namespace MyInvenTree.IntegrationTests;

public sealed class SourcingApiTests
{
    private const string ManufacturerRoute = "/api/company/part/manufacturer/";
    private const string SupplierRoute = "/api/company/part/";
    private const string CompanyRoute = "/api/company/";
    private const string ManufacturerResource = "manufacturerpart";
    private const string SupplierResource = "supplierpart";
    private static readonly HttpMethod Options = new("OPTIONS");
    private static string Detail(string route, long id) => route + id.ToString(CultureInfo.InvariantCulture) + "/";
    private static async Task<JsonNode> Body(HttpResponseMessage response, CancellationToken ct) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;
    private static void Status(HttpStatusCode expected, HttpResponseMessage response) =>
        Assert.Equal(expected, response.StatusCode);

    private static async Task<Cookies> Editor(Scenario f, CancellationToken ct)
    {
        foreach (var resource in new[] { "company", ManufacturerResource, SupplierResource })
            foreach (var action in new[] { "view", "add", "change", "delete" })
                await f.GrantResource("editor", resource, action, null, ct);
        return await f.SignIn("editor", ct);
    }

    private static Task<long> CreatePart(Scenario f, Cookies actor, string suffix, CancellationToken ct) =>
        f.Create(actor, new
        {
            name = "Task15 Part " + suffix, IPN = "T15-" + suffix.ToUpperInvariant(),
            description = "Task 15 synthetic Part", units = "pcs", purchaseable = true,
            copy_category_parameters = false
        }, ct);

    private static async Task<long> CreateCompany(Scenario f, Cookies actor, string name,
        bool supplier, bool manufacturer, CancellationToken ct)
    {
        using var response = await f.Send(HttpMethod.Post, CompanyRoute, actor, ct,
            new { name, is_supplier = supplier, is_manufacturer = manufacturer, active = true });
        Status(HttpStatusCode.Created, response);
        return (await Body(response, ct))["pk"]!.GetValue<long>();
    }

    private static async Task<long> CreateManufacturerPart(Scenario f, Cookies actor, long part,
        long? manufacturer, string mpn, CancellationToken ct)
    {
        using var response = await f.Send(HttpMethod.Post, ManufacturerRoute, actor, ct,
            new { part, manufacturer, MPN = mpn, description = "Task 15 manufacturer link" });
        Status(HttpStatusCode.Created, response);
        return (await Body(response, ct))["pk"]!.GetValue<long>();
    }

    private static async Task<long> CreateSupplierPart(Scenario f, Cookies actor, long part,
        long supplier, long? manufacturerPart, string sku, string packQuantity, CancellationToken ct,
        bool? primary = null)
    {
        var payload = new Dictionary<string, object?>
        {
            ["part"] = part, ["supplier"] = supplier, ["manufacturer_part"] = manufacturerPart,
            ["SKU"] = sku, ["pack_quantity"] = packQuantity, ["packaging"] = "Reel"
        };
        if (primary.HasValue) payload["primary"] = primary.Value;
        using var response = await f.Send(HttpMethod.Post, SupplierRoute, actor, ct, payload);
        Status(HttpStatusCode.Created, response);
        return (await Body(response, ct))["pk"]!.GetValue<long>();
    }

    [Fact]
    public async Task ManufacturerPartLifecycle_CreatorGrantsPersistAndRestrictiveDelete()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await Editor(f, ct);
        var part = await CreatePart(f, editor, "MP-LIFE", ct);
        var manufacturer = await CreateCompany(f, editor, "Task15 Manufacturer Life", false, true, ct);
        var id = await CreateManufacturerPart(f, editor, part, manufacturer, "MPN-T15-LIFE", ct);

        Assert.Equal(new[] { "change", "view" }, await f.ResourceActions("editor", ManufacturerResource, id, ct));
        using (var read = await f.Send(HttpMethod.Get, Detail(ManufacturerRoute, id), editor, ct))
        {
            Status(HttpStatusCode.OK, read);
            var body = await Body(read, ct);
            Assert.Equal("MPN-T15-LIFE", body["MPN"]!.GetValue<string>());
            Assert.Equal(part, body["part"]!.GetValue<long>());
            Assert.Equal(manufacturer, body["manufacturer"]!.GetValue<long>());
            Assert.Equal("Task15 Manufacturer Life", body["manufacturer_detail"]!["name"]!.GetValue<string>());
        }

        // Existing sourcing links also forbid disabling purchasing.
        using (var disable = await f.Send(HttpMethod.Patch, Detail("/api/part/", part), editor, ct,
            new { purchaseable = false }))
            Status(HttpStatusCode.BadRequest, disable);
        using (var stillPurchaseable = await f.Send(HttpMethod.Get, Detail("/api/part/", part), editor, ct))
        {
            Status(HttpStatusCode.OK, stillPurchaseable);
            Assert.True((await Body(stillPurchaseable, ct))["purchaseable"]!.GetValue<bool>());
        }

        // A referenced Part is not deletable, and OPTIONS must not advertise it.
        await f.GrantResource("editor", "part", "delete", part, ct);
        using (var deactivate = await f.Send(HttpMethod.Patch, Detail("/api/part/", part), editor, ct,
            new { active = false }))
            Status(HttpStatusCode.OK, deactivate);
        using (var partOptions = await f.Send(Options, Detail("/api/part/", part), editor, ct))
        {
            Status(HttpStatusCode.OK, partOptions);
            Assert.Null((await Body(partOptions, ct))["actions"]!["DELETE"]);
        }
        using (var partDelete = await f.Send(HttpMethod.Delete, Detail("/api/part/", part), editor, ct))
            Status(HttpStatusCode.BadRequest, partDelete);

        using (var patch = await f.Send(HttpMethod.Patch, Detail(ManufacturerRoute, id), editor, ct,
            new { description = "Updated MPN description", MPN = "MPN-T15-UPDATED" }))
            Status(HttpStatusCode.OK, patch);
        using (var list = await f.Send(HttpMethod.Get, ManufacturerRoute + "?search=UPDATED&part=" + part, editor, ct))
        {
            Status(HttpStatusCode.OK, list);
            var rows = (await Body(list, ct)).AsArray();
            Assert.Single(rows);
            Assert.Equal("MPN-T15-UPDATED", rows[0]!["MPN"]!.GetValue<string>());
        }

        using (var denied = await f.Send(HttpMethod.Delete, Detail(ManufacturerRoute, id), editor, ct))
            Status(HttpStatusCode.Forbidden, denied);
        await f.GrantResource("editor", ManufacturerResource, "delete", id, ct);
        using (var deleted = await f.Send(HttpMethod.Delete, Detail(ManufacturerRoute, id), editor, ct))
            Status(HttpStatusCode.NoContent, deleted);
        Assert.Empty(await f.ResourceActions("editor", ManufacturerResource, id, ct));
        using var gone = await f.Send(HttpMethod.Get, Detail(ManufacturerRoute, id), editor, ct);
        Status(HttpStatusCode.NotFound, gone);
    }

    [Fact]
    public async Task SupplierPartLifecycle_ValidatesPackQuantityAndMaintainsOnePrimaryPerPart()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await Editor(f, ct);
        var part = await CreatePart(f, editor, "SP-LIFE", ct);
        var manufacturer = await CreateCompany(f, editor, "Task15 Manufacturer Sourcing", false, true, ct);
        var supplierOne = await CreateCompany(f, editor, "Task15 Supplier One", true, false, ct);
        var supplierTwo = await CreateCompany(f, editor, "Task15 Supplier Two", true, false, ct);
        var manufacturerPart = await CreateManufacturerPart(f, editor, part, manufacturer, "MPN-T15-SUP", ct);

        var first = await CreateSupplierPart(f, editor, part, supplierOne, manufacturerPart, "SKU-T15-ONE", "10 pcs", ct);
        var second = await CreateSupplierPart(f, editor, part, supplierTwo, manufacturerPart, "SKU-T15-TWO", "2", ct);
        using (var read = await f.Send(HttpMethod.Get, Detail(SupplierRoute, first), editor, ct))
        {
            Status(HttpStatusCode.OK, read);
            var body = await Body(read, ct);
            Assert.Equal(10m, body["pack_quantity_native"]!.GetValue<decimal>());
            Assert.Equal("10 pcs", body["pack_quantity"]!.GetValue<string>());
            Assert.True(body["primary"]!.GetValue<bool>());
            Assert.Equal("MPN-T15-SUP", body["MPN"]!.GetValue<string>());
            Assert.Null(body["available"]);
            Assert.Null(body["in_stock"]);
            Assert.Null(body["on_order"]);
            Assert.Null(body["price_breaks"]);
        }

        using (var secondRead = await f.Send(HttpMethod.Get, Detail(SupplierRoute, second), editor, ct))
        {
            Status(HttpStatusCode.OK, secondRead);
            Assert.False((await Body(secondRead, ct))["primary"]!.GetValue<bool>());
        }
        using (var promote = await f.Send(HttpMethod.Patch, Detail(SupplierRoute, second), editor, ct, new { primary = true }))
            Status(HttpStatusCode.OK, promote);
        using (var firstRead = await f.Send(HttpMethod.Get, Detail(SupplierRoute, first), editor, ct))
        using (var secondRead = await f.Send(HttpMethod.Get, Detail(SupplierRoute, second), editor, ct))
        {
            Assert.False((await Body(firstRead, ct))["primary"]!.GetValue<bool>());
            Assert.True((await Body(secondRead, ct))["primary"]!.GetValue<bool>());
        }

        // Fail the second persistence phase, after clearing the old primary.
        // Compare independent SQL snapshots including audit and grants.
        var beforeFault = await f.DomainSnapshot(ct);
        await f.SetSourcingPromotionFault(true, ct);
        try
        {
            using var failed = await f.Send(HttpMethod.Patch, Detail(SupplierRoute, first), editor, ct, new { primary = true });
            Status(HttpStatusCode.BadRequest, failed);
            Assert.Equal(beforeFault, await f.DomainSnapshot(ct));
        }
        finally { await f.SetSourcingPromotionFault(false, ct); }

        // A second actor can edit the requested row but cannot implicitly edit a hidden sibling.
        await f.GrantResource("reader", "part", "view", null, ct);
        await f.GrantResource("reader", "part", "view", part, ct);
        await f.GrantResource("reader", "company", "view", null, ct);
        await f.GrantResource("reader", "company", "view", supplierOne, ct);
        await f.GrantResource("reader", "company", "view", manufacturer, ct);
        await f.GrantResource("reader", ManufacturerResource, "view", null, ct);
        await f.GrantResource("reader", ManufacturerResource, "view", manufacturerPart, ct);
        await f.GrantResource("reader", SupplierResource, "view", null, ct);
        await f.GrantResource("reader", SupplierResource, "view", first, ct);
        await f.GrantResource("reader", SupplierResource, "change", first, ct);
        var reader = await f.SignIn("reader", ct);
        var beforeDeniedPromotion = await f.DomainSnapshot(ct);
        using (var deniedPromotion = await f.Send(HttpMethod.Patch, Detail(SupplierRoute, first), reader, ct, new { primary = true }))
            Status(HttpStatusCode.Forbidden, deniedPromotion);
        Assert.Equal(beforeDeniedPromotion, await f.DomainSnapshot(ct));
        using (var hiddenSibling = await f.Send(HttpMethod.Get, Detail(SupplierRoute, second), reader, ct))
            Status(HttpStatusCode.NotFound, hiddenSibling);

        await f.GrantResource("reader", "company", "view", supplierTwo, ct);
        await f.GrantResource("reader", SupplierResource, "view", second, ct);
        using (var deniedWithoutChange = await f.Send(HttpMethod.Patch, Detail(SupplierRoute, first), reader, ct, new { primary = true }))
            Status(HttpStatusCode.Forbidden, deniedWithoutChange);
        await f.GrantResource("reader", SupplierResource, "change", second, ct);
        using (var allowedPromotion = await f.Send(HttpMethod.Patch, Detail(SupplierRoute, first), reader, ct, new { primary = true }))
            Status(HttpStatusCode.OK, allowedPromotion);
        using (var restoreSecond = await f.Send(HttpMethod.Patch, Detail(SupplierRoute, second), editor, ct, new { primary = true }))
            Status(HttpStatusCode.OK, restoreSecond);

        // Exercise reverse promotion order (lower ID promoted over higher ID).
        using (var reversePromote = await f.Send(HttpMethod.Patch, Detail(SupplierRoute, first), editor, ct,
            new { primary = true }))
            Status(HttpStatusCode.OK, reversePromote);
        using (var firstRead = await f.Send(HttpMethod.Get, Detail(SupplierRoute, first), editor, ct))
        using (var secondRead = await f.Send(HttpMethod.Get, Detail(SupplierRoute, second), editor, ct))
        {
            Assert.True((await Body(firstRead, ct))["primary"]!.GetValue<bool>());
            Assert.False((await Body(secondRead, ct))["primary"]!.GetValue<bool>());
        }

        using (var demote = await f.Send(HttpMethod.Patch, Detail(SupplierRoute, first), editor, ct, new { primary = false }))
            Status(HttpStatusCode.OK, demote);
        using (var firstRead = await f.Send(HttpMethod.Get, Detail(SupplierRoute, first), editor, ct))
        using (var secondRead = await f.Send(HttpMethod.Get, Detail(SupplierRoute, second), editor, ct))
        {
            Assert.False((await Body(firstRead, ct))["primary"]!.GetValue<bool>());
            Assert.False((await Body(secondRead, ct))["primary"]!.GetValue<bool>());
        }
        using (var restore = await f.Send(HttpMethod.Patch, Detail(SupplierRoute, first), editor, ct, new { primary = true }))
            Status(HttpStatusCode.OK, restore);
        var racePayload = new { part, supplier = supplierTwo, SKU = "SKU-T15-RACE" };
        var race = await Task.WhenAll(
            f.Send(HttpMethod.Post, SupplierRoute, editor, ct, racePayload),
            f.Send(HttpMethod.Post, SupplierRoute, editor, ct, racePayload));
        try
        {
            Assert.Single(race.Where(x => x.StatusCode == HttpStatusCode.Created));
            Assert.Single(race.Where(x => x.StatusCode == HttpStatusCode.BadRequest));
        }
        finally { foreach (var response in race) response.Dispose(); }
        var promotions = await Task.WhenAll(
            f.Send(HttpMethod.Patch, Detail(SupplierRoute, first), reader, ct, new { primary = true }),
            f.Send(HttpMethod.Patch, Detail(SupplierRoute, second), editor, ct, new { primary = true }));
        try { foreach (var response in promotions) Status(HttpStatusCode.OK, response); }
        finally { foreach (var response in promotions) response.Dispose(); }
        using (var list = await f.Send(HttpMethod.Get, SupplierRoute + "?part=" + part, editor, ct))
        {
            Status(HttpStatusCode.OK, list);
            Assert.Single((await Body(list, ct)).AsArray().Where(row => row!["primary"]!.GetValue<bool>()));
        }
        using (var restore = await f.Send(HttpMethod.Patch, Detail(SupplierRoute, first), editor, ct, new { primary = true }))
            Status(HttpStatusCode.OK, restore);

        await f.GrantResource("editor", SupplierResource, "delete", first, ct);
        using (var deletePrimary = await f.Send(HttpMethod.Delete, Detail(SupplierRoute, first), editor, ct))
            Status(HttpStatusCode.NoContent, deletePrimary);
        using (var promotedAfterDelete = await f.Send(HttpMethod.Get, Detail(SupplierRoute, second), editor, ct))
        {
            Status(HttpStatusCode.OK, promotedAfterDelete);
            Assert.True((await Body(promotedAfterDelete, ct))["primary"]!.GetValue<bool>());
        }
        using (var duplicate = await f.Send(HttpMethod.Post, SupplierRoute, editor, ct,
            new { part, supplier = supplierTwo, manufacturer_part = manufacturerPart, SKU = "SKU-T15-TWO" }))
            Status(HttpStatusCode.BadRequest, duplicate);
        using (var unsupported = await f.Send(HttpMethod.Post, SupplierRoute, editor, ct,
            new { part, supplier = supplierTwo, SKU = "SKU-T15-AVAIL", available = 12 }))
            Status(HttpStatusCode.BadRequest, unsupported);
        using (var incompatible = await f.Send(HttpMethod.Post, SupplierRoute, editor, ct,
            new { part, supplier = supplierTwo, SKU = "SKU-T15-UNIT", pack_quantity = "2 kg" }))
            Status(HttpStatusCode.BadRequest, incompatible);
        using (var zero = await f.Send(HttpMethod.Post, SupplierRoute, editor, ct,
            new { part, supplier = supplierTwo, SKU = "SKU-T15-ZERO", pack_quantity = "0" }))
            Status(HttpStatusCode.BadRequest, zero);
    }

    [Fact]
    public async Task SourcingEligibility_RejectsWrongCompanyRolesAndMismatchedBasePart()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await Editor(f, ct);
        var partOne = await CreatePart(f, editor, "ELIGIBLE-ONE", ct);
        var partTwo = await CreatePart(f, editor, "ELIGIBLE-TWO", ct);
        var supplierOnly = await CreateCompany(f, editor, "Task15 Supplier Only", true, false, ct);
        var manufacturerOnly = await CreateCompany(f, editor, "Task15 Manufacturer Only", false, true, ct);
        var validManufacturerPart = await CreateManufacturerPart(f, editor, partTwo, manufacturerOnly, "MPN-T15-OTHER", ct);
        var before = await f.DomainSnapshot(ct);

        using (var missingManufacturer = await f.Send(HttpMethod.Post, ManufacturerRoute, editor, ct,
            new { part = partOne, MPN = "MPN-T15-NO-MANUFACTURER" }))
            Status(HttpStatusCode.BadRequest, missingManufacturer);
        using (var missingMpn = await f.Send(HttpMethod.Post, ManufacturerRoute, editor, ct,
            new { part = partOne, manufacturer = manufacturerOnly }))
            Status(HttpStatusCode.BadRequest, missingMpn);
        using (var blankMpn = await f.Send(HttpMethod.Post, ManufacturerRoute, editor, ct,
            new { part = partOne, manufacturer = manufacturerOnly, MPN = "" }))
            Status(HttpStatusCode.BadRequest, blankMpn);
        using (var nullManufacturer = await f.Send(HttpMethod.Post, ManufacturerRoute, editor, ct,
            new { part = partOne, manufacturer = (long?)null, MPN = "MPN-T15-NULL-MANUFACTURER" }))
            Status(HttpStatusCode.BadRequest, nullManufacturer);
        using (var wrongManufacturer = await f.Send(HttpMethod.Post, ManufacturerRoute, editor, ct,
            new { part = partOne, manufacturer = supplierOnly, MPN = "MPN-T15-WRONG" }))
            Status(HttpStatusCode.BadRequest, wrongManufacturer);
        using (var wrongSupplier = await f.Send(HttpMethod.Post, SupplierRoute, editor, ct,
            new { part = partOne, supplier = manufacturerOnly, SKU = "SKU-T15-WRONG" }))
            Status(HttpStatusCode.BadRequest, wrongSupplier);
        using (var mismatched = await f.Send(HttpMethod.Post, SupplierRoute, editor, ct,
            new { part = partOne, supplier = supplierOnly, manufacturer_part = validManufacturerPart, SKU = "SKU-T15-MISMATCH" }))
            Status(HttpStatusCode.BadRequest, mismatched);
        Assert.Equal(before, await f.DomainSnapshot(ct));
        using (var nullableMpn = await f.Send(HttpMethod.Post, ManufacturerRoute, editor, ct,
            new { part = partOne, manufacturer = manufacturerOnly, MPN = (string?)null }))
            Status(HttpStatusCode.BadRequest, nullableMpn);
        Assert.Equal(before, await f.DomainSnapshot(ct));
    }

    [Fact]
    public async Task SourcingVisibility_FiltersBeforeCountAndRequiresVisibleParents()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await Editor(f, ct);
        var part = await CreatePart(f, editor, "VISIBILITY", ct);
        var manufacturer = await CreateCompany(f, editor, "Task15 Manufacturer Visibility", false, true, ct);
        var id = await CreateManufacturerPart(f, editor, part, manufacturer, "MPN-T15-VIS", ct);

        await f.GrantResource("reader", ManufacturerResource, "view", null, ct);
        var reader = await f.SignIn("reader", ct);
        using (var hiddenList = await f.Send(HttpMethod.Get, ManufacturerRoute + "?limit=1", reader, ct))
        {
            Status(HttpStatusCode.OK, hiddenList);
            Assert.Equal(0, (await Body(hiddenList, ct))["count"]!.GetValue<int>());
        }
        using (var hidden = await f.Send(HttpMethod.Get, Detail(ManufacturerRoute, id), reader, ct))
            Status(HttpStatusCode.NotFound, hidden);

        await f.GrantResource("reader", "part", "view", null, ct);
        await f.GrantResource("reader", "part", "view", part, ct);
        await f.GrantResource("reader", "company", "view", null, ct);
        await f.GrantResource("reader", "company", "view", manufacturer, ct);
        await f.GrantResource("reader", ManufacturerResource, "view", id, ct);
        using (var visible = await f.Send(HttpMethod.Get, Detail(ManufacturerRoute, id), reader, ct))
        {
            Status(HttpStatusCode.OK, visible);
            Assert.Equal("MPN-T15-VIS", (await Body(visible, ct))["MPN"]!.GetValue<string>());
        }
        using (var options = await f.Send(Options, Detail(ManufacturerRoute, id), reader, ct))
        {
            Status(HttpStatusCode.OK, options);
            var actions = (await Body(options, ct))["actions"]!;
            Assert.NotNull(actions["GET"]);
            Assert.Null(actions["PUT"]);
            Assert.Null(actions["DELETE"]);
        }
    }

    [Fact]
    public async Task CompanyRoleFlags_CannotBeRemovedWhileSourcingLinksExist()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await Editor(f, ct);
        var part = await CreatePart(f, editor, "ROLE-RETENTION", ct);
        var manufacturer = await CreateCompany(f, editor, "Task15 Manufacturer Retention", false, true, ct);
        var supplier = await CreateCompany(f, editor, "Task15 Supplier Retention", true, false, ct);
        var manufacturerPart = await CreateManufacturerPart(f, editor, part, manufacturer, "MPN-T15-ROLE", ct);
        _ = await CreateSupplierPart(f, editor, part, supplier, manufacturerPart, "SKU-T15-ROLE", "1 pcs", ct);

        using (var removeManufacturerRole = await f.Send(HttpMethod.Patch, Detail(CompanyRoute, manufacturer), editor, ct,
            new { is_manufacturer = false }))
            Status(HttpStatusCode.BadRequest, removeManufacturerRole);
        using (var removeSupplierRole = await f.Send(HttpMethod.Patch, Detail(CompanyRoute, supplier), editor, ct,
            new { is_supplier = false }))
            Status(HttpStatusCode.BadRequest, removeSupplierRole);

        using (var manufacturerRead = await f.Send(HttpMethod.Get, Detail(CompanyRoute, manufacturer), editor, ct))
        using (var supplierRead = await f.Send(HttpMethod.Get, Detail(CompanyRoute, supplier), editor, ct))
        {
            Assert.True((await Body(manufacturerRead, ct))["is_manufacturer"]!.GetValue<bool>());
            Assert.True((await Body(supplierRead, ct))["is_supplier"]!.GetValue<bool>());
        }
    }
    [Fact]
    public async Task SourcingOptionsAndCsrf_AdvertiseOnlyGrantedMutations()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await Editor(f, ct);
        var part = await CreatePart(f, editor, "OPTIONS", ct);
        var supplier = await CreateCompany(f, editor, "Task15 Supplier Options", true, false, ct);
        using (var options = await f.Send(Options, SupplierRoute, editor, ct))
        {
            Status(HttpStatusCode.OK, options);
            var post = (await Body(options, ct))["actions"]!["POST"]!;
            Assert.NotNull(post["pack_quantity"]);
            Assert.NotNull(post["manufacturer_part"]);
        }
        using (var csrf = await f.Send(HttpMethod.Post, SupplierRoute, editor, ct,
            new { part, supplier, SKU = "SKU-T15-CSRF" }, csrf: false))
            Status(HttpStatusCode.Forbidden, csrf);
    }

    [Fact]
    public async Task ManufacturerPartConcurrentDuplicateTuple_OnlyOneCreateCommits()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await Editor(f, ct);
        var part = await CreatePart(f, editor, "RACE", ct);
        var manufacturer = await CreateCompany(f, editor, "Task15 Manufacturer Race", false, true, ct);
        var payload = new { part, manufacturer, MPN = "MPN-T15-RACE" };
        var results = await Task.WhenAll(
            f.Send(HttpMethod.Post, ManufacturerRoute, editor, ct, payload),
            f.Send(HttpMethod.Post, ManufacturerRoute, editor, ct, payload));
        try
        {
            Assert.Single(results.Where(x => x.StatusCode == HttpStatusCode.Created));
            Assert.Single(results.Where(x => x.StatusCode == HttpStatusCode.BadRequest));
            using var list = await f.Send(HttpMethod.Get, ManufacturerRoute + "?MPN=MPN-T15-RACE", editor, ct);
            Status(HttpStatusCode.OK, list);
            Assert.Single((await Body(list, ct)).AsArray());
        }
        finally
        {
            foreach (var response in results) response.Dispose();
        }
    }

    [Fact]
    public async Task SourcingGrantManager_ProvisionsAndRevokesExactObjectGrantsWithAudit()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await Editor(f, ct);
        var part = await CreatePart(f, editor, "GRANTS", ct);
        var manufacturer = await CreateCompany(f, editor, "Task15 Manufacturer Grants", false, true, ct);
        var id = await CreateManufacturerPart(f, editor, part, manufacturer, "MPN-T15-GRANT", ct);
        await f.GrantResource("reader", ManufacturerResource, "view", null, ct);
        await f.GrantResource("reader", "part", "view", null, ct);
        await f.GrantResource("reader", "part", "view", part, ct);
        await f.GrantResource("reader", "company", "view", null, ct);
        await f.GrantResource("reader", "company", "view", manufacturer, ct);
        var reader = await f.SignIn("reader", ct);

        Assert.True(await f.ManageSourcingGrant("editor", "reader", ManufacturerResource, "view", id, true, ct));
        Assert.True(await f.ManageSourcingGrant("editor", "reader", ManufacturerResource, "change", id, true, ct));
        Assert.Equal(new[] { "change", "view" }, await f.ResourceActions("reader", ManufacturerResource, id, ct));
        using (var read = await f.Send(HttpMethod.Get, Detail(ManufacturerRoute, id), reader, ct))
            Status(HttpStatusCode.OK, read);
        using (var edit = await f.Send(HttpMethod.Patch, Detail(ManufacturerRoute, id), reader, ct,
            new { description = "Delegated sourcing edit" }))
            Status(HttpStatusCode.OK, edit);

        Assert.True(await f.ManageSourcingGrant("editor", "reader", ManufacturerResource, "change", id, false, ct));
        using (var denied = await f.Send(HttpMethod.Patch, Detail(ManufacturerRoute, id), reader, ct,
            new { description = "Must not persist" }))
            Status(HttpStatusCode.Forbidden, denied);
        Assert.True(await f.ManageSourcingGrant("editor", "reader", ManufacturerResource, "view", id, false, ct));
        using (var hidden = await f.Send(HttpMethod.Get, Detail(ManufacturerRoute, id), reader, ct))
            Status(HttpStatusCode.NotFound, hidden);

        var audit = await f.ResourceAuditOperations("reader", ManufacturerResource, id, ct);
        Assert.Equal(2, audit.Count(x => x == "grant"));
        Assert.Equal(2, audit.Count(x => x == "revoke"));
    }
}
