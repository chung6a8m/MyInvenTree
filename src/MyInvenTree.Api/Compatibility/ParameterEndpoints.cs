using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MyInvenTree.Api.Security;
using MyInvenTree.Core.Modules.Catalog.Categories;
using MyInvenTree.Core.Modules.Catalog.Parameters;
using MyInvenTree.Core.Security;
using MyInvenTree.Infrastructure.Persistence;
using MyInvenTree.Infrastructure.Security;
using Npgsql;
using static MyInvenTree.Infrastructure.Security.ParameterGrantManager;

namespace MyInvenTree.Api.Compatibility;

internal static class ParameterEndpoints
{
    public static void MapMyInvenTreeParameters(this WebApplication app)
    {
        foreach (var (route, resource) in new[] { ("/api/parameter/template/", Template),
            ("/api/part/category/parameters/", Assignment), ("/api/parameter/", Value) })
        {
            app.MapMethods(route, ["GET", "HEAD", "OPTIONS", "POST"],
                (HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor, OpaqueSessionStore sessions,
                    IOptions<PartSettings> settings, TimeProvider clock, CancellationToken ct) =>
                    HandleAsync(http, db, actor, sessions, settings.Value, clock, resource, null, ct)).RequireAuthorization();
            app.MapMethods(route + "{id:long:min(1)}/", ["GET", "HEAD", "OPTIONS", "PATCH", "PUT", "DELETE"],
                (long id, HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor, OpaqueSessionStore sessions,
                    IOptions<PartSettings> settings, TimeProvider clock, CancellationToken ct) =>
                    HandleAsync(http, db, actor, sessions, settings.Value, clock, resource, id, ct)).RequireAuthorization();
        }
    }

    internal sealed record Record(long Id, long? ParentId, long TemplateId, object Entity);
    private static IResult Error(string field, string message) =>
        Results.Json(new Dictionary<string, string[]> { [field] = [message] }, statusCode: 400);
    private static IResult Unauthorized() => Results.Json(new { detail = "Authentication credentials were not provided." }, statusCode: 401);
    private static IResult Forbidden() => Results.Json(new { detail = "You do not have permission to perform this action." }, statusCode: 403);
    private static IResult Missing() => Results.Json(new { detail = "Not found." }, statusCode: 404);
    private static bool Flag(string? value) => PartInput.TryBool(value, out var flag) && flag;
    private static bool Include(HttpRequest request, string field) =>
        !request.Query.ContainsKey(field) || Flag(request.Query[field].LastOrDefault());
    private static IResult Head(HttpContext http)
    {
        http.Response.ContentType = "application/json";
        return Results.Ok();
    }

    private static async Task<IResult> HandleAsync(HttpContext http, MyInvenTreeDbContext db, ICurrentActor current,
        OpaqueSessionStore sessions, PartSettings settings, TimeProvider clock, string resource, long? id, CancellationToken ct)
    {
        AuthTransport.NoStore(http);
        http.Response.Headers.Vary = "Accept, origin, Accept-Language, Cookie";
        if (http.Request.Path.Value?.EndsWith('/') != true || (id.HasValue && !CategoryRules.IsValidId(id.Value))) return Missing();
        if (!current.IsAuthenticated || !long.TryParse(current.SubjectId, NumberStyles.None, CultureInfo.InvariantCulture,
                out var actor) || actor <= 0 || !AuthTransport.IsAllowed(http)) return Unauthorized();
        var method = http.Request.Method;
        var read = HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
        Dictionary<string, JsonElement> input = new(StringComparer.Ordinal);
        IResult? inputError = null;
        // Bound the client body and parse it before acquiring any authorization locks.
        if (!read || HttpMethods.IsOptions(method))
        {
            try { input = await PartInput.Read(http.Request, ct); }
            catch (PartValidation e) { inputError = Error(e.Field, e.Message); }
            catch (JsonException) { inputError = Error("non_field_errors", "Invalid JSON."); }
        }
        return read
            ? await ReadAsync(http, db, sessions, settings, resource, actor, id, input, inputError, ct)
            : await WriteAsync(http, db, sessions, settings, clock, resource, actor, id, input, inputError, ct);
    }

