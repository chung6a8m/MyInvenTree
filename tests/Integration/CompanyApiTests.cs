using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using Scenario = MyInvenTree.IntegrationTests.PartApiTests.Scenario;
using Cookies = MyInvenTree.IntegrationTests.PartApiTests.Cookies;

namespace MyInvenTree.IntegrationTests;

// Task 14 acceptance: real ASP.NET host and PostgreSQL, no fixture replay.
// Keep these assertions green in both Debug and Release; no fixture response substitutes.
public sealed class CompanyApiTests
{
    private const string Route = "/api/company/";
    private const string Resource = "company";
    private static readonly HttpMethod Options = new("OPTIONS");
    private static string Detail(long id) => Route + id.ToString(CultureInfo.InvariantCulture) + "/";
    private static async Task<JsonNode> Body(HttpResponseMessage response, CancellationToken ct) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;
    private static void Status(HttpStatusCode expected, HttpResponseMessage response) =>
        Assert.Equal(expected, response.StatusCode);

    private static async Task<Cookies> Editor(Scenario f, string name, CancellationToken ct)
    {
        foreach (var action in new[] { "view", "add", "change", "delete" })
            await f.GrantResource(name, Resource, action, null, ct);
        return await f.SignIn(name, ct);
    }

    private static async Task<long> Create(Scenario f, Cookies actor, string name, CancellationToken ct,
        object? payload = null)
    {
        using var response = await f.Send(HttpMethod.Post, Route, actor, ct,
            payload ?? new { name, description = "Task14 synthetic", is_supplier = true });
        Status(HttpStatusCode.Created, response);
        return (await Body(response, ct))["pk"]!.GetValue<long>();
    }

    [Fact]
    public async Task CompanyLifecycle_CreatorGrantsPersistEditReloadAndRestrictiveDelete()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await Editor(f, "editor", ct);
        var id = await Create(f, editor, "T14 lifecycle", ct,
            new { name = "T14 lifecycle", description = "Initial", website = "https://example.invalid/company",
                email = "t14@example.invalid", tax_id = "T14-TAX", is_supplier = true,
                is_manufacturer = true, is_customer = true, active = true });
        Assert.Equal(new[] { "change", "view" }, await f.ResourceActions("editor", Resource, id, ct));

