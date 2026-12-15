using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Api.Security;
using MyInvenTree.Core.Modules.Catalog.Categories;
using MyInvenTree.Core.Security;
using MyInvenTree.Infrastructure.Persistence;
using MyInvenTree.Infrastructure.Security;
using Npgsql;

namespace MyInvenTree.Api.Compatibility;

internal static class CategoryEndpoints
{
    private const string Route = "/api/part/category/";
    private const int MaxBodyBytes = 16384;
    private const int MaxPageSize = 500;

    public static void MapMyInvenTreeCategories(this WebApplication app)
    {
        app.MapMethods(Route, ["GET", "HEAD", "OPTIONS"], CollectionAsync).RequireAuthorization();
        app.MapMethods(Route + "tree/", ["GET", "HEAD", "OPTIONS"], TreeAsync).RequireAuthorization();
        app.MapMethods(Route + "{id:long:min(1)}/", ["GET", "HEAD", "OPTIONS"], DetailAsync).RequireAuthorization();
        app.MapPost(Route, CreateAsync).RequireAuthorization();
        app.MapMethods(Route + "{id:long:min(1)}/", ["PUT", "PATCH", "DELETE"], ChangeAsync).RequireAuthorization();
    }

    private static IResult Error(string field, string message) =>
        Results.Json(new Dictionary<string, string[]> { [field] = [message] }, statusCode: 400);
    private static IResult Unauthorized() => Results.Json(new { detail = "Authentication credentials were not provided." }, statusCode: 401);
    private static IResult Forbidden() => Results.Json(new { detail = "You do not have permission to perform this action." }, statusCode: 403);
    private static IResult Missing() => Results.Json(new { detail = "Not found." }, statusCode: 404);
    private static long? Actor(ICurrentActor actor) =>
        actor.IsAuthenticated && long.TryParse(actor.SubjectId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
    private static void Headers(HttpContext http)
    {
        AuthTransport.NoStore(http);
        http.Response.Headers.Vary = "Accept, origin, Accept-Language, Cookie";
    }
    private static bool HasSlash(HttpContext http) => http.Request.Path.Value?.EndsWith('/') == true;

    private static Task<IResult> CollectionAsync(HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor,
        OpaqueSessionStore sessions, CancellationToken ct) => ReadAsync(http, db, actor, sessions, null, false, ct);
    private static Task<IResult> TreeAsync(HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor,
        OpaqueSessionStore sessions, CancellationToken ct) => ReadAsync(http, db, actor, sessions, null, true, ct);
    private static Task<IResult> DetailAsync(long id, HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor,
        OpaqueSessionStore sessions, CancellationToken ct) => ReadAsync(http, db, actor, sessions, id, false, ct);

    private static async Task<IResult> ReadAsync(HttpContext http, MyInvenTreeDbContext db, ICurrentActor current,
        OpaqueSessionStore sessions, long? id, bool tree, CancellationToken ct)
    {
        Headers(http);
        if (!HasSlash(http) || (id.HasValue && !CategoryRules.IsValidId(id.Value))) return Missing();
        if (Actor(current) is not long actor || !AuthTransport.IsAllowed(http)) return Unauthorized();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if ((await sessions.ResolveAsync(AuthTransport.Session(http), ct))?.AccountId != actor) return Unauthorized();
        var access = await CategoryAccess.LoadAsync(db, actor, ct);
        if (!access.Collection("view")) return Forbidden();
        var snap = await CategorySnapshot.LoadAsync(db, access, ct);
        if (id is long pk && !snap.Graph.Contains(pk)) return Missing();
        http.Response.Headers.Allow = tree ? "GET, HEAD, OPTIONS" :
            id.HasValue ? "GET, PUT, PATCH, DELETE, HEAD, OPTIONS" : "GET, POST, HEAD, OPTIONS";
        IResult result;
        if (HttpMethods.IsOptions(http.Request.Method))
        {
            // Eligibility must consider all dependencies, not just visible counts.
            var referenced = id.HasValue &&
                (await db.CatalogCategories.AnyAsync(c => c.ParentId == id, ct) ||
                 await db.CatalogParts.AnyAsync(p => p.CategoryId == id, ct) ||
                 await db.CatalogCategoryParameterTemplates.AnyAsync(a => a.CategoryId == id, ct));
            result = Metadata(http, snap, access, id, tree, referenced);
        }
        else if (id is long detail)
            result = HttpMethods.IsHead(http.Request.Method) ? Head(http) :
                Results.Json(snap.Row(snap.Nodes.Single(n => n.Id == detail), path: Truth(http.Request.Query["path_detail"].LastOrDefault())));
        else
        {
            result = Query(http, snap, tree, out var valid);
            if (valid && HttpMethods.IsHead(http.Request.Method)) result = Head(http);
        }
        await tx.CommitAsync(ct);
        return result;
    }

    private static IResult Head(HttpContext http)
    {
        http.Response.ContentType = "application/json";
        return Results.Ok();
    }

    private static bool Truth(string? value) => value?.ToLowerInvariant() is "true" or "1" or "yes" or "y" or "on" or "t" or "ok";
    private static bool TryBool(string? value, out bool flag)
    {
        flag = Truth(value);
        return flag || value?.ToLowerInvariant() is "false" or "0" or "no" or "n" or "off" or "f";
    }
    private static bool TryId(string? value, out long id) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id) && CategoryRules.IsValidId(id);