    private static async Task<Record[]> VisibleAsync(MyInvenTreeDbContext db, ParameterAccess access,
        string resource, long? id, CancellationToken ct)
    {
        if (resource == Template)
            return access.Templates.Values.Where(t => id is null || t.Id == id)
                .Select(t => new Record(t.Id, null, t.Id, t)).ToArray();
        if (resource == Assignment)
            return (await access.Assignments(db).Where(a => id == null || a.Id == id).ToArrayAsync(ct))
                .Select(a => new Record(a.Id, a.CategoryId, a.TemplateId, a)).ToArray();
        return (await access.Values(db).Where(p => id == null || p.Id == id).ToArrayAsync(ct))
            .Select(p => new Record(p.Id, p.PartId, p.TemplateId, p)).ToArray();
    }

    private static bool CanChange(ParameterAccess access, string resource, Record row, string action, PartSettings settings) =>
        access.Grants.Object(action, row.Id, resource) &&
        (row.ParentId is not long parent || access.ParentAllows(resource, parent, action)) &&
        (resource != Value || !settings.EnableLocking || !access.Parts[row.ParentId!.Value].Locked);

    private static async Task<IResult> ReadAsync(HttpContext http, MyInvenTreeDbContext db, OpaqueSessionStore sessions,
        PartSettings settings, string resource, long actor, long? id, Dictionary<string, JsonElement> input,
        IResult? inputError, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if ((await sessions.ResolveAsync(AuthTransport.Session(http), ct))?.AccountId != actor) return Unauthorized();
        var grants = await CategoryAccess.LoadAsync(db, actor, ct);
        if (!grants.Collection("view", resource)) return Forbidden();
        var access = await ParameterAccess.LoadAsync(db, grants, ct);
        var rows = await VisibleAsync(db, access, resource, id, ct);
        var row = id.HasValue ? rows.SingleOrDefault() : null;
        if (id.HasValue && row is null) return Missing();
        if (inputError is not null) return inputError;

        var canCreate = id is null && grants.Collection("add", resource) &&
            (resource == Template || (grants.Collection("view", Template) &&
                grants.Collection("view", resource == Assignment ? CategoryAccess.Resource : PartAccess.Resource)));
        // Context only narrows authority. Check both body and query (including
        // disagreement), parent locking, and existence of eligible visible choices.
        if (canCreate && resource != Template)
            canCreate = HasCreateContext(http.Request, input, access, resource, settings);
        var referenced = row is not null && resource == Template && await ReferencedAsync(db, row.Id, ct);
        var change = row is not null && CanChange(access, resource, row, "change", settings);
        var delete = row is not null && CanChange(access, resource, row, "delete", settings);
        if (referenced) delete = false;
        http.Response.Headers.Allow = "GET, HEAD, OPTIONS" + (canCreate ? ", POST" : "") +
            (change ? ", PUT, PATCH" : "") + (delete ? ", DELETE" : "");
        IResult result;
        if (HttpMethods.IsOptions(http.Request.Method))
            result = ParameterMetadata.Build(resource, row is not null, canCreate, change, delete, http.Request, referenced);
        else
        {
            var user = await db.AuthUsers.AsNoTracking().SingleAsync(u => u.Id == actor, ct);
            if (row is not null)
                result = HttpMethods.IsHead(http.Request.Method) ? Head(http) : Results.Json(Project(row, access, user, http.Request));
            else
            {
                result = Query(http, resource, rows, access, user, out var valid);
                if (valid && HttpMethods.IsHead(http.Request.Method)) result = Head(http);
            }
        }
        await tx.CommitAsync(ct);
        return result;
    }

    private static bool TryContextId(HttpRequest request, Dictionary<string, JsonElement> input,
        string field, out long? id)
    {
        id = null;
        if (request.Query.TryGetValue(field, out var query))
        {
            if (query.Count != 1 || !PartInput.TryId(query[0], out var parsed)) return false;
            id = parsed;
        }
        if (input.TryGetValue(field, out var raw))
        {
            if (!TryId(raw, out var parsed) || (id.HasValue && id.Value != parsed)) return false;
            id = parsed;
        }
        return true;
    }

