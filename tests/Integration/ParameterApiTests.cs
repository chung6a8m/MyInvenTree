using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using Scenario = MyInvenTree.IntegrationTests.PartApiTests.Scenario;
using Cookies = MyInvenTree.IntegrationTests.PartApiTests.Cookies;

namespace MyInvenTree.IntegrationTests;

// Initial RED: approved security/integrity invariants only. Refine exact wire
// values against reviewed Task 13 capture before enabling production endpoints.
public sealed class ParameterApiTests
{
    private const string Templates = "/api/parameter/template/";
    private const string Assignments = "/api/part/category/parameters/";
    private const string Parameters = "/api/parameter/";
    private const string TemplateResource = "parametertemplate";
    private const string AssignmentResource = "partcategoryparametertemplate";
    private const string ParameterResource = "parameter";
    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);
    private static string Detail(string route, long id) => route + Id(id) + "/";
    private static async Task<JsonNode> Body(HttpResponseMessage response, CancellationToken ct) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;
    private static void Status(HttpStatusCode expected, HttpResponseMessage response) =>
        Assert.Equal(expected, response.StatusCode);

    private static async Task<Cookies> Editor(Scenario f, string name, CancellationToken ct)
    {
        foreach (var resource in new[] { TemplateResource, AssignmentResource, ParameterResource })
            foreach (var action in new[] { "view", "add", "change", "delete" })
                await f.GrantResource(name, resource, action, null, ct);
        return await f.SignIn(name, ct);
    }

    private static async Task<long> Post(Scenario f, Cookies actor, string route, object payload, CancellationToken ct)
    {
        using var response = await f.Send(HttpMethod.Post, route, actor, ct, payload);
        Status(HttpStatusCode.Created, response);
        return (await Body(response, ct))["pk"]!.GetValue<long>();
    }

    private static Task<long> Template(Scenario f, Cookies actor, string name, CancellationToken ct) =>
        Post(f, actor, Templates, new { name, model_type = "part.part" }, ct);

    private static Task<long> Assign(Scenario f, Cookies actor, long category, long template, string value, CancellationToken ct) =>
        Post(f, actor, Assignments, new { category, template, default_value = value }, ct);

    private static Task<long> Value(Scenario f, Cookies actor, long part, long template, string data, CancellationToken ct) =>
        Post(f, actor, Parameters, new { model_type = "part.part", model_id = part, template, data }, ct);

    [Fact]
    public async Task TemplateLifecycle_ExactCreatorGrantsAndReload()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var actor = await Editor(f, "editor", ct);
        var pk = await Template(f, actor, "T13 lifecycle", ct);
        Assert.Equal(new[] { "change", "view" }, await f.ResourceActions("editor", TemplateResource, pk, ct));
        using (var update = await f.Send(HttpMethod.Patch, Detail(Templates, pk), actor, ct,
            new { description = "T13 changed" }))
            Status(HttpStatusCode.OK, update);
        await f.RestartAsync();
        using (var read = await f.Send(HttpMethod.Get, Detail(Templates, pk), actor, ct))
        {
            Status(HttpStatusCode.OK, read);
            Assert.Equal("T13 changed", (await Body(read, ct))["description"]!.GetValue<string>());
        }
        using (var denied = await f.Send(HttpMethod.Delete, Detail(Templates, pk), actor, ct))
            Status(HttpStatusCode.Forbidden, denied);
        await f.GrantResource("editor", TemplateResource, "delete", pk, ct);
        using var deleted = await f.Send(HttpMethod.Delete, Detail(Templates, pk), actor, ct);
        Status(HttpStatusCode.NoContent, deleted);
        Assert.Empty(await f.ResourceActions("editor", TemplateResource, pk, ct));
    }

    [Fact]
    public async Task CategoryAssignment_RejectsDuplicateAndInvalidDefaultAtomically()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var actor = await Editor(f, "editor", ct);
        var category = await f.SeedCategory("T13 category", "editor", ct);
        var template = await Post(f, actor, Templates,
            new { name = "T13 choice", model_type = "part.part", choices = "red,blue" }, ct);
        var assignment = await Assign(f, actor, category, template, "red", ct);
        var before = await f.DomainSnapshot(ct);
        using (var duplicate = await f.Send(HttpMethod.Post, Assignments, actor, ct,
            new { category, template, default_value = "blue" }))
            Status(HttpStatusCode.BadRequest, duplicate);
        using (var invalid = await f.Send(HttpMethod.Patch, Detail(Assignments, assignment), actor, ct,
            new { default_value = "green" }))
            Status(HttpStatusCode.BadRequest, invalid);
        Assert.Equal(before, await f.DomainSnapshot(ct));
        using var read = await f.Send(HttpMethod.Get, Detail(Assignments, assignment), actor, ct);
        Status(HttpStatusCode.OK, read);
        Assert.Equal("red", (await Body(read, ct))["default_value"]!.GetValue<string>());
    }

    [Fact]
    public async Task PartValue_RequiresTypedParentAndChoiceValidation()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var actor = await Editor(f, "editor", ct);
        var part = await f.SeedPart("T13 visible", null, "editor", ct);
        await f.Grant("editor", "change", part, ct);
        var hidden = await f.SeedPart("T13 hidden", null, "second", ct);
        var template = await Post(f, actor, Templates,
            new { name = "T13 choice", model_type = "part.part", choices = "red,blue" }, ct);
        var pk = await Value(f, actor, part, template, "red", ct);
        var before = await f.DomainSnapshot(ct);
        foreach (var body in new object[] {
            new { model_type = "auth.user", model_id = part, template, data = "red" },
            new { model_type = "part.part", model_id = hidden, template, data = "red" },
            new { model_type = "part.part", model_id = 2147483647L, template, data = "red" },
            new { model_type = "part.part", model_id = part, template, data = "blue" }
        })
        {
            using var rejected = await f.Send(HttpMethod.Post, Parameters, actor, ct, body);
            Status(HttpStatusCode.BadRequest, rejected);
        }
        using (var invalid = await f.Send(HttpMethod.Patch, Detail(Parameters, pk), actor, ct,
            new { data = "green" }))
            Status(HttpStatusCode.BadRequest, invalid);
        using (var reparent = await f.Send(HttpMethod.Patch, Detail(Parameters, pk), actor, ct,
            new { model_id = hidden }))
            Status(HttpStatusCode.BadRequest, reparent);
        Assert.Equal(before, await f.DomainSnapshot(ct));
        using var read = await f.Send(HttpMethod.Get, Detail(Parameters, pk), actor, ct);
        Status(HttpStatusCode.OK, read);
        Assert.Equal("red", (await Body(read, ct))["data"]!.GetValue<string>());
    }

    [Fact]
    public async Task InheritedDefaults_ClosestCategoryWinsAndNoDuplicateOnPartEdit()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var actor = await Editor(f, "editor", ct);
        var parent = await f.SeedCategory("T13 parent", "editor", ct);
        var child = await f.SeedCategory("T13 child", "editor", ct, parent);
        var template = await Template(f, actor, "T13 override", ct);
        var unique = await Post(f, actor, Templates, new { name = "T13 unique", model_type = "part.part", unique = 1 }, ct);
        _ = await Assign(f, actor, parent, template, "parent", ct);
        _ = await Assign(f, actor, child, template, "child", ct);
        _ = await Assign(f, actor, child, unique, "skip", ct);
        var part = await f.Create(actor, new { name = "T13 inherited", category = child, copy_category_parameters = true }, ct);
        var path = Parameters + "?model_type=part&model_id=" + Id(part);
        async Task AssertCopied()
        {
            using var list = await f.Send(HttpMethod.Get, path, actor, ct);
            Status(HttpStatusCode.OK, list);
            var value = Assert.Single((await Body(list, ct)).AsArray())!;
            Assert.Equal(template, value["template"]!.GetValue<long>());
            Assert.Equal("child", value["data"]!.GetValue<string>());
        }
        await AssertCopied();
        using (var edit = await f.Send(HttpMethod.Patch, Detail("/api/part/", part), actor, ct,
            new { description = "T13 edit" }))
            Status(HttpStatusCode.OK, edit);
        await f.RestartAsync();
        await AssertCopied();
        var noCopy = await f.Create(actor, new { name = "T13 no copy", category = child, copy_category_parameters = false }, ct);
        using var empty = await f.Send(HttpMethod.Get, Parameters + "?model_type=part&model_id=" + Id(noCopy), actor, ct);
        Status(HttpStatusCode.OK, empty);
        Assert.Empty((await Body(empty, ct)).AsArray());
    }

    [Fact]
    public async Task ConcurrentTemplateName_OneCaseInsensitiveWinner()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var first = await Editor(f, "editor", ct);
        var second = await Editor(f, "second", ct);
        var results = await Task.WhenAll(
            f.Send(HttpMethod.Post, Templates, first, ct, new { name = "T13 concurrent", model_type = "part.part" }),
            f.Send(HttpMethod.Post, Templates, second, ct, new { name = "t13 CONCURRENT", model_type = "part.part" }));
        try
        {
            var success = Assert.Single(results.Where(r => r.StatusCode == HttpStatusCode.Created));
            Assert.Single(results.Where(r => r.StatusCode == HttpStatusCode.BadRequest));
            var pk = (await Body(success, ct))["pk"]!.GetValue<long>();
            var winner = ReferenceEquals(success, results[0]) ? "editor" : "second";
            var loser = winner == "editor" ? "second" : "editor";
            Assert.Equal(new[] { "change", "view" }, await f.ResourceActions(winner, TemplateResource, pk, ct));
            Assert.Empty(await f.ResourceActions(loser, TemplateResource, pk, ct));
        }
        finally { foreach (var response in results) response.Dispose(); }
    }

    [Fact]
    public async Task ReferencedTemplate_CannotCascadeDelete()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var actor = await Editor(f, "editor", ct);
        var category = await f.SeedCategory("T13 linked category", "editor", ct);
        var template = await Template(f, actor, "T13 referenced", ct);
        var assignment = await Assign(f, actor, category, template, "value", ct);
        await f.GrantResource("editor", TemplateResource, "delete", template, ct);
        var before = await f.DomainSnapshot(ct);
        using (var deletion = await f.Send(HttpMethod.Delete, Detail(Templates, template), actor, ct))
            Status(HttpStatusCode.BadRequest, deletion);
        Assert.Equal(before, await f.DomainSnapshot(ct));
        using var read = await f.Send(HttpMethod.Get, Detail(Assignments, assignment), actor, ct);
        Status(HttpStatusCode.OK, read);
    }

    [Fact]
    public async Task NativeAndCompatibleUnits_KeepRawValueAndRealNumericProjection()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var actor = await Editor(f, "editor", ct);
        var first = await f.SeedPart("T13 native", null, "editor", ct);
        var second = await f.SeedPart("T13 compatible", null, "editor", ct);
        await f.Grant("editor", "change", first, ct);
        await f.Grant("editor", "change", second, ct);
        var length = await Post(f, actor, Templates,
            new { name = "T13 length", model_type = "part.part", units = "mm" }, ct);
        var checkbox = await Post(f, actor, Templates,
            new { name = "T13 checkbox", model_type = "part.part", checkbox = true }, ct);
        var native = await Value(f, actor, first, length, "10 mm", ct);
        var compatible = await Value(f, actor, second, length, "1 cm", ct);
        var boolean = await Value(f, actor, first, checkbox, "true", ct);
        async Task CheckValue(long pk, string raw, decimal numeric)
        {
            using var read = await f.Send(HttpMethod.Get, Detail(Parameters, pk), actor, ct);
            Status(HttpStatusCode.OK, read);
            var value = await Body(read, ct);
            Assert.Equal(raw, value["data"]!.GetValue<string>());
            Assert.Equal(numeric, value["data_numeric"]!.GetValue<decimal>());
        }
        await f.RestartAsync();
        await CheckValue(native, "10 mm", 10m);
        await CheckValue(compatible, "1 cm", 10m);
        await CheckValue(boolean, "True", 1m);
        var before = await f.DomainSnapshot(ct);
        using (var invalid = await f.Send(HttpMethod.Patch, Detail(Parameters, native), actor, ct,
            new { data = "1 kg" }))
            Status(HttpStatusCode.BadRequest, invalid);
        Assert.Equal(before, await f.DomainSnapshot(ct));
        await CheckValue(native, "10 mm", 10m);
    }

    [Fact]
    public async Task ParameterVisibility_RequiresExactChildParentAndTemplateGrants()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var owner = await Editor(f, "editor", ct);
        var observer = await Editor(f, "second", ct);
        var part = await f.SeedPart("T13 protected parent", null, "editor", ct);
        await f.Grant("editor", "change", part, ct);
        var template = await Template(f, owner, "T13 protected template", ct);
        var pk = await Value(f, owner, part, template, "visible only with all grants", ct);
        var listPath = Parameters + "?model_type=part&model_id=" + Id(part);
        async Task Hidden()
        {
            using var list = await f.Send(HttpMethod.Get, listPath, observer, ct);
            Status(HttpStatusCode.OK, list);
            Assert.Empty((await Body(list, ct)).AsArray());
            using var detail = await f.Send(HttpMethod.Get, Detail(Parameters, pk), observer, ct);
            Status(HttpStatusCode.NotFound, detail);
            using var options = await f.Send(new HttpMethod("OPTIONS"), Detail(Parameters, pk), observer, ct);
            Status(HttpStatusCode.NotFound, options);
        }
        await Hidden(); // collection grant is not a wildcard
        await f.GrantResource("second", ParameterResource, "view", pk, ct);
        await Hidden(); // child only
        await f.GrantResource("second", "part", "view", part, ct);
        await Hidden(); // child + parent, but not template
        await f.GrantResource("second", TemplateResource, "view", template, ct);
        using (var list = await f.Send(HttpMethod.Get, listPath, observer, ct))
        {
            Status(HttpStatusCode.OK, list);
            Assert.Equal(pk, Assert.Single((await Body(list, ct)).AsArray())!["pk"]!.GetValue<long>());
        }
        using (var detail = await f.Send(HttpMethod.Get, Detail(Parameters, pk), observer, ct))
            Status(HttpStatusCode.OK, detail);
        await f.GrantResource("second", ParameterResource, "change", pk, ct);
        var before = await f.DomainSnapshot(ct);
        using (var denied = await f.Send(HttpMethod.Patch, Detail(Parameters, pk), observer, ct,
            new { data = "unauthorized parent change" }))
            Assert.Contains(denied.StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound });
        Assert.Equal(before, await f.DomainSnapshot(ct));
        await f.GrantResource("second", "part", "change", part, ct);
        using (var update = await f.Send(HttpMethod.Patch, Detail(Parameters, pk), observer, ct,
            new { data = "authorized change" }))
            Status(HttpStatusCode.OK, update);
    }

    [Fact]
    public async Task UniqueValues_RejectCaseAndNormalizedUnitDuplicatesIncludingConcurrentWrites()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var actor = await Editor(f, "editor", ct);
        var other = await Editor(f, "second", ct);
        var first = await f.SeedPart("T13 unique first", null, "editor", ct);
        var second = await f.SeedPart("T13 unique second", null, "second", ct);
        await f.Grant("editor", "change", first, ct);
        await f.Grant("second", "change", second, ct);
        foreach (var mode in new[] { 1, 2 })
        {
            var text = await Post(f, actor, Templates,
                new { name = "T13 unique text " + mode, model_type = "part.part", unique = mode }, ct);
            var units = await Post(f, actor, Templates,
                new { name = "T13 unique length " + mode, model_type = "part.part", unique = mode, units = "mm" }, ct);
            await f.GrantResource("second", TemplateResource, "view", text, ct);
            await f.GrantResource("second", TemplateResource, "view", units, ct);
            _ = await Value(f, actor, first, text, "Alpha", ct);
            var before = await f.DomainSnapshot(ct);
            using (var duplicate = await f.Send(HttpMethod.Post, Parameters, other, ct,
                new { model_type = "part.part", model_id = second, template = text, data = "alpha" }))
                Status(HttpStatusCode.BadRequest, duplicate);
            Assert.Equal(before, await f.DomainSnapshot(ct));
            var results = await Task.WhenAll(
                f.Send(HttpMethod.Post, Parameters, actor, ct,
                    new { model_type = "part.part", model_id = first, template = units, data = "10 mm" }),
                f.Send(HttpMethod.Post, Parameters, other, ct,
                    new { model_type = "part.part", model_id = second, template = units, data = "1 cm" }));
            try
            {
                var winner = Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
                Assert.Single(results, r => r.StatusCode == HttpStatusCode.BadRequest);
                var pk = (await Body(winner, ct))["pk"]!.GetValue<long>();
                var winnerName = ReferenceEquals(winner, results[0]) ? "editor" : "second";
                var loserName = winnerName == "editor" ? "second" : "editor";
                var loser = winnerName == "editor" ? other : actor;
                var loserPart = winnerName == "editor" ? second : first;
                Assert.Equal(new[] { "change", "view" }, await f.ResourceActions(winnerName, ParameterResource, pk, ct));
                Assert.Empty(await f.ResourceActions(loserName, ParameterResource, pk, ct));
                // A distinct normalized value is allowed; PATCH must also enforce uniqueness.
                var distinct = await Value(f, loser, loserPart, units, "20 mm", ct);
                before = await f.DomainSnapshot(ct);
                using (var duplicate = await f.Send(HttpMethod.Patch, Detail(Parameters, distinct), loser, ct,
                    new { data = "1 cm" }))
                    Status(HttpStatusCode.BadRequest, duplicate);
                Assert.Equal(before, await f.DomainSnapshot(ct));
            }
            finally { foreach (var response in results) response.Dispose(); }
        }
    }

    [Fact]
    public async Task ParentGrantRevocation_LinearizesWithParameterMutation()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var actor = await Editor(f, "editor", ct);
        var part = await f.Create(actor, new { name = "T13 revoke parent" }, ct);
        var template = await Template(f, actor, "T13 revoke template", ct);
        var pk = await Value(f, actor, part, template, "Original", ct);
        var revoke = f.ManageGrant("second", "editor", "change", part, false, ct);
        var write = f.Send(HttpMethod.Patch, Detail(Parameters, pk), actor, ct, new { data = "Concurrent" });
        await Task.WhenAll(revoke, write);
        Assert.True(await revoke);
        using var response = await write;
        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Forbidden });
        using (var read = await f.Send(HttpMethod.Get, Detail(Parameters, pk), actor, ct))
        {
            Status(HttpStatusCode.OK, read);
            Assert.Equal(response.StatusCode == HttpStatusCode.OK ? "Concurrent" : "Original",
                (await Body(read, ct))["data"]!.GetValue<string>());
        }
        Assert.Equal(new[] { "view" }, await f.ExactActions("editor", part, ct));
        var before = await f.DomainSnapshot(ct);
        using (var denied = await f.Send(HttpMethod.Patch, Detail(Parameters, pk), actor, ct,
            new { data = "After revoke" }))
            Status(HttpStatusCode.Forbidden, denied);
        Assert.Equal(before, await f.DomainSnapshot(ct));
    }

    [Fact]
    public async Task StaffWithoutGrants_DeniedAndReadOnlyCannotWrite()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = await Scenario.Start(ct);
        var restricted = await f.SignIn("restricted", ct);
        foreach (var route in new[] { Templates, Assignments, Parameters })
        {
            using var response = await f.Send(HttpMethod.Get, route, restricted, ct);
            Status(HttpStatusCode.Forbidden, response);
        }
        await f.GrantResource("reader", TemplateResource, "view", null, ct);
        var reader = await f.SignIn("reader", ct);
        using (var read = await f.Send(HttpMethod.Get, Templates, reader, ct))
            Status(HttpStatusCode.OK, read);
        using (var denied = await f.Send(HttpMethod.Post, Templates, reader, ct, new { name = "T13 denied" }))
            Status(HttpStatusCode.Forbidden, denied);
        using var anonymous = await f.Send(HttpMethod.Get, Templates, null, ct);
        Status(HttpStatusCode.Unauthorized, anonymous);
    }
}