        using (var read = await f.Send(HttpMethod.Get, Detail(id), editor, ct))
        {
            Status(HttpStatusCode.OK, read);
            var data = await Body(read, ct);
            Assert.Equal("T14 lifecycle", data["name"]!.GetValue<string>());
            Assert.True(data["is_supplier"]!.GetValue<bool>());
            Assert.True(data["is_manufacturer"]!.GetValue<bool>());
            Assert.True(data["is_customer"]!.GetValue<bool>());
        }
        using (var patch = await f.Send(HttpMethod.Patch, Detail(id), editor, ct,
            new { description = "Edited", is_supplier = false }))
            Status(HttpStatusCode.OK, patch);
        await f.RestartAsync();
        using (var reload = await f.Send(HttpMethod.Get, Detail(id), editor, ct))
        {
            Status(HttpStatusCode.OK, reload);
            var data = await Body(reload, ct);
            Assert.Equal("Edited", data["description"]!.GetValue<string>());
            Assert.False(data["is_supplier"]!.GetValue<bool>());
            Assert.True(data["is_manufacturer"]!.GetValue<bool>());
        }
        using (var denied = await f.Send(HttpMethod.Delete, Detail(id), editor, ct))
            Status(HttpStatusCode.Forbidden, denied);
        await f.GrantResource("editor", Resource, "delete", id, ct);
        using (var delete = await f.Send(HttpMethod.Delete, Detail(id), editor, ct))
            Status(HttpStatusCode.NoContent, delete);
        Assert.Empty(await f.ResourceActions("editor", Resource, id, ct));
        using var gone = await f.Send(HttpMethod.Get, Detail(id), editor, ct);
        Status(HttpStatusCode.NotFound, gone);
    }

    [Fact]
    public async Task CompanyVisibility_FiltersBeforeCountPaginationAndHidesObjects()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await Editor(f, "editor", ct);
        var second = await Editor(f, "second", ct);
        var shown = await Create(f, editor, "T14 visible", ct);
        var hidden = await Create(f, second, "T14 hidden", ct);
        await f.GrantResource("reader", Resource, "view", null, ct);
        await f.GrantResource("reader", Resource, "view", shown, ct);
        var reader = await f.SignIn("reader", ct);

        using (var list = await f.Send(HttpMethod.Get, Route + "?search=T14&limit=1", reader, ct))
        {
            Status(HttpStatusCode.OK, list);
            var data = await Body(list, ct);
            Assert.Equal(1, data["count"]!.GetValue<int>());
            Assert.Equal(shown, Assert.Single(data["results"]!.AsArray())!["pk"]!.GetValue<long>());
            Assert.Null(data["next"]);
        }
        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Head, Options })
        {
            using var denied = await f.Send(method, Detail(hidden), reader, ct);
            Status(HttpStatusCode.NotFound, denied);
        }
        using (var blocked = await f.Send(HttpMethod.Post, Route, reader, ct,
            new { name = "T14 reader denied" }))
            Status(HttpStatusCode.Forbidden, blocked);
        using (var denied = await f.Send(HttpMethod.Get, Route, await f.SignIn("restricted", ct), ct))
            Status(HttpStatusCode.Forbidden, denied);
        using var anonymous = await f.Send(HttpMethod.Get, Route, null, ct);
        Status(HttpStatusCode.Unauthorized, anonymous);
    }

    [Fact]
    public async Task CompanyRoleFilters_ReflectRealMultiRoleTransitions()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var actor = await Editor(f, "editor", ct);
        var pk = await Create(f, actor, "T14 triple role", ct,
            new { name = "T14 triple role", is_supplier = true, is_manufacturer = true,
                is_customer = true, active = true });
        foreach (var flag in new[] { "is_supplier", "is_manufacturer", "is_customer" })
        {
            using var list = await f.Send(HttpMethod.Get, Route + "?" + flag + "=true&search=T14", actor, ct);
            Status(HttpStatusCode.OK, list);
            var data = await Body(list, ct);
            var results = data is JsonArray array ? array : data["results"]?.AsArray();
            Assert.NotNull(results);
            Assert.Contains(results!, row => row?["pk"]?.GetValue<long>() == pk);
        }
        using (var change = await f.Send(HttpMethod.Patch, Detail(pk), actor, ct,
            new { is_supplier = false, is_manufacturer = true, is_customer = true }))
            Status(HttpStatusCode.OK, change);
        using var supplierList = await f.Send(HttpMethod.Get, Route + "?is_supplier=true&search=T14", actor, ct);
        Status(HttpStatusCode.OK, supplierList);
        var json = await Body(supplierList, ct);
        var items = json is JsonArray a ? a : json["results"]!.AsArray();
        Assert.DoesNotContain(items, item => item?["pk"]?.GetValue<long>() == pk);
    }

    [Fact]
    public async Task CompanyValidation_RejectsInvalidAndDuplicateWithoutStateChange()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var actor = await Editor(f, "editor", ct);
        var id = await Create(f, actor, "T14 duplicate", ct,
            new { name = "T14 duplicate", email = "same@example.invalid" });
        var before = await f.DomainSnapshot(ct);
        using (var incompletePut = await f.Send(HttpMethod.Put, Detail(id), actor, ct,
            new { name = "T14 duplicate", description = "Currency intentionally omitted" }))
            Status(HttpStatusCode.BadRequest, incompletePut);
        Assert.Equal(before, await f.DomainSnapshot(ct));
        foreach (var payload in new object[] {
            new { name = "" },
            new { name = "T14 duplicate", email = "same@example.invalid" },
            new { name = "T14 invalid website", website = "javascript:alert(1)" },
            new { name = "T14 invalid email", email = "not-an-email" },
            new { name = "T14 unsupported", initial_supplier = new { sku = "do-not-create" } }
        })
        {
            using var denied = await f.Send(HttpMethod.Post, Route, actor, ct, payload);
            Status(HttpStatusCode.BadRequest, denied);
            Assert.Equal(before, await f.DomainSnapshot(ct));
        }

        var concurrentPayload = new { name = "T14 concurrent duplicate", email = "race@example.invalid" };
        var concurrent = await Task.WhenAll(
            f.Send(HttpMethod.Post, Route, actor, ct, concurrentPayload),
            f.Send(HttpMethod.Post, Route, actor, ct, concurrentPayload));
        using var first = concurrent[0];
        using var second = concurrent[1];
        Assert.Equal(1, concurrent.Count(response => response.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, concurrent.Count(response => response.StatusCode == HttpStatusCode.BadRequest));
        using var single = await f.Send(HttpMethod.Get, Route + "?name=T14 concurrent duplicate", actor, ct);
        Status(HttpStatusCode.OK, single);
        Assert.Single((await Body(single, ct)).AsArray());
    }

    [Fact]
    public async Task CompanyGrantManager_ProvisionsAndRevokesExactObjectGrantsWithAudit()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var editor = await Editor(f, "editor", ct);
        var id = await Create(f, editor, "T14 grant target", ct);
        await f.GrantResource("reader", Resource, "view", null, ct);
        var reader = await f.SignIn("reader", ct);

        Assert.True(await f.ManageCompanyGrant("editor", "reader", "view", id, true, ct));
        Assert.False(await f.ManageCompanyGrant("editor", "reader", "view", id, true, ct));
        Assert.True(await f.ManageCompanyGrant("editor", "reader", "change", id, true, ct));
        Assert.Equal(new[] { "change", "view" }, await f.ResourceActions("reader", Resource, id, ct));

        using (var read = await f.Send(HttpMethod.Get, Detail(id), reader, ct))
            Status(HttpStatusCode.OK, read);
        using (var edit = await f.Send(HttpMethod.Patch, Detail(id), reader, ct, new { description = "Delegated edit" }))
            Status(HttpStatusCode.OK, edit);

        Assert.True(await f.ManageCompanyGrant("editor", "reader", "change", id, false, ct));
        using (var deniedEdit = await f.Send(HttpMethod.Patch, Detail(id), reader, ct, new { description = "Must not persist" }))
            Status(HttpStatusCode.Forbidden, deniedEdit);
        using (var stillVisible = await f.Send(HttpMethod.Get, Detail(id), reader, ct))
            Status(HttpStatusCode.OK, stillVisible);

        Assert.True(await f.ManageCompanyGrant("editor", "reader", "view", id, false, ct));
        Assert.Empty(await f.ResourceActions("reader", Resource, id, ct));
        using (var hidden = await f.Send(HttpMethod.Get, Detail(id), reader, ct))
            Status(HttpStatusCode.NotFound, hidden);

        var audit = await f.ResourceAuditOperations("reader", Resource, id, ct);
        Assert.Equal(2, audit.Count(operation => operation == "grant"));
        Assert.Equal(2, audit.Count(operation => operation == "revoke"));
    }

    [Fact]
    public async Task CompanyMutation_RequiresCsrfAndAdvertisesOnlyAuthorizedOptions()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var actor = await Editor(f, "editor", ct);
        using (var options = await f.Send(Options, Route, actor, ct))
        {
            Status(HttpStatusCode.OK, options);
            Assert.NotNull((await Body(options, ct))["actions"]?["POST"]);
        }
        var before = await f.DomainSnapshot(ct);
        using (var csrf = await f.Send(HttpMethod.Post, Route, actor, ct, new { name = "T14 CSRF" }, csrf: false))
            Status(HttpStatusCode.Forbidden, csrf);
        Assert.Equal(before, await f.DomainSnapshot(ct));
        var id = await Create(f, actor, "T14 options", ct);
        using (var detail = await f.Send(Options, Detail(id), actor, ct))
        {
            Status(HttpStatusCode.OK, detail);
            var actions = (await Body(detail, ct))["actions"]!;
            Assert.NotNull(actions["PUT"]);
            Assert.Null(actions["DELETE"]);
        }
    }
}