    private static bool HasCreateContext(HttpRequest request, Dictionary<string, JsonElement> input,
        ParameterAccess access, string resource, PartSettings settings)
    {
        var parentField = resource == Assignment ? "category" : "model_id";
        if (!TryContextId(request, input, parentField, out var parent) ||
            !TryContextId(request, input, "template", out var template)) return false;
        if (resource == Value)
        {
            if (request.Query.TryGetValue("model_type", out var modelQuery) &&
                (modelQuery.Count != 1 || !ParameterRules.IsPartModel(modelQuery[0]))) return false;
            if (input.TryGetValue("model_type", out var model) &&
                (model.ValueKind != JsonValueKind.String || !ParameterRules.IsPartModel(model.GetString()))) return false;
        }
        bool EligibleParent(long pk) => access.ParentAllows(resource, pk, "change") &&
            (resource != Value || !settings.EnableLocking || !access.Parts[pk].Locked);
        bool EligibleTemplate(long pk) => access.Templates.TryGetValue(pk, out var t) && t.Enabled;
        var parents = resource == Assignment
            ? access.Categories.Nodes.Select(n => n.Id)
            : access.Parts.Keys.AsEnumerable();
        return (parent is long p ? EligibleParent(p) : parents.Any(EligibleParent)) &&
            (template is long t ? EligibleTemplate(t) : access.Templates.Keys.Any(EligibleTemplate));
    }

    internal static Dictionary<string, object?> TemplateRow(CatalogParameterTemplate t) => new()
    {
        ["pk"] = t.Id, ["name"] = t.Name, ["description"] = t.Description, ["model_type"] = ParameterRules.ModelType,
        ["units"] = t.Units, ["choices"] = t.Choices, ["checkbox"] = t.Checkbox,
        ["unique"] = t.UniqueMode, ["enabled"] = t.Enabled, ["selectionlist"] = null
    };

    private static Dictionary<string, object?> Project(Record row, ParameterAccess access, AuthUser user, HttpRequest request)
    {
        if (row.Entity is CatalogParameterTemplate t) return TemplateRow(t);
        var template = access.Templates[row.TemplateId];
        Dictionary<string, object?> result;
        if (row.Entity is CatalogCategoryParameterTemplate a)
        {
            result = new() { ["pk"] = a.Id, ["category"] = a.CategoryId, ["template"] = a.TemplateId,
                ["default_value"] = a.DefaultValue };
            if (Include(request, "category_detail"))
                result["category_detail"] = access.Categories.Row(access.Categories.Nodes.Single(n => n.Id == a.CategoryId));
        }
        else
        {
            var p = (CatalogPartParameter)row.Entity;
            // There is no generic user-directory capability in this slice.
            // Expose actor detail only for the requesting account, not hidden IDs.
            var ownActor = p.UpdatedById == user.Id;
            result = new() { ["pk"] = p.Id, ["model_type"] = ParameterRules.ModelType, ["model_id"] = p.PartId,
                ["template"] = p.TemplateId, ["data"] = p.Data, ["data_numeric"] = p.DataNumeric, ["note"] = p.Note,
                ["updated"] = p.UpdatedAtUtc, ["updated_by"] = ownActor ? p.UpdatedById : null };
            if (Include(request, "updated_by_detail"))
                result["updated_by_detail"] = ownActor ? new { pk = user.Id, username = user.Username, name = user.DisplayName } : null;
        }
        if (Include(request, "template_detail")) result["template_detail"] = TemplateRow(template);
        return result;
    }

