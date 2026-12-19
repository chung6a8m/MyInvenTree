using System.Data;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MyInvenTree.Api.Security;
using MyInvenTree.Core.Contracts;
using MyInvenTree.Core.Modules.Catalog.Categories;
using MyInvenTree.Core.Modules.Catalog.Parts;
using MyInvenTree.Core.Security;
using MyInvenTree.Infrastructure.Persistence;
using MyInvenTree.Infrastructure.Security;
using Npgsql;

namespace MyInvenTree.Api.Compatibility;

internal static class PartEndpoints
{
    private const string Route = "/api/part/";
    private const string Resource = PartAccess.Resource;
    public static void MapMyInvenTreeParts(this WebApplication app)
    {
        app.MapMethods(Route, ["GET", "HEAD", "OPTIONS"], CollectionAsync).RequireAuthorization();
        app.MapMethods(Route + "{id:long:min(1)}/", ["GET", "HEAD", "OPTIONS"], DetailAsync).RequireAuthorization();
        app.MapPost(Route, CreateAsync).RequireAuthorization();
        app.MapMethods(Route + "{id:long:min(1)}/", ["PATCH", "PUT", "DELETE"], ChangeAsync).RequireAuthorization();
    }

    private static IResult Error(string field, string message) =>
        Results.Json(new Dictionary<string, string[]> { [field] = [message] }, statusCode: 400);
    private static IResult Unauthorized() => Results.Json(new { detail = "Authentication credentials were not provided." }, statusCode: 401);
    private static IResult Forbidden() => Results.Json(new { detail = "You do not have permission to perform this action." }, statusCode: 403);
    private static IResult Missing() => Results.Json(new { detail = "Not found." }, statusCode: 404);
    private static void Headers(HttpContext http)
    {
        AuthTransport.NoStore(http);
        http.Response.Headers.Vary = "Accept, origin, Accept-Language, Cookie";
    }
    private static long? Actor(ICurrentActor actor) => actor.IsAuthenticated &&
        long.TryParse(actor.SubjectId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
    private static bool ValidRoute(HttpContext http, long? id) =>
        http.Request.Path.Value?.EndsWith('/') == true && (!id.HasValue || CategoryRules.IsValidId(id.Value));
    private static bool Truth(string? value) => PartInput.TryBool(value, out var flag) && flag;
    private static IResult Head(HttpContext http)
    {
        http.Response.ContentType = "application/json";
        return Results.Ok();
    }

    private static Task<IResult> CollectionAsync(HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor,
        OpaqueSessionStore sessions, IOptions<PartSettings> settings, CancellationToken ct) =>
        ReadAsync(http, db, actor, sessions, settings.Value, null, ct);
    private static Task<IResult> DetailAsync(long id, HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor,
        OpaqueSessionStore sessions, IOptions<PartSettings> settings, CancellationToken ct) =>
        ReadAsync(http, db, actor, sessions, settings.Value, id, ct);
    private static Task<IResult> CreateAsync(HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor,
        OpaqueSessionStore sessions, IOptions<PartSettings> settings, TimeProvider clock, CancellationToken ct) =>
        WriteAsync(http, db, actor, sessions, settings.Value, clock, null, ct);
    private static Task<IResult> ChangeAsync(long id, HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor,
        OpaqueSessionStore sessions, IOptions<PartSettings> settings, TimeProvider clock, CancellationToken ct) =>
        WriteAsync(http, db, actor, sessions, settings.Value, clock, id, ct);

    private static async Task<IResult?> CheckOptionsBody(HttpRequest request, CancellationToken ct)
    {
        // Preserve the P1 body bounds and content-type contract; body never grants actions.
        if (request.ContentLength is > PartInput.MaxBodyBytes) return Results.StatusCode(413);
        var buffer = new byte[PartInput.MaxBodyBytes + 1];
        var count = 0;
        while (count < buffer.Length)
        {
            var n = await request.Body.ReadAsync(buffer.AsMemory(count), ct);
            if (n == 0) break;
            count += n;
        }
        if (count > PartInput.MaxBodyBytes) return Results.StatusCode(413);
        if (count == 0) return null;
        if (!request.HasJsonContentType()) return Results.Json(new { detail = "Unsupported media type." }, statusCode: 415);
        try
        {
            using var doc = JsonDocument.Parse(buffer.AsMemory(0, count), new JsonDocumentOptions { MaxDepth = 32 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return Results.Json(new { detail = "Expected a JSON object." }, statusCode: 400);
        }
        catch (JsonException) { return Results.Json(new { detail = "Invalid JSON." }, statusCode: 400); }
        return null;
    }
    private static async Task<IResult> ReadAsync(HttpContext http, MyInvenTreeDbContext db, ICurrentActor current,
        OpaqueSessionStore sessions, PartSettings settings, long? id, CancellationToken ct)
    {
        Headers(http);
        if (!ValidRoute(http, id)) return Missing();
        if (Actor(current) is not long actor || !AuthTransport.IsAllowed(http)) return Unauthorized();
        var options = HttpMethods.IsOptions(http.Request.Method);
        var bodyError = options ? await CheckOptionsBody(http.Request, ct) : null;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if ((await sessions.ResolveAsync(AuthTransport.Session(http), ct))?.AccountId != actor) return Unauthorized();
        var access = await CategoryAccess.LoadAsync(db, actor, ct);
        if (!access.Collection("view", Resource)) return Forbidden();
        var categories = await CategorySnapshot.LoadAsync(db, access, ct);
        var visible = PartAccess.Visible(db, access, categories);
        CatalogPart? part = null;
        if (id is long pk)
        {
            part = await visible.SingleOrDefaultAsync(p => p.Id == pk, ct);
            if (part is null) return Missing();
        }
        if (bodyError is not null) return bodyError;
        http.Response.Headers.Allow = id.HasValue ? "GET, PUT, PATCH, DELETE, HEAD, OPTIONS" : "GET, POST, HEAD, OPTIONS";
        IResult result;
        if (options)
        {
            var referenced = part is not null &&
                (await db.CatalogPartParameters.AnyAsync(p => p.PartId == part.Id, ct) ||
                 await db.CatalogManufacturerParts.AnyAsync(p => p.PartId == part.Id, ct) ||
                 await db.CatalogSupplierParts.AnyAsync(p => p.PartId == part.Id, ct));
            result = Metadata(http, access, part, settings, referenced);
        }
        else if (part is not null)
            result = HttpMethods.IsHead(http.Request.Method) ? Head(http) : Results.Json(Row(part, categories,
                Truth(http.Request.Query["category_detail"].LastOrDefault()), Truth(http.Request.Query["path_detail"].LastOrDefault())));
        else
        {
            // Visibility is applied in SQL before loading candidates. No hidden
            // Part or category contributes to search, ordering, counts or pages.
            var rows = await visible.ToArrayAsync(ct);
            result = Query(http, rows, categories, out var valid);
            if (valid && HttpMethods.IsHead(http.Request.Method)) result = Head(http);
        }
        await tx.CommitAsync(ct);
        return result;
    }

    internal static Dictionary<string, object?> Row(CatalogPart p, CategorySnapshot categories, bool detail = false, bool path = false)
    {
        var row = new Dictionary<string, object?>
        {
            ["pk"] = p.Id, ["name"] = p.Name, ["description"] = p.Description, ["IPN"] = p.InternalPartNumber,
            ["revision"] = p.Revision, ["units"] = p.Units, ["keywords"] = p.Keywords, ["link"] = p.Link,
            ["active"] = p.Active, ["assembly"] = p.Assembly, ["component"] = p.Component,
            ["purchaseable"] = p.Purchaseable, ["salable"] = p.Salable, ["testable"] = p.Testable,
            ["trackable"] = p.Trackable, ["virtual"] = p.Virtual, ["consumable"] = p.Consumable,
            ["is_template"] = p.IsTemplate, ["locked"] = p.Locked, ["default_expiry"] = p.DefaultExpiry,
            ["minimum_stock"] = p.MinimumStock, ["maximum_stock"] = p.MaximumStock, ["creation_date"] = p.CreationDate,
            ["full_name"] = string.Join(" | ", new[] { p.InternalPartNumber, p.Name, p.Revision }.Where(v => !string.IsNullOrEmpty(v))),
            ["category"] = p.CategoryId, ["category_name"] = p.CategoryId is long cid ? categories.Nodes.Single(n => n.Id == cid).Name : null,
            ["default_location"] = null, ["responsible"] = null, ["revision_of"] = null, ["variant_of"] = null
        };
        if (detail) row["category_detail"] = p.CategoryId is long category ? categories.Row(categories.Nodes.Single(n => n.Id == category)) : null;
        if (path) row["category_path"] = p.CategoryId is long parent ?
            categories.Graph.Path(parent).Select(n => new { pk = n.Id, name = n.Name }).ToArray() : null;
        // No fabricated stock, order, pricing, image, tag or parameter state.
        return row;
    }

    private static readonly Dictionary<string, Func<CatalogPart, bool>> Flags = new(StringComparer.Ordinal)
    {
        ["active"] = p => p.Active, ["assembly"] = p => p.Assembly, ["component"] = p => p.Component,
        ["purchaseable"] = p => p.Purchaseable, ["salable"] = p => p.Salable, ["testable"] = p => p.Testable,
        ["trackable"] = p => p.Trackable, ["virtual"] = p => p.Virtual, ["consumable"] = p => p.Consumable,
        ["is_template"] = p => p.IsTemplate, ["locked"] = p => p.Locked,
        ["has_ipn"] = p => !string.IsNullOrEmpty(p.InternalPartNumber), ["has_units"] = p => !string.IsNullOrEmpty(p.Units)
    };
    private static IResult Query(HttpContext http, IEnumerable<CatalogPart> rows, CategorySnapshot categories, out bool valid)
    {
        valid = false;
        var q = http.Request.Query;
        string? Value(string key) => q[key].LastOrDefault();
        var supported = new HashSet<string>(["search", "ordering", "limit", "offset", "category", "cascade",
            "category_detail", "path_detail", "IPN", "exclude_id", "context"], StringComparer.Ordinal);
        supported.UnionWith(Flags.Keys);
        // Explicit false output options do not request a deferred capability.
        foreach (var key in q.Keys.Where(k => !supported.Contains(k)))
        {
            if (key is "pricing" or "parameters" or "tags" or "location_detail" or "price_breaks" &&
                PartInput.TryBool(Value(key), out var requested) && !requested) continue;
            return Error(key, "This query option is not supported in Task 12.");
        }
        var cascade = true;
        if (Value("cascade") is { Length: > 0 } cascadeText && !PartInput.TryBool(cascadeText, out cascade))
            return Error("cascade", "Must be a valid boolean.");
        if (Value("category") is { Length: > 0 } categoryText)
        {
            if (categoryText == "null")
            {
                if (!cascade) rows = rows.Where(p => p.CategoryId is null);
            }
            else
            {
                if (!PartInput.TryId(categoryText, out var category) || !categories.Graph.Contains(category))
                    return Error("category", "Invalid choice");
                rows = rows.Where(p => p.CategoryId is long cid &&
                    (cid == category || (cascade && categories.Graph.IsDescendant(cid, category))));
            }
        }
        foreach (var (key, get) in Flags)
            if (Value(key) is { Length: > 0 } value)
            {
                if (!PartInput.TryBool(value, out var flag)) return Error(key, "Must be a valid boolean.");
                rows = rows.Where(p => get(p) == flag);
            }
        if (Value("IPN") is { Length: > 0 } ipn)
            rows = rows.Where(p => string.Equals(p.InternalPartNumber, ipn, StringComparison.OrdinalIgnoreCase));
        if (Value("exclude_id") is { Length: > 0 } excluded)
        {
            var ids = new HashSet<long>();
            foreach (var item in excluded.Split(','))
            {
                if (!PartInput.TryId(item, out var id)) return Error("exclude_id", "Invalid choice");
                ids.Add(id);
            }
            rows = rows.Where(p => !ids.Contains(p.Id));
        }
        if (Value("search") is { Length: > 0 } search)
        {
            if (search.Length > 512) return Error("search", "Search is too long.");
            var terms = search.Split([' ', ',', '\t'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            rows = rows.Where(p => terms.All(term => new[] { p.Name, p.Description, p.InternalPartNumber, p.Revision,
                p.Keywords, p.CategoryId is long cid ? categories.Nodes.Single(n => n.Id == cid).Name : null }
                .Any(s => s?.Contains(term, StringComparison.OrdinalIgnoreCase) == true)));
        }
        Func<CatalogPart, IComparable?>? Key(string field) => field switch
        {
            "name" => p => p.Name, "id" or "pk" => p => p.Id, "IPN" => p => p.InternalPartNumber,
            "revision" => p => p.Revision, "units" => p => p.Units, "category" => p => p.CategoryId,
            "creation_date" => p => p.CreationDate, _ => null
        };
        var ordering = (Value("ordering") ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(o => Key(o.TrimStart('-')) is not null).ToArray();
        if (ordering.Length == 0) ordering = ["name"];
        var comparer = Comparer<IComparable?>.Create((a, b) => a is null ? b is null ? 0 : 1 :
            b is null ? -1 : a is string x && b is string y ? StringComparer.Ordinal.Compare(x, y) : a.CompareTo(b));
        IOrderedEnumerable<CatalogPart>? sorted = null;
        foreach (var order in ordering)
        {
            var key = Key(order.TrimStart('-'))!;
            var desc = order.StartsWith('-');
            sorted = sorted is null ? (desc ? rows.OrderByDescending(key, comparer) : rows.OrderBy(key, comparer)) :
                (desc ? sorted.ThenByDescending(key, comparer) : sorted.ThenBy(key, comparer));
        }
        var all = (ordering[^1].StartsWith('-') ? sorted!.ThenByDescending(p => p.Id) : sorted!.ThenBy(p => p.Id)).ToArray();
        object Project(CatalogPart p) => Row(p, categories, Truth(Value("category_detail")), Truth(Value("path_detail")));
        if (string.IsNullOrEmpty(Value("limit")))
        {
            valid = true;
            return Results.Json(all.Select(Project).ToArray());
        }
        if (!int.TryParse(Value("limit"), NumberStyles.None, CultureInfo.InvariantCulture, out var limit) || limit is < 1 or > 500)
            return Error("limit", "Page size must be between 1 and 500.");
        var offset = 0;
        if (!string.IsNullOrEmpty(Value("offset")) && (!int.TryParse(Value("offset"), NumberStyles.None,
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
            previous = offset > 0 ? Link(Math.Max(0, offset - limit)) : null,
            results = all.Skip(offset).Take(limit).Select(Project).ToArray() });
    }

    private static IResult Metadata(HttpContext http, CategoryAccess access, CatalogPart? part, PartSettings settings, bool referenced)
    {
        JsonObject Fields(OptionsAction action)
        {
            var fields = PartCollectionMetadataProvider.BuildFields(part is not null, part?.Id, action);
            var keys = PartInput.EditableFields.Concat(["pk", "creation_date", "full_name", "category_name", "category_path", "category_detail"]);
            foreach (var key in fields.Select(kv => kv.Key).Except(keys).ToArray()) fields.Remove(key);
            if (action == OptionsAction.Get)
                foreach (var key in fields.Select(kv => kv.Key).ToArray()) fields[key]!["read_only"] = true;
            if (action != OptionsAction.Get)
            {
                if (!access.Collection("view") || (part?.CategoryId is long category && !access.Object("change", category)))
                    fields["category"]!["read_only"] = true;
                if (!settings.AllowEditIpn && part is not null) fields["IPN"]!["read_only"] = true;
                if (!settings.EnableRevision) fields["revision"]!["read_only"] = true;
                if (!settings.EnableLocking) fields["locked"]!["read_only"] = true;
            }
            fields["default_expiry"]!["max_value"] = CategoryRules.MaxId;
            if (action == OptionsAction.Post)
            {
                var canCopy = ParameterMutation.CanCopy(access) && access.Collection("change", Resource);
                fields["copy_category_parameters"] = new JsonObject { ["type"] = "boolean", ["label"] = "Copy Category Parameters",
                    ["required"] = false, ["allow_null"] = false, ["read_only"] = !canCopy, ["default"] = canCopy };
            }
            // Strip nested fields belonging to deferred modules from category metadata.
            if (fields["category_detail"]?["children"] is JsonObject children)
                foreach (var name in new[] { "default_location", "parent_default_location", "parameters", "starred" }) children.Remove(name);
            return fields;
        }
        var actions = new JsonObject { ["GET"] = Fields(OptionsAction.Get) };
        if (part is null && access.Collection("add", Resource)) actions["POST"] = Fields(OptionsAction.Post);
        if (part is not null && access.Object("change", part.Id, Resource)) actions["PUT"] = Fields(OptionsAction.Put);
        if (part is not null && !referenced && access.Object("delete", part.Id, Resource) && PartRules.MayDelete(part.Active, part.Locked, settings.EnableLocking))
            actions["DELETE"] = new JsonObject();
        var result = new JsonObject
        {
            ["name"] = part is null ? "Part List" : "Part Detail",
            ["description"] = part is null ? "API endpoint for accessing a list of Part objects, or creating a new Part instance." :
                "API endpoint for detail view of a single Part object.",
            ["model"] = Resource, ["renders"] = new JsonArray("application/json"), ["parses"] = new JsonArray("application/json"),
            ["actions"] = actions
        };
        if (OptionsEndpoints.IncludesContext(http.Request)) result["context"] = new JsonObject();
        return Results.Json(result);
    }

    private static async Task<IResult> WriteAsync(HttpContext http, MyInvenTreeDbContext db, ICurrentActor current,
        OpaqueSessionStore sessions, PartSettings settings, TimeProvider clock, long? id, CancellationToken ct)
    {
        Headers(http);
        if (!ValidRoute(http, id)) return Missing();
        if (Actor(current) is not long actor || !AuthTransport.IsAllowed(http)) return Unauthorized();
        var deleting = HttpMethods.IsDelete(http.Request.Method);
        var resourceId = id.HasValue ? CategoryAccess.WireId(id.Value) : "";
        try
        {
            Dictionary<string, JsonElement>? input = null;
            IResult? inputError = null;
            // No client-body I/O while holding account or domain locks.
            try { input = await PartInput.Read(http.Request, ct); }
            catch (PartValidation error) { inputError = Error(error.Field, error.Message); }
            catch (JsonException) { inputError = Error("non_field_errors", "Invalid JSON."); }
            for (var attempt = 0; attempt < 4; attempt++)
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                var recipients = deleting ? await db.AuthPermissionGrants.AsNoTracking()
                    .Where(g => g.Resource == Resource && g.ResourceId == resourceId)
                    .Select(g => g.AccountId).Distinct().ToArrayAsync(ct) : [];
                var locked = await CatalogWriteLocks.LockAccountsAsync(db, recipients.Append(actor), ct);
                if (!locked.Contains(actor) || await sessions.LockAuthenticatedAsync(AuthTransport.Session(http), actor, ct) is null)
                    return Unauthorized();
                if (!await sessions.ValidateCsrfAsync(AuthTransport.Session(http), AuthTransport.Csrf(http), AuthTransport.Header(http), ct))
                    return AuthTransport.CsrfDenied();
                await CatalogWriteLocks.LockGrantsAsync(db, locked, ct);
                var access = await CategoryAccess.LoadAsync(db, actor, ct);
                if (!access.Collection("view", Resource) || (id is null && !access.Collection("add", Resource))) return Forbidden();
                await CatalogWriteLocks.LockTreeAsync(db, ct);
                // Part rows are locked after categories. The shared tree lock also
                // serializes category eligibility and setting-based IPN checks.
                if (id is long rowId)
                    _ = await db.Database.SqlQuery<long>($"SELECT id AS \"Value\" FROM catalog_parts WHERE id = {rowId} FOR UPDATE").ToListAsync(ct);
                if (deleting && await db.AuthPermissionGrants.AsNoTracking().AnyAsync(g => g.Resource == Resource &&
                    g.ResourceId == resourceId && !locked.Contains(g.AccountId), ct))
                {
                    await tx.RollbackAsync(ct);
                    db.ChangeTracker.Clear();
                    continue;
                }
                var categories = await CategorySnapshot.LoadAsync(db, access, ct);
                CatalogPart? part = null;
                if (id is long pk)
                {
                    if (!access.Object("view", pk, Resource)) return Missing();
                    part = await db.CatalogParts.SingleOrDefaultAsync(p => p.Id == pk, ct);
                    if (part is null || !PartAccess.LinkedCategoryVisible(part, access, categories)) return Missing();
                    if (!access.Object(deleting ? "delete" : "change", pk, Resource)) return Forbidden();
                }
                if (inputError is not null) return inputError;
                var values = input!;
                if (deleting)
                {
                    if (values.Count != 0) return Error("non_field_errors", "Unsupported deletion field.");
                    if (!PartRules.MayDelete(part!.Active, part.Locked, settings.EnableLocking))
                        return Error("non_field_errors", part.Locked && settings.EnableLocking ?
                            "Cannot delete this part as it is locked" : "Cannot delete this part as it is still active");
                    if (await db.CatalogPartParameters.AnyAsync(p => p.PartId == id, ct) ||
                        await db.CatalogManufacturerParts.AnyAsync(p => p.PartId == id, ct) ||
                        await db.CatalogSupplierParts.AnyAsync(p => p.PartId == id, ct))
                        return Error("non_field_errors", "Only unreferenced Parts can be deleted.");
                    // Never cascade to related catalog or future domain rows.
                    var grants = await db.AuthPermissionGrants.Where(g => g.Resource == Resource && g.ResourceId == resourceId).ToArrayAsync(ct);
                    db.AuthPermissionGrants.RemoveRange(grants);
                    foreach (var grant in grants) db.CatalogAuditEvents.Add(Audit(actor, resourceId, "revoke_on_delete",
                        new { action = grant.Action }, clock, grant.AccountId));
                    db.CatalogAuditEvents.Add(Audit(actor, resourceId, "delete", part, clock));
                    db.CatalogParts.Remove(part);
                    await db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    return Results.NoContent();
                }
                var creating = part is null;
                JsonElement? old = part is null ? null : JsonSerializer.SerializeToElement(part);
                var oldCategory = part?.CategoryId;
                part ??= new CatalogPart { Name = "", InternalPartNumber = "", Revision = "",
                    CreationDate = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) };
                // Upstream full PUT requires name; PATCH alone allows omission.
                if (HttpMethods.IsPut(http.Request.Method) && !values.ContainsKey("name"))
                    return Error("name", "This field is required.");
                PartInput.Apply(part, values, creating, settings);
                // Sourcing may only point to purchaseable Parts. The shared category
                // write lock also serializes this policy with Task 15 creates/edits.
                if (!creating && !part.Purchaseable &&
                    (await db.CatalogManufacturerParts.AnyAsync(x => x.PartId == part.Id, ct) ||
                     await db.CatalogSupplierParts.AnyAsync(x => x.PartId == part.Id, ct)))
                    return Error("purchaseable", "Cannot disable purchasing while sourcing links reference this Part.");
                if (part.CategoryId is long category)
                {
                    if (!access.Collection("view") || !categories.Graph.Contains(category)) return Error("category", "Invalid choice");
                    if (categories.Nodes.Single(n => n.Id == category).Structural)
                        return Error("category", "Parts cannot be assigned to structural part categories!");
                }
                if (creating || oldCategory != part.CategoryId)
                {
                    if (oldCategory is long previous && !access.Object("change", previous)) return Forbidden();
                    if (part.CategoryId is long proposed && !access.Object("change", proposed)) return Forbidden();
                }
                // Constraint checks deliberately include all Parts, not just the actor's
                // visible set, without returning IDs, names or other hidden fields.
                if (!settings.AllowDuplicateIpn && !string.IsNullOrEmpty(part.InternalPartNumber))
                {
                    var ipn = part.InternalPartNumber;
                    var existingIpns = await db.CatalogParts.AsNoTracking()
                        .Where(p => p.Id != part.Id && p.InternalPartNumber != null)
                        .Select(p => p.InternalPartNumber!).ToArrayAsync(ct);
                    if (existingIpns.Any(value => string.Equals(value, ipn, StringComparison.OrdinalIgnoreCase)))
                        return Error("IPN", "Duplicate IPN not allowed in part settings");
                }
                if (creating) db.CatalogParts.Add(part);
                await db.SaveChangesAsync(ct);
                if (!CategoryRules.IsValidId(part.Id)) return Error("pk", "Identifier capacity exceeded.");
                var savedId = CategoryAccess.WireId(part.Id);
                if (creating)
                    foreach (var action in access.Collection("change", Resource) ? new[] { "view", "change" } : new[] { "view" })
                    {
                        db.AuthPermissionGrants.Add(new AuthPermissionGrant { AccountId = actor, Resource = Resource, ResourceId = savedId, Action = action });
                        db.CatalogAuditEvents.Add(Audit(actor, savedId, "creator_grant", new { action }, clock, actor));
                    }
                db.CatalogAuditEvents.Add(Audit(actor, savedId, creating ? "create" : "update", new { before = old, after = part }, clock));
                if (creating && (!values.TryGetValue("copy_category_parameters", out var copy) || PartInput.Bool(copy, "copy_category_parameters")))
                    await ParameterMutation.CopyDefaultsAsync(db, access, categories, part, actor, clock, ct);
                await db.SaveChangesAsync(ct);
                var snapshot = await CategorySnapshot.LoadAsync(db, await CategoryAccess.LoadAsync(db, actor, ct), ct);
                var row = Row(part, snapshot, true, true);
                await tx.CommitAsync(ct);
                return Results.Json(row, statusCode: creating ? 201 : 200);
            }
            return Results.Json(new { detail = "Concurrent authorization change; retry." }, statusCode: 409);
        }
        catch (PartValidation error) { return Error(error.Field, error.Message); }
        catch (JsonException) { return Error("non_field_errors", "Invalid JSON."); }
        catch (DbUpdateException error) when (error.InnerException is PostgresException p &&
            p.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.CheckViolation)
        {
            if (error.InnerException is PostgresException { ConstraintName: "ux_catalog_parts_name_ipn_revision" })
                return Error("non_field_errors", "Part with this Name, IPN and Revision already exists.");
            return Error("non_field_errors", "The Part change violates a data integrity constraint.");
        }
    }
    private static CatalogAuditEvent Audit(long actor, string id, string operation, object detail, TimeProvider clock, long? recipient = null) =>
        new() { ActorId = actor, Resource = Resource, ResourceId = id, Operation = operation,
            RecipientId = recipient, Detail = JsonSerializer.Serialize(detail), CreatedAtUtc = clock.GetUtcNow() };
}