    private static IResult Query(HttpContext http, CategorySnapshot snap, bool tree, out bool valid)
    {
        valid = false;
        var q = http.Request.Query;
        string? Value(string name) => q[name].LastOrDefault();
        var graph = snap.Graph;
        // The subscription capability is intentionally out of scope. Do not
        // silently turn an unsupported filter into an unfiltered result.
        if (q.ContainsKey("starred")) return Error("starred", "This filter is not supported in Task 11.");
        IEnumerable<CategoryNode> rows = snap.Nodes;
        var parentValue = Value("parent");
        long? parent = null;
        if (!string.IsNullOrEmpty(parentValue))
        {
            if (!TryId(parentValue, out var p) || !graph.Contains(p)) return Error("parent", "Select a valid choice. That choice is not one of the available choices.");
            parent = p;
        }
        int? depth = null;
        var depthField = tree ? "max_level" : "depth";
        if (!string.IsNullOrEmpty(Value(depthField)))
        {
            if (!int.TryParse(Value(depthField), NumberStyles.None, CultureInfo.InvariantCulture, out var d) || d < 0)
                return Error(depthField, "A non-negative integer is required.");
            depth = d;
        }
        long? exclude = null;
        if (!string.IsNullOrEmpty(Value("exclude_tree")))
        {
            if (!TryId(Value("exclude_tree"), out var ex) || !graph.Contains(ex))
                return Error("exclude_tree", "Select a valid choice. That choice is not one of the available choices.");
            exclude = ex;
        }
        if (tree)
        {
            if (parent is long p) rows = rows.Where(n => n.ParentId == p);
            if (depth is int d) rows = rows.Where(n => graph.Level(n.Id) <= d);
            if (!string.IsNullOrEmpty(Value("level")))
            {
                if (!int.TryParse(Value("level"), NumberStyles.None, CultureInfo.InvariantCulture, out var level))
                    return Error("level", "A non-negative integer is required.");
                rows = rows.Where(n => graph.Level(n.Id) == level);
            }
            if (!string.IsNullOrEmpty(Value("tree_id")))
            {
                if (!TryId(Value("tree_id"), out var treeId)) return Error("tree_id", "Invalid choice");
                rows = rows.Where(n => snap.TreeIds[n.Id] == treeId);
            }
        }
        else
        {
            var cascade = Truth(Value("cascade"));
            var topLevel = Truth(Value("top_level"));
            if (parent is long p)
            {
                rows = rows.Where(n => cascade ? graph.IsDescendant(n.Id, p) : n.ParentId == p);
                if (depth is int d) rows = rows.Where(n => graph.Level(n.Id) - graph.Level(p) <= d);
            }
            else
            {
                if (!cascade && (topLevel || Value("cascade") is not null)) rows = rows.Where(n => n.ParentId is null);
                if (depth is int d) rows = rows.Where(n => graph.Level(n.Id) <= d);
            }
            // Upstream applies top_level and parent as intersecting filters.
            if (!cascade && topLevel) rows = rows.Where(n => n.ParentId is null);
            if (Value("name") is { Length: > 0 } name) rows = rows.Where(n => n.Name == name);
            if (Value("structural") is { Length: > 0 } structural)
            {
                if (!TryBool(structural, out var flag)) return Error("structural", "Must be a valid boolean.");
                rows = rows.Where(n => n.Structural == flag);
            }
        }
        var search = Value("search");
        if (!string.IsNullOrWhiteSpace(search))
        {
            var terms = search.Split([' ', ',', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            rows = rows.Where(n => terms.All(term => n.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                n.Description.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (!tree && graph.PathString(n.Id).Contains(term, StringComparison.OrdinalIgnoreCase))));
            if (tree)
            {
                var selected = rows.SelectMany(n => graph.Path(n.Id)).Select(n => n.Id).ToHashSet();
                rows = snap.Nodes.Where(n => selected.Contains(n.Id));
            }
        }
        if (tree && TryId(Value("expand_to"), out var target) && graph.Contains(target))
        {
            var node = snap.Nodes.Single(n => n.Id == target);
            var expanded = graph.Path(target).Select(n => n.Id).ToHashSet();
            rows = rows.Concat(snap.Nodes.Where(n => expanded.Contains(n.Id) || n.ParentId == node.ParentId));
        }
        if (exclude is long omitted) rows = rows.Where(n => n.Id != omitted && !graph.IsDescendant(n.Id, omitted));
        rows = rows.DistinctBy(n => n.Id);
        var ordering = (Value("ordering") ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var allowed = tree ? new[] { "level", "name", "subcategories" } :
            new[] { "name", "pathstring", "level", "tree_id", "lft", "part_count" };
        ordering = ordering.Where(o => allowed.Contains(o.TrimStart('-'))).ToArray();
        if (ordering.Length == 0) ordering = tree ? ["level"] : ["tree_id", "lft", "name"];
        // Pinned TreeMixin aliases level -> level,name and name -> name,level.
        // Preserve the requested direction on every expanded field.
        if (tree)
            ordering = ordering.SelectMany(order =>
            {
                var prefix = order.StartsWith('-') ? "-" : "";
                return order.TrimStart('-') switch
                {
                    "level" => new[] { prefix + "level", prefix + "name" },
                    "name" => new[] { prefix + "name", prefix + "level" },
                    _ => new[] { order }
                };
            }).ToArray();
        Func<CategoryNode, IComparable> Key(string field) => field switch
        {
            "name" => n => n.Name, "pathstring" => n => graph.PathString(n.Id), "level" => n => graph.Level(n.Id),
            "tree_id" => n => snap.TreeIds[n.Id], "lft" => n => snap.TreeOrder[n.Id],
            "part_count" => n => snap.PartCounts[n.Id], _ => n => snap.Subcategories[n.Id]
        };
        var comparer = Comparer<IComparable>.Create((a, b) => a is string x && b is string y
            ? StringComparer.Ordinal.Compare(x, y) : a.CompareTo(b));
        IOrderedEnumerable<CategoryNode>? sorted = null;
        foreach (var order in ordering)
        {
            var descending = order.StartsWith('-');
            var key = Key(order.TrimStart('-'));
            sorted = sorted is null
                ? descending ? rows.OrderByDescending(key, comparer) : rows.OrderBy(key, comparer)
                : descending ? sorted.ThenByDescending(key, comparer) : sorted.ThenBy(key, comparer);
        }
        // Pinned InvenTreeOrderingFilter appends pk in the last requested
        // direction to make ties deterministic across page boundaries.
        var ordered = sorted ?? rows.OrderBy(n => snap.TreeOrder[n.Id]);
        var all = (ordering[^1].StartsWith('-') ? ordered.ThenByDescending(n => n.Id) : ordered.ThenBy(n => n.Id)).ToArray();
        var pathDetail = Truth(Value("path_detail"));
        valid = true;
        if (string.IsNullOrEmpty(Value("limit")))
            return Results.Json(all.Select(n => snap.Row(n, tree, pathDetail)).ToArray());
        if (!int.TryParse(Value("limit"), NumberStyles.None, CultureInfo.InvariantCulture, out var limit) || limit < 1 || limit > MaxPageSize)
        {
            valid = false; return Error("limit", "Page size must be between 1 and 500.");
        }
        var offset = 0;
        if (!string.IsNullOrEmpty(Value("offset")) &&
            (!int.TryParse(Value("offset"), NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset < 0))
        {
            valid = false; return Error("offset", "A non-negative integer is required.");
        }
        string Link(int next)
        {
            var pairs = q.Where(x => x.Key != "offset" && x.Key != "limit")
                .ToDictionary(x => x.Key, x => x.Value.LastOrDefault());
            pairs["limit"] = limit.ToString(CultureInfo.InvariantCulture);
            if (next > 0) pairs["offset"] = next.ToString(CultureInfo.InvariantCulture);
            return QueryHelpers.AddQueryString(http.Request.Scheme + "://" + http.Request.Host + http.Request.Path, pairs);
        }
        return Results.Json(new { count = all.Length,
            next = (long)offset + limit < all.Length ? Link(offset + limit) : null,
            previous = offset > 0 ? Link(Math.Max(0, offset - limit)) : null,
            results = all.Skip(offset).Take(limit).Select(n => snap.Row(n, tree, pathDetail)).ToArray() });
    }

    private static Dictionary<string, object?> Field(string type, string label, bool required = false,
        bool readOnly = false, bool allowNull = false) => new()
    { ["type"] = type, ["label"] = label, ["required"] = required, ["read_only"] = readOnly, ["allow_null"] = allowNull };
    private static Dictionary<string, object?> Text(string label, int max, bool required = false, bool nullable = false,
        bool readOnly = false)
    {
        var field = Field("string", label, required, readOnly, nullable);
        field["allow_blank"] = !required;
        field["max_length"] = max;
        return field;
    }
    private static Dictionary<string, object?> Fields(long? id, bool tree, bool allowMove)
    {
        var fields = new Dictionary<string, object?>
        {
            ["pk"] = Field("integer", "ID", readOnly: true),
            ["name"] = Text("Name", 100, true),
            ["description"] = Text("Description", 250),
            ["level"] = Field("integer", "Level", readOnly: true),
            ["pathstring"] = Text("Path", 250, readOnly: true),
            ["subcategories"] = Field("integer", "Subcategories", readOnly: true),
            ["icon"] = Text("Icon", 100, nullable: true),
            ["structural"] = new Dictionary<string, object?>(Field("boolean", "Structural")) { ["default"] = false },
        };
        var parent = Field("related field", "Parent Category", readOnly: !allowMove, allowNull: true);
        parent["model"] = "partcategory"; parent["pk_field"] = "pk"; parent["api_url"] = Route;
        parent["filters"] = new { };
        if (id.HasValue) parent["instance_filters"] = new { exclude_tree = id.Value };
        fields["parent"] = parent;
        if (tree) fields["tree_id"] = Field("integer", "Tree ID", readOnly: true);
        else
        {
            fields["default_keywords"] = Text("Default keywords", 250, nullable: true);
            fields["part_count"] = Field("integer", "Parts", readOnly: true);
        }
        return fields;
    }
    private static IResult Metadata(HttpContext http, CategorySnapshot snap, CategoryAccess access, long? id, bool tree, bool referenced)
    {
        var actions = new Dictionary<string, object?> { ["GET"] = Fields(id, tree, false) };
        if (!tree && id is null && access.Collection("add")) actions["POST"] = Fields(null, false, true);
        if (id is long pk)
        {
            var node = snap.Nodes.Single(n => n.Id == pk);
            if (access.Object("change", pk))
                actions["PUT"] = Fields(pk, false, node.ParentId is null || access.Object("change", node.ParentId.Value));
            if (!referenced && access.Object("delete", pk))
                actions["DELETE"] = new Dictionary<string, object?>
                {
                    ["delete_child_categories"] = new Dictionary<string, object?>(Field("boolean", "Delete Subcategories", true)) { ["default"] = false },
                    ["delete_parts"] = new Dictionary<string, object?>(Field("boolean", "Delete Parts", true)) { ["default"] = false }
                };
        }
        var result = new Dictionary<string, object?>
        {
            ["name"] = tree ? "Category Tree" : id.HasValue ? "Category Detail" : "Category List",
            ["description"] = tree ? "API endpoint for accessing a list of PartCategory objects ready for rendering a tree." :
                id.HasValue ? "API endpoint for detail view of a single PartCategory object." :
                "API endpoint for accessing a list of PartCategory objects.",
            ["model"] = "partcategory", ["renders"] = new[] { "application/json" }, ["parses"] = new[] { "application/json" },
            ["actions"] = actions
        };
        if (OptionsEndpoints.IncludesContext(http.Request)) result["context"] = new { };
        return Results.Json(result);
    }

    private static Task<IResult> CreateAsync(HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor,
        OpaqueSessionStore sessions, IHostEnvironment env, TimeProvider clock, CancellationToken ct) =>
        WriteAsync(http, db, actor, sessions, env, clock, null, ct);
    private static Task<IResult> ChangeAsync(long id, HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor,
        OpaqueSessionStore sessions, IHostEnvironment env, TimeProvider clock, CancellationToken ct) =>
        WriteAsync(http, db, actor, sessions, env, clock, id, ct);

    private sealed class Validation(string field, string message) : Exception(message)
    {
        public string Field { get; } = field;
    }
    private static void Invalid(string field, string message) => throw new Validation(field, message);

    private static async Task<Dictionary<string, JsonElement>> Input(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength is > MaxBodyBytes) Invalid("non_field_errors", "Request body is too large.");
        var buffer = new byte[MaxBodyBytes + 1];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await request.Body.ReadAsync(buffer.AsMemory(length), ct);
            if (read == 0) break;
            length += read;
        }
        if (length > MaxBodyBytes) Invalid("non_field_errors", "Request body is too large.");
        if (length == 0) return new(StringComparer.Ordinal);
        if (!request.HasJsonContentType()) Invalid("non_field_errors", "Expected JSON.");
        using var doc = JsonDocument.Parse(buffer.AsMemory(0, length), new JsonDocumentOptions { MaxDepth = 16 });
        if (doc.RootElement.ValueKind != JsonValueKind.Object) Invalid("non_field_errors", "Expected a JSON object.");
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in doc.RootElement.EnumerateObject())
            if (!result.TryAdd(property.Name, property.Value.Clone())) Invalid("non_field_errors", "Duplicate field.");
        return result;
    }
    private static bool Bool(JsonElement value, string field)
    {
        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False) return value.GetBoolean();
        if (value.ValueKind == JsonValueKind.String && TryBool(value.GetString(), out var flag)) return flag;
        throw new Validation(field, "Must be a valid boolean.");
    }
    private static long? Parent(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) && CategoryRules.IsValidId(number)) return number;
        if (value.ValueKind == JsonValueKind.String && TryId(value.GetString(), out var id)) return id;
        throw new Validation("parent", "Invalid choice");
    }
    private static string? StringValue(JsonElement value, string field, bool nullable, int max)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            if (nullable) return null;
            throw new Validation(field, "This field may not be null.");
        }
        if (value.ValueKind != JsonValueKind.String) throw new Validation(field, "Not a valid string.");
        var text = value.GetString()!.Trim();
        if (text.Contains('\0')) throw new Validation(field, "Not a valid string.");
        if (!CategoryRules.Fits(text, max)) throw new Validation(field, $"Ensure this field has no more than {max} characters.");
        return text;
    }
    private static void ValidateIcon(string? icon, IHostEnvironment env)
    {
        if (string.IsNullOrEmpty(icon)) return;
        var fields = icon.Split(':');
        if (fields.Length != 3) Invalid("_icon", $"Invalid icon format: {icon}, expected: pack:name:variant");
        if (fields[0] != "ti") Invalid("_icon", "Invalid icon pack.");
        var path = Path.Combine(env.ContentRootPath, "CompatibilityAssets", "tabler-icons", "icons.json");
        if (!File.Exists(path) || new FileInfo(path).Length > 2_000_000) throw new IOException("Pinned icon catalog unavailable.");
        using var stream = File.OpenRead(path);
        using var catalog = JsonDocument.Parse(stream);
        if (!catalog.RootElement.TryGetProperty(fields[1], out var item)) Invalid("_icon", $"Invalid icon name: {fields[1]}");
        if (!item.TryGetProperty("variants", out var variants) || !variants.TryGetProperty(fields[2], out _))
            Invalid("_icon", $"Invalid icon variant: {fields[2]}");
    }

    private static async Task<IResult> WriteAsync(HttpContext http, MyInvenTreeDbContext db, ICurrentActor current,
        OpaqueSessionStore sessions, IHostEnvironment env, TimeProvider clock, long? id, CancellationToken ct)
    {
        Headers(http);
        if (!HasSlash(http) || (id.HasValue && !CategoryRules.IsValidId(id.Value))) return Missing();
        if (Actor(current) is not long actor || !AuthTransport.IsAllowed(http)) return Unauthorized();
        var deleting = HttpMethods.IsDelete(http.Request.Method);
        var resourceId = id.HasValue ? CategoryAccess.WireId(id.Value) : "";
        try
        {
            // Do not hold account/session/tree locks while waiting for client bytes.
            // Retain parse errors until authorization has established visibility
            // and write permission; malformed input must not change 403/404 policy.
            Dictionary<string, JsonElement>? parsedInput = null;
            IResult? inputError = null;
            try { parsedInput = await Input(http.Request, ct); }
            catch (Validation error) { inputError = Error(error.Field, error.Message); }
            catch (JsonException) { inputError = Error("non_field_errors", "Invalid JSON."); }

            // Re-evaluate all rights inside the transaction. For delete, discover
            // every exact-grant recipient before locks; if that set changed before
            // acquiring the domain lock, abort and retry with the enlarged set.
            for (var attempt = 0; attempt < 4; attempt++)
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                var recipients = deleting
                    ? await db.AuthPermissionGrants.AsNoTracking().Where(g => g.Resource == CategoryAccess.Resource && g.ResourceId == resourceId)
                        .Select(g => g.AccountId).Distinct().ToArrayAsync(ct)
                    : Array.Empty<long>();
                var accountIds = recipients.Append(actor).Distinct().ToArray();
                var lockedAccounts = await CatalogWriteLocks.LockAccountsAsync(db, accountIds, ct);
                if (!lockedAccounts.Contains(actor)) return Unauthorized();
                if (await sessions.LockAuthenticatedAsync(AuthTransport.Session(http), actor, ct) is null) return Unauthorized();
                if (!await sessions.ValidateCsrfAsync(AuthTransport.Session(http), AuthTransport.Csrf(http), AuthTransport.Header(http), ct))
                    return AuthTransport.CsrfDenied();
                await CatalogWriteLocks.LockGrantsAsync(db, lockedAccounts, ct);
                var access = await CategoryAccess.LoadAsync(db, actor, ct);
                if (!access.Collection("view")) return Forbidden();
                if (id is null && !access.Collection("add")) return Forbidden();
                await CatalogWriteLocks.LockTreeAsync(db, ct);
                if (deleting && await db.AuthPermissionGrants.AsNoTracking().AnyAsync(g => g.Resource == CategoryAccess.Resource &&
                    g.ResourceId == resourceId && !lockedAccounts.Contains(g.AccountId), ct))
                {
                    await tx.RollbackAsync(ct);
                    db.ChangeTracker.Clear();
                    continue;
                }

                var categories = await db.CatalogCategories.OrderBy(c => c.Id).ToArrayAsync(ct);
                var nodes = categories.Select(CategorySnapshot.Node).ToArray();
                var all = new CategoryHierarchy(nodes);
                var visible = new CategoryHierarchy(nodes.Where(n => access.Object("view", n.Id)));
                CatalogCategory? category = null;
                if (id is long pk)
                {
                    if (!visible.Contains(pk)) return Missing();
                    if (!access.Object(deleting ? "delete" : "change", pk)) return Forbidden();
                    category = categories.Single(c => c.Id == pk);
                }
                if (inputError is not null) return inputError;
                var input = parsedInput!;
                if (deleting)
                {
                    if (input.Keys.Any(k => k is not ("delete_parts" or "delete_child_categories")))
                        return Error("non_field_errors", "Unsupported deletion field.");
                    foreach (var flag in new[] { "delete_parts", "delete_child_categories" })
                        if (!input.ContainsKey(flag)) return Error(flag, "This field is required.");
                    var deleteParts = Bool(input["delete_parts"], "delete_parts");
                    var deleteChildren = Bool(input["delete_child_categories"], "delete_child_categories");
                    var hasChildren = categories.Any(c => c.ParentId == id);
                    var hasParts = await db.CatalogParts.AnyAsync(p => p.CategoryId == id, ct);
                    if (!CategoryRules.MayDelete(hasChildren, hasParts, deleteChildren, deleteParts) ||
                        await db.CatalogCategoryParameterTemplates.AnyAsync(a => a.CategoryId == id, ct))
                        return Error("non_field_errors", "Only empty, unreferenced categories can be deleted; cascading deletion is unsupported.");
                    var exact = await db.AuthPermissionGrants.Where(g => g.Resource == CategoryAccess.Resource && g.ResourceId == resourceId).ToArrayAsync(ct);
                    db.AuthPermissionGrants.RemoveRange(exact);
                    foreach (var grant in exact)
                        db.CatalogAuditEvents.Add(new CatalogAuditEvent { ActorId = actor, RecipientId = grant.AccountId,
                            Resource = CategoryAccess.Resource, ResourceId = resourceId, Operation = "revoke_on_delete",
                            Detail = JsonSerializer.Serialize(new { action = grant.Action }), CreatedAtUtc = clock.GetUtcNow() });
                    db.CatalogCategories.Remove(category!);
                    db.CatalogAuditEvents.Add(Audit(actor, resourceId, "delete", CategorySnapshot.Node(category!), clock));
                    await db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    return Results.NoContent();
                }
                foreach (var (key, value) in input)
                {
                    if (key is "name" or "description" or "parent" or "structural" or "default_keywords" or "icon") continue;
                    // Legacy frontend forms may submit these explicit no-op defaults;
                    // never apply an unsupported stock or starred mutation.
                    if (key == "default_location" && value.ValueKind == JsonValueKind.Null) continue;
                    if (key == "starred" && value.ValueKind == JsonValueKind.False) continue;
                    return Error(key, "This field is not supported in Task 11.");
                }
                var creating = category is null;
                var old = category is null ? null : CategorySnapshot.Node(category);
                if ((creating || HttpMethods.IsPut(http.Request.Method)) && !input.ContainsKey("name"))
                    return Error("name", "This field is required.");
                var name = input.TryGetValue("name", out var nameValue) ? StringValue(nameValue, "name", false, 100)! : category!.Name;
                if (!CategoryRules.IsValidName(name)) return Error("name", "This field may not be blank.");
                var description = input.TryGetValue("description", out var desc) ? StringValue(desc, "description", false, 250)! : category?.Description ?? "";
                var parent = input.TryGetValue("parent", out var parentValue) ? Parent(parentValue) : category?.ParentId;
                var structural = input.TryGetValue("structural", out var structure) ? Bool(structure, "structural") : category?.Structural ?? false;
                var keywords = input.TryGetValue("default_keywords", out var keywordValue) ? StringValue(keywordValue, "default_keywords", true, 250) : category?.DefaultKeywords;
                var icon = input.TryGetValue("icon", out var iconValue) ? StringValue(iconValue, "icon", true, 100) : category?.Icon;
                if (input.ContainsKey("icon")) ValidateIcon(icon, env);
                if (parent is long p && !visible.Contains(p)) return Error("parent", "Invalid choice");
                if (creating || old!.ParentId != parent)
                {
                    if (old?.ParentId is long previous && !access.Object("change", previous)) return Forbidden();
                    if (parent is long proposed && !access.Object("change", proposed)) return Forbidden();
                }
                if (id is long existingId && !all.CanReparent(existingId, parent)) return Error("parent", "Invalid choice");
                if (CategoryRules.DuplicateSibling(nodes, name, parent, id))
                    return Error("non_field_errors", "Duplicate names cannot exist under the same parent");
                if (id.HasValue && structural && await db.CatalogParts.AnyAsync(p => p.CategoryId == id, ct))
                    return Error("non_field_errors", "You cannot make this part category structural because some parts are already assigned to it!");
                // Apply only validated fields. No unrelated model or stock write.
                if (creating)
                {
                    category = new CatalogCategory { Name = name };
                    db.CatalogCategories.Add(category);
                }
                category!.Name = name; category.Description = description; category.ParentId = parent;
                category.Structural = structural; category.DefaultKeywords = keywords; category.Icon = icon;
                await db.SaveChangesAsync(ct);
                if (!CategoryRules.IsValidId(category.Id)) return Error("pk", "Identifier capacity exceeded.");
                var savedId = CategoryAccess.WireId(category.Id);
                if (creating)
                {
                    foreach (var action in access.Collection("change") ? new[] { "view", "change" } : new[] { "view" })
                    {
                        db.AuthPermissionGrants.Add(new AuthPermissionGrant { AccountId = actor, Resource = CategoryAccess.Resource,
                            Action = action, ResourceId = savedId });
                        db.CatalogAuditEvents.Add(new CatalogAuditEvent { ActorId = actor, RecipientId = actor,
                            Resource = CategoryAccess.Resource, ResourceId = savedId, Operation = "creator_grant",
                            Detail = JsonSerializer.Serialize(new { action }), CreatedAtUtc = clock.GetUtcNow() });
                    }
                }
                db.CatalogAuditEvents.Add(Audit(actor, savedId, creating ? "create" : "update", new { before = old, after = CategorySnapshot.Node(category) }, clock));
                await db.SaveChangesAsync(ct);
                var snapshot = await CategorySnapshot.LoadAsync(db, await CategoryAccess.LoadAsync(db, actor, ct), ct);
                var row = snapshot.Row(snapshot.Nodes.Single(n => n.Id == category.Id), path: true);
                await tx.CommitAsync(ct);
                return Results.Json(row, statusCode: creating ? 201 : 200);
            }
            return Results.Json(new { detail = "Concurrent authorization change; retry." }, statusCode: 409);
        }
        catch (Validation error) { return Error(error.Field, error.Message); }
        catch (JsonException) { return Error("non_field_errors", "Invalid JSON."); }
        catch (IOException) { return Results.StatusCode(503); }
        catch (DbUpdateException error) when (error.InnerException is PostgresException p &&
            p.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.CheckViolation)
        {
            return Error("non_field_errors", "The category change violates a data integrity constraint.");
        }
    }

    private static CatalogAuditEvent Audit(long actor, string resourceId, string operation, object detail, TimeProvider clock) =>
        new() { ActorId = actor, Resource = CategoryAccess.Resource, ResourceId = resourceId,
            Operation = operation, Detail = JsonSerializer.Serialize(detail), CreatedAtUtc = clock.GetUtcNow() };
}