    private static IResult Query(HttpContext http, string resource, IEnumerable<Record> rows, ParameterAccess access,
        AuthUser user, out bool valid)
    {
        valid = false;
        var q = http.Request.Query;
        string? Q(string name) => q[name].LastOrDefault();
        var allowed = new HashSet<string>(["search", "ordering", "limit", "offset", "context"], StringComparer.Ordinal);
        allowed.UnionWith(resource switch
        {
            Template => ["for_model", "model_type", "has_choices", "has_units", "checkbox", "enabled"],
            Assignment => ["category", "cascade", "template", "template_detail", "category_detail"],
            _ => ["model_type", "model_id", "template", "template_detail", "updated_by_detail", "updated_by", "enabled"]
        });
        foreach (var key in q.Keys)
            if (!allowed.Contains(key)) return Error(key, "This query option is not supported in Task 13.");
        foreach (var modelField in new[] { "for_model", "model_type" })
            if (Q(modelField) is { Length: > 0 } model && !ParameterRules.IsPartModel(model)) rows = [];
        CatalogParameterTemplate T(Record row) => access.Templates[row.TemplateId];
        foreach (var flag in new[] { "checkbox", "has_choices", "has_units", "enabled" })
            if (Q(flag) is { Length: > 0 } raw)
            {
                if (!PartInput.TryBool(raw, out var value)) return Error(flag, "Must be a valid boolean.");
                rows = rows.Where(row => (flag switch
                {
                    "checkbox" => T(row).Checkbox, "has_choices" => T(row).Choices.Length > 0,
                    "has_units" => T(row).Units.Length > 0, _ => T(row).Enabled
                }) == value);
            }
        if (Q("category") is { Length: > 0 } categoryText)
        {
            if (!PartInput.TryId(categoryText, out var category)) return Error("category", "Invalid choice");
            var cascade = true;
            if (Q("cascade") is { Length: > 0 } raw && !PartInput.TryBool(raw, out cascade))
                return Error("cascade", "Must be a valid boolean.");
            var ancestors = access.Categories.Graph.Path(category).Select(n => n.Id).ToArray();
            rows = access.Categories.Graph.Contains(category) ?
                rows.Where(r => r.ParentId is long parent && (parent == category || (cascade && ancestors.Contains(parent)))) : [];
        }
        foreach (var field in new[] { "template", "model_id", "updated_by" })
            if (Q(field) is { Length: > 0 } text)
            {
                if (!PartInput.TryId(text, out var id)) return Error(field, "Invalid choice");
                rows = field switch
                {
                    "template" => rows.Where(r => r.TemplateId == id),
                    "model_id" => rows.Where(r => r.ParentId == id),
                    _ => id == user.Id ? rows.Where(r => r.Entity is CatalogPartParameter p && p.UpdatedById == id) : []
                };
            }
        foreach (var field in new[] { "template_detail", "category_detail", "updated_by_detail" })
            if (Q(field) is { Length: > 0 } raw && !PartInput.TryBool(raw, out _))
                return Error(field, "Must be a valid boolean.");
        if (Q("search") is { Length: > 0 } search)
        {
            if (search.Length > 512) return Error("search", "Search is too long.");
            var terms = search.Split([' ', ',', '\t'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            rows = rows.Where(r => terms.All(term => new[] { T(r).Name, T(r).Description, T(r).Units, T(r).Choices,
                r.Entity is CatalogPartParameter p ? p.Data : null,
                r.Entity is CatalogPartParameter v ? v.Note : null,
                r.Entity is CatalogCategoryParameterTemplate a ? a.DefaultValue : null }
                .Any(s => s?.Contains(term, StringComparison.OrdinalIgnoreCase) == true)));
        }
        IComparable? Key(Record r, string field) => field switch
        {
            "pk" or "id" => r.Id, "name" => T(r).Name, "units" => T(r).Units, "description" => T(r).Description,
            "category" or "model_id" => r.ParentId, "template" => r.TemplateId, "data" => (r.Entity as CatalogPartParameter)?.Data,
            "data_numeric" => (r.Entity as CatalogPartParameter)?.DataNumeric, "updated" => (r.Entity as CatalogPartParameter)?.UpdatedAtUtc,
            "updated_by" => (r.Entity as CatalogPartParameter)?.UpdatedById == user.Id ? user.Id : null,
            "default_value" => (r.Entity as CatalogCategoryParameterTemplate)?.DefaultValue, _ => null
        };
        var orders = (Q("ordering") ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (orders.Length == 0) orders = ["name"];
        var supportedOrders = new[] { "id", "pk", "name", "units", "description", "category", "model_id",
            "template", "data", "data_numeric", "updated", "updated_by", "default_value" };
        if (orders.Any(o => !supportedOrders.Contains(o.TrimStart('-')))) return Error("ordering", "Invalid ordering field.");
        var comparer = Comparer<IComparable?>.Create((a, b) => a is null ? b is null ? 0 : 1 :
            b is null ? -1 : a is string x && b is string y ? StringComparer.Ordinal.Compare(x, y) : a.CompareTo(b));
        IOrderedEnumerable<Record>? sorted = null;
        foreach (var order in orders)
        {
            Func<Record, IComparable?> selector = r => Key(r, order.TrimStart('-'));
            var desc = order.StartsWith('-');
            sorted = sorted is null ? (desc ? rows.OrderByDescending(selector, comparer) : rows.OrderBy(selector, comparer))
                : (desc ? sorted.ThenByDescending(selector, comparer) : sorted.ThenBy(selector, comparer));
        }
        var all = sorted!.ThenBy(r => r.Id).ToArray();
        object Row(Record r) => Project(r, access, user, http.Request);
        if (string.IsNullOrEmpty(Q("limit")))
        {
            valid = true;
            return Results.Json(all.Select(Row).ToArray());
        }
        if (!int.TryParse(Q("limit"), NumberStyles.None, CultureInfo.InvariantCulture, out var limit) || limit is < 1 or > 500)
            return Error("limit", "Page size must be between 1 and 500.");
        var offset = 0;
        if (!string.IsNullOrEmpty(Q("offset")) && (!int.TryParse(Q("offset"), NumberStyles.None,
            CultureInfo.InvariantCulture, out offset) || offset < 0)) return Error("offset", "A non-negative integer is required.");
        string Link(int next)
        {
            var pairs = q.Where(x => x.Key is not ("offset" or "limit")).ToDictionary(x => x.Key, x => x.Value.LastOrDefault());
            pairs["limit"] = limit.ToString(CultureInfo.InvariantCulture);
            if (next > 0) pairs["offset"] = next.ToString(CultureInfo.InvariantCulture);
            return QueryHelpers.AddQueryString(http.Request.Scheme + "://" + http.Request.Host + http.Request.Path, pairs);
        }
        valid = true;
        return Results.Json(new { count = all.Length, next = (long)offset + limit < all.Length ? Link(offset + limit) : null,
            previous = offset > 0 ? Link(Math.Max(0, offset - limit)) : null, results = all.Skip(offset).Take(limit).Select(Row).ToArray() });
    }

    private static bool TryId(JsonElement value, out long id)
    {
        id = 0;
        return (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out id) && CategoryRules.IsValidId(id)) ||
            (value.ValueKind == JsonValueKind.String && PartInput.TryId(value.GetString(), out id));
    }
    private static long IdField(Dictionary<string, JsonElement> input, string field, long? existing, bool required)
    {
        if (!input.TryGetValue(field, out var raw))
        {
            if (!existing.HasValue) throw new ParameterValidation(field, "This field is required.");
            return existing.Value;
        }
        if (!TryId(raw, out var id) || (existing.HasValue && existing.Value != id))
            throw new ParameterValidation(field, "Invalid choice");
        return id;
    }
    private static string Text(Dictionary<string, JsonElement> input, string field, string? existing = "", bool required = false,
        bool scalar = false)
    {
        if (!input.TryGetValue(field, out var raw))
        {
            if (required) throw new ParameterValidation(field, "This field is required.");
            return existing ?? "";
        }
        if (raw.ValueKind == JsonValueKind.String) return raw.GetString()!;
        if (scalar && raw.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False) return raw.GetRawText();
        throw new ParameterValidation(field, "Not a valid string.");
    }
    private static void Only(Dictionary<string, JsonElement> input, params string[] allowed)
    {
        foreach (var field in input.Keys)
            if (!allowed.Contains(field, StringComparer.Ordinal))
                throw new ParameterValidation(field, "This field is not supported in Task 13.");
    }
    private static void Model(Dictionary<string, JsonElement> input, bool required = false)
    {
        if (!input.TryGetValue("model_type", out var raw))
        {
            if (required) throw new ParameterValidation("model_type", "This field is required.");
            return;
        }
        if (raw.ValueKind != JsonValueKind.String || !ParameterRules.IsPartModel(raw.GetString()))
            throw new ParameterValidation("model_type", "Invalid choice");
    }
    private static async Task<bool> ReferencedAsync(MyInvenTreeDbContext db, long id, CancellationToken ct) =>
        await db.CatalogCategoryParameterTemplates.AnyAsync(a => a.TemplateId == id, ct) ||
        await db.CatalogPartParameters.AnyAsync(p => p.TemplateId == id, ct);

    private static async Task<Record> SaveTemplate(MyInvenTreeDbContext db, Dictionary<string, JsonElement> input,
        Record? existing, bool full, CancellationToken ct)
    {
        Only(input, "name", "description", "model_type", "units", "choices", "checkbox", "unique", "enabled", "selectionlist");
        Model(input);
        if (input.TryGetValue("selectionlist", out var selection) && selection.ValueKind != JsonValueKind.Null)
            throw new ParameterValidation("selectionlist", "Selection lists are not supported in Task 13.");
        var row = existing is null ? new CatalogParameterTemplate()
            : await db.CatalogParameterTemplates.SingleAsync(t => t.Id == existing.Id, ct);
        var unique = row.UniqueMode;
        if (input.TryGetValue("unique", out var uniqueValue) &&
            !int.TryParse(uniqueValue.ValueKind == JsonValueKind.String ? uniqueValue.GetString() : uniqueValue.GetRawText(),
                NumberStyles.None, CultureInfo.InvariantCulture, out unique)) throw new ParameterValidation("unique", "Invalid choice");
        bool Bool(string key, bool previous) => input.TryGetValue(key, out var raw) ? PartInput.Bool(raw, key) : previous;
        var definition = ParameterRules.ValidateTemplate(new(Text(input, "name", row.Name, full),
            Text(input, "description", row.Description), Text(input, "units", row.Units),
            Text(input, "choices", row.Choices), Bool("checkbox", row.Checkbox), unique, Bool("enabled", row.Enabled)));
        if (existing is not null && (definition.Units != row.Units || definition.Choices != row.Choices ||
            definition.Checkbox != row.Checkbox || definition.UniqueMode != row.UniqueMode) && await ReferencedAsync(db, row.Id, ct))
            throw new ParameterValidation("non_field_errors", "Cannot change a referenced template's value definition.");
        row.Name = definition.Name; row.Description = definition.Description; row.Units = definition.Units;
        row.Choices = definition.Choices; row.Checkbox = definition.Checkbox; row.UniqueMode = definition.UniqueMode;
        row.Enabled = definition.Enabled;
        if (existing is null) db.CatalogParameterTemplates.Add(row);
        await db.SaveChangesAsync(ct);
        return new(row.Id, null, row.Id, row);
    }

    private static CatalogParameterTemplate TemplateFor(ParameterAccess access, long id, bool creating)
    {
        if (!access.Templates.TryGetValue(id, out var template) || (creating && !template.Enabled))
            throw new ParameterValidation("template", "Invalid choice");
        return template;
    }
    private static async Task<Record> SaveAssignment(MyInvenTreeDbContext db, ParameterAccess access,
        Dictionary<string, JsonElement> input, Record? existing, bool full, CancellationToken ct)
    {
        Only(input, "category", "template", "default_value");
        var category = IdField(input, "category", existing?.ParentId, full);
        var templateId = IdField(input, "template", existing?.TemplateId, full);
        if (!access.ParentAllows(Assignment, category, "change")) throw new ParameterValidation("category", "Invalid choice");
        var template = TemplateFor(access, templateId, existing is null);
        var row = existing is null ? new CatalogCategoryParameterTemplate { CategoryId = category, TemplateId = templateId }
            : await db.CatalogCategoryParameterTemplates.SingleAsync(a => a.Id == existing.Id, ct);
        var raw = ParameterRules.Text(Text(input, "default_value", row.DefaultValue, scalar: true), "default_value", ParameterRules.ValueLength);
        _ = ParameterRules.ValidateValue(ParameterMutation.Definition(template), raw, categoryDefault: true);
        row.DefaultValue = raw;
        if (existing is null) db.CatalogCategoryParameterTemplates.Add(row);
        await db.SaveChangesAsync(ct);
        return new(row.Id, row.CategoryId, row.TemplateId, row);
    }

    private static async Task<Record> SaveValue(MyInvenTreeDbContext db, ParameterAccess access,
        Dictionary<string, JsonElement> input, Record? existing, bool full, long actor,
        PartSettings settings, TimeProvider clock, CancellationToken ct)
    {
        Only(input, "model_type", "model_id", "template", "data", "note");
        Model(input, existing is null);
        var partId = IdField(input, "model_id", existing?.ParentId, full);
        var templateId = IdField(input, "template", existing?.TemplateId, full);
        if (!access.ParentAllows(Value, partId, "change")) throw new ParameterValidation("model_id", "Invalid choice");
        if (settings.EnableLocking && access.Parts[partId].Locked)
            throw new ParameterValidation("non_field_errors", "Cannot modify parameters of a locked part");
        var template = TemplateFor(access, templateId, existing is null);
        var row = existing is null ? new CatalogPartParameter { PartId = partId, TemplateId = templateId }
            : await db.CatalogPartParameters.SingleAsync(p => p.Id == existing.Id, ct);
        var supplied = input.ContainsKey("data");
        // A copied blank default may be retained by a note-only PATCH, not supplied
        // as a new manual blank value.
        var value = !supplied && !full ? new ParameterValue(row.Data, row.DataNumeric) :
            ParameterRules.ValidateValue(ParameterMutation.Definition(template), Text(input, "data", row.Data, full, scalar: true));
        await ParameterMutation.CheckUniqueAsync(db, template, value, row.Id, ct);
        row.Data = value.Data; row.DataNumeric = value.DataNumeric;
        row.Note = ParameterRules.Text(Text(input, "note", row.Note), "note", ParameterRules.NoteLength);
        row.UpdatedAtUtc = clock.GetUtcNow(); row.UpdatedById = actor;
        if (existing is null) db.CatalogPartParameters.Add(row);
        await db.SaveChangesAsync(ct);
        return new(row.Id, row.PartId, row.TemplateId, row);
    }

    private static async Task<IResult> WriteAsync(HttpContext http, MyInvenTreeDbContext db, OpaqueSessionStore sessions,
        PartSettings settings, TimeProvider clock, string resource, long actor, long? id, Dictionary<string, JsonElement> input,
        IResult? inputError, CancellationToken ct)
    {
        var deleting = HttpMethods.IsDelete(http.Request.Method);
        var resourceId = id is long pk ? CategoryAccess.WireId(pk) : "";
        try
        {
            for (var attempt = 0; attempt < 4; attempt++)
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                var recipients = deleting ? await db.AuthPermissionGrants.AsNoTracking()
                    .Where(g => g.Resource == resource && g.ResourceId == resourceId).Select(g => g.AccountId).Distinct().ToArrayAsync(ct) : [];
                var locked = await CatalogWriteLocks.LockAccountsAsync(db, recipients.Append(actor), ct);
                if (!locked.Contains(actor) || await sessions.LockAuthenticatedAsync(AuthTransport.Session(http), actor, ct) is null)
                    return Unauthorized();
                if (!await sessions.ValidateCsrfAsync(AuthTransport.Session(http), AuthTransport.Csrf(http), AuthTransport.Header(http), ct))
                    return AuthTransport.CsrfDenied();
                await CatalogWriteLocks.LockGrantsAsync(db, locked, ct);
                var grants = await CategoryAccess.LoadAsync(db, actor, ct);
                if (!grants.Collection("view", resource) || (id is null && !grants.Collection("add", resource))) return Forbidden();
                await CatalogWriteLocks.LockTreeAsync(db, ct);
                if (deleting && await db.AuthPermissionGrants.AsNoTracking().AnyAsync(g => g.Resource == resource &&
                    g.ResourceId == resourceId && !locked.Contains(g.AccountId), ct))
                {
                    await tx.RollbackAsync(ct); db.ChangeTracker.Clear(); continue;
                }
                var access = await ParameterAccess.LoadAsync(db, grants, ct);
                Record? existing = id.HasValue ? (await VisibleAsync(db, access, resource, id, ct)).SingleOrDefault() : null;
                if (id.HasValue && existing is null) return Missing();
                if (existing is not null)
                {
                    var action = deleting ? "delete" : "change";
                    if (!grants.Object(action, existing.Id, resource) ||
                        (existing.ParentId is long parent && !access.ParentAllows(resource, parent, action))) return Forbidden();
                    if (resource == Value && settings.EnableLocking && access.Parts[existing.ParentId!.Value].Locked)
                        return Error("non_field_errors", "Cannot modify parameters of a locked part");
                }
                if (inputError is not null) return inputError;
                if (deleting)
                {
                    if (input.Count != 0) return Error("non_field_errors", "Unsupported deletion field.");
                    if (resource == Template && await ReferencedAsync(db, existing!.Id, ct))
                        return Error("non_field_errors", "Only unreferenced parameter templates can be deleted.");
                    var exact = await db.AuthPermissionGrants.Where(g => g.Resource == resource && g.ResourceId == resourceId).ToArrayAsync(ct);
                    db.AuthPermissionGrants.RemoveRange(exact);
                    foreach (var grant in exact)
                        db.CatalogAuditEvents.Add(ParameterMutation.Audit(actor, resource, existing!.Id,
                            "revoke_on_delete", new { action = grant.Action }, clock, grant.AccountId));
                    db.CatalogAuditEvents.Add(ParameterMutation.Audit(actor, resource, existing!.Id, "delete", existing.Entity, clock));
                    db.Remove(existing.Entity);
                    await db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    return Results.NoContent();
                }
                var before = existing is null ? (JsonElement?)null : JsonSerializer.SerializeToElement(existing.Entity);
                var full = id is null || HttpMethods.IsPut(http.Request.Method);
                var saved = resource switch
                {
                    Template => await SaveTemplate(db, input, existing, full, ct),
                    Assignment => await SaveAssignment(db, access, input, existing, full, ct),
                    _ => await SaveValue(db, access, input, existing, full, actor, settings, clock, ct)
                };
                if (!CategoryRules.IsValidId(saved.Id)) return Error("pk", "Identifier capacity exceeded.");
                if (existing is null) ParameterMutation.CreatorGrants(db, grants, actor, resource, saved.Id, clock);
                db.CatalogAuditEvents.Add(ParameterMutation.Audit(actor, resource, saved.Id, existing is null ? "create" : "update",
                    new { before, after = saved.Entity }, clock));
                await db.SaveChangesAsync(ct);
                var user = await db.AuthUsers.AsNoTracking().SingleAsync(u => u.Id == actor, ct);
                var snapshot = await ParameterAccess.LoadAsync(db, await CategoryAccess.LoadAsync(db, actor, ct), ct);
                var row = Project(saved, snapshot, user, http.Request);
                await tx.CommitAsync(ct);
                return Results.Json(row, statusCode: existing is null ? 201 : 200);
            }
            return Results.Json(new { detail = "Concurrent authorization change; retry." }, statusCode: 409);
        }
        catch (ParameterValidation error) { return Error(error.Field, error.Message); }
        catch (PartValidation error) { return Error(error.Field, error.Message); }
        catch (DbUpdateException error) when (error.InnerException is PostgresException p &&
            p.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.CheckViolation)
        {
            var constraint = ((PostgresException)error.InnerException!).ConstraintName;
            return constraint switch
            {
                "ux_catalog_parameter_templates_normalized_name" => Error("name", "Parameter template name must be unique"),
                "ux_catalog_category_parameters_pair" or "ux_catalog_part_parameters_pair" =>
                    Error("non_field_errors", "This template is already assigned to the object."),
                _ => Error("non_field_errors", "The parameter change violates a data integrity constraint.")
            };
        }
    }
}
