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

/// <summary>
/// Bounded Task 15 sourcing adapter. It deliberately excludes price breaks,
/// supplier availability, stock, tags, notes, parameters and import workflows.
/// </summary>
internal static class SourcingEndpoints
{
    private const string ManufacturerRoute = "/api/company/part/manufacturer/";
    private const string SupplierRoute = "/api/company/part/";
    private const string ManufacturerResource = "manufacturerpart";
    private const string SupplierResource = "supplierpart";
    private const int MaxBodyBytes = 16384;
    private const int MaxPageSize = 500;

    public static void MapMyInvenTreeSourcing(this WebApplication app)
    {
        MapResource(app, ManufacturerRoute, manufacturer: true);
        MapResource(app, SupplierRoute, manufacturer: false);
    }

    private static void MapResource(WebApplication app, string route, bool manufacturer)
    {
        app.MapMethods(route, ["GET", "HEAD", "OPTIONS"],
            (HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor, OpaqueSessionStore sessions,
                CancellationToken ct) => ReadAsync(http, db, actor, sessions, manufacturer, null, ct)).RequireAuthorization();
        app.MapPost(route,
            (HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor, OpaqueSessionStore sessions,
                TimeProvider clock, CancellationToken ct) =>
                GuardWriteAsync(() => WriteAsync(http, db, actor, sessions, clock, manufacturer, null, ct))).RequireAuthorization();
        app.MapMethods(route + "{id:long:min(1)}/", ["GET", "HEAD", "OPTIONS"],
            (long id, HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor, OpaqueSessionStore sessions,
                CancellationToken ct) => ReadAsync(http, db, actor, sessions, manufacturer, id, ct)).RequireAuthorization();
        app.MapMethods(route + "{id:long:min(1)}/", ["PUT", "PATCH", "DELETE"],
            (long id, HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor, OpaqueSessionStore sessions,
                TimeProvider clock, CancellationToken ct) =>
                GuardWriteAsync(() => WriteAsync(http, db, actor, sessions, clock, manufacturer, id, ct))).RequireAuthorization();
    }

    private static string Resource(bool manufacturer) => manufacturer ? ManufacturerResource : SupplierResource;
    private static string Route(bool manufacturer) => manufacturer ? ManufacturerRoute : SupplierRoute;
    private static long? Actor(ICurrentActor actor) =>
        actor.IsAuthenticated && long.TryParse(actor.SubjectId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) &&
        CategoryRules.IsValidId(id) ? id : null;

    private static void Headers(HttpContext http)
    {
        AuthTransport.NoStore(http);
        http.Response.Headers.Vary = "Accept, origin, Accept-Language, Cookie";
    }

    private static IResult Error(string field, string message) =>
        Results.Json(new Dictionary<string, string[]> { [field] = [message] }, statusCode: 400);
    private static IResult Unauthorized() =>
        Results.Json(new { detail = "Authentication credentials were not provided." }, statusCode: 401);
    private static IResult Forbidden() =>
        Results.Json(new { detail = "You do not have permission to perform this action." }, statusCode: 403);
    private static IResult Missing() => Results.Json(new { detail = "Not found." }, statusCode: 404);
    private static IResult Conflict(string detail) => Results.Json(new { detail }, statusCode: 409);
    private static IResult Head(HttpContext http)
    {
        http.Response.ContentType = "application/json";
        return Results.Ok();
    }

    private sealed class SourcingAccess(AuthPermissionGrant[] grants)
    {
        public static async Task<SourcingAccess> LoadAsync(MyInvenTreeDbContext db, long actor, CancellationToken ct) =>
            new(await db.AuthPermissionGrants.AsNoTracking()
                .Where(g => g.AccountId == actor && (g.Resource == ManufacturerResource || g.Resource == SupplierResource))
                .ToArrayAsync(ct));

        public bool Collection(string resource, string action) =>
            grants.Any(g => g.Resource == resource && g.Action == action && g.ResourceId == "");

        public bool Object(string resource, string action, long id) =>
            grants.Any(g => g.Resource == resource && g.Action == action && g.ResourceId == id.ToString(CultureInfo.InvariantCulture));

        public long[] Ids(string resource, string action) => grants
            .Where(g => g.Resource == resource && g.Action == action && g.ResourceId != "")
            .Select(g => long.TryParse(g.ResourceId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) &&
                CategoryRules.IsValidId(id) && id.ToString(CultureInfo.InvariantCulture) == g.ResourceId ? id : 0)
            .Where(id => id > 0).Distinct().ToArray();
    }

    private sealed record Snapshot(
        CatalogPart[] Parts,
        CatalogCompany[] Companies,
        CatalogManufacturerPart[] ManufacturerParts,
        CatalogSupplierPart[] SupplierParts)
    {
        public Dictionary<long, CatalogPart> PartsById { get; } = Parts.ToDictionary(x => x.Id);
        public Dictionary<long, CatalogCompany> CompaniesById { get; } = Companies.ToDictionary(x => x.Id);
        public Dictionary<long, CatalogManufacturerPart> ManufacturerPartsById { get; } = ManufacturerParts.ToDictionary(x => x.Id);
    }

    private static async Task<Snapshot> LoadSnapshotAsync(MyInvenTreeDbContext db, SourcingAccess sourcing,
        long actor, CancellationToken ct)
    {
        var categoryAccess = await CategoryAccess.LoadAsync(db, actor, ct);
        var categories = await CategorySnapshot.LoadAsync(db, categoryAccess, ct);
        var parts = await PartAccess.Visible(db, categoryAccess, categories).ToArrayAsync(ct);

        var companyAccess = await CompanyAccess.LoadAsync(db, actor, ct);
        var companyIds = companyAccess.Collection("view") ? companyAccess.Ids("view") : [];
        var companies = await db.CatalogCompanies.AsNoTracking()
            .Where(c => companyIds.Contains(c.Id)).ToArrayAsync(ct);

        var manufacturerIds = sourcing.Collection(ManufacturerResource, "view")
            ? sourcing.Ids(ManufacturerResource, "view") : [];
        var manufacturerParts = await db.CatalogManufacturerParts.AsNoTracking()
            .Where(x => manufacturerIds.Contains(x.Id) &&
                parts.Select(p => p.Id).Contains(x.PartId) &&
                (x.ManufacturerId == null || companyIds.Contains(x.ManufacturerId.Value)))
            .ToArrayAsync(ct);

        var supplierIds = sourcing.Collection(SupplierResource, "view")
            ? sourcing.Ids(SupplierResource, "view") : [];
        var visibleManufacturerIds = manufacturerParts.Select(x => x.Id).ToArray();
        var supplierParts = await db.CatalogSupplierParts.AsNoTracking()
            .Where(x => supplierIds.Contains(x.Id) &&
                parts.Select(p => p.Id).Contains(x.PartId) &&
                companyIds.Contains(x.SupplierId) &&
                (x.ManufacturerPartId == null || visibleManufacturerIds.Contains(x.ManufacturerPartId.Value)))
            .ToArrayAsync(ct);

        return new Snapshot(parts, companies, manufacturerParts, supplierParts);
    }

    private static bool CanChangeSibling(Snapshot snapshot, SourcingAccess access, long id) =>
        snapshot.SupplierParts.Any(x => x.Id == id) && access.Object(SupplierResource, "change", id);

    private static Dictionary<string, object?> PartBrief(CatalogPart p) => new()
    {
        ["pk"] = p.Id, ["name"] = p.Name, ["full_name"] = p.Name,
        ["IPN"] = p.InternalPartNumber ?? "", ["description"] = p.Description,
        ["units"] = p.Units ?? "", ["active"] = p.Active, ["purchaseable"] = p.Purchaseable
    };

    private static Dictionary<string, object?> CompanyBrief(CatalogCompany c) => new()
    {
        ["pk"] = c.Id, ["name"] = c.Name, ["active"] = c.Active,
        ["description"] = c.Description, ["currency"] = c.Currency,
        ["tax_id"] = c.TaxId, ["website"] = c.Website
    };

    private static Dictionary<string, object?> ManufacturerRow(CatalogManufacturerPart item, Snapshot snapshot, SourcingAccess access)
    {
        snapshot.PartsById.TryGetValue(item.PartId, out var part);
        CatalogCompany? company = null;
        if (item.ManufacturerId is long companyId) snapshot.CompaniesById.TryGetValue(companyId, out company);
        return new Dictionary<string, object?>
        {
            ["pk"] = item.Id, ["part"] = item.PartId, ["manufacturer"] = item.ManufacturerId,
            ["MPN"] = item.Mpn, ["description"] = item.Description, ["link"] = item.Link,
            ["part_detail"] = part is null ? null : PartBrief(part),
            ["manufacturer_detail"] = company is null ? null : CompanyBrief(company),
            ["pretty_name"] = company is null ? item.Mpn : string.Join(" | ", new[] { company.Name, item.Mpn }.Where(x => !string.IsNullOrWhiteSpace(x))),
            ["permissions"] = new Dictionary<string, object?> { ["view"] = true, ["change"] = access.Object(ManufacturerResource, "change", item.Id), ["delete"] = access.Object(ManufacturerResource, "delete", item.Id) }
        };
    }

    private static Dictionary<string, object?> SupplierRow(CatalogSupplierPart item, Snapshot snapshot, SourcingAccess access)
    {
        snapshot.PartsById.TryGetValue(item.PartId, out var part);
        snapshot.CompaniesById.TryGetValue(item.SupplierId, out var supplier);
        CatalogManufacturerPart? manufacturerPart = null;
        CatalogCompany? manufacturer = null;
        if (item.ManufacturerPartId is long mpId && snapshot.ManufacturerPartsById.TryGetValue(mpId, out var found))
        {
            manufacturerPart = found;
            if (found.ManufacturerId is long manufacturerId)
                snapshot.CompaniesById.TryGetValue(manufacturerId, out manufacturer);
        }
        return new Dictionary<string, object?>
        {
            ["pk"] = item.Id, ["part"] = item.PartId, ["supplier"] = item.SupplierId,
            ["manufacturer_part"] = item.ManufacturerPartId, ["MPN"] = manufacturerPart?.Mpn,
            ["SKU"] = item.Sku, ["active"] = item.Active, ["primary"] = item.Primary,
            ["description"] = item.Description, ["link"] = item.Link, ["packaging"] = item.Packaging,
            ["pack_quantity"] = item.PackQuantity, ["pack_quantity_native"] = item.PackQuantityNative,
            ["part_detail"] = part is null ? null : PartBrief(part),
            ["supplier_detail"] = supplier is null ? null : CompanyBrief(supplier),
            ["manufacturer_part_detail"] = manufacturerPart is null ? null : new Dictionary<string, object?>
            {
                ["pk"] = manufacturerPart.Id, ["part"] = manufacturerPart.PartId,
                ["manufacturer"] = manufacturerPart.ManufacturerId, ["MPN"] = manufacturerPart.Mpn,
                ["description"] = manufacturerPart.Description, ["link"] = manufacturerPart.Link
            },
            ["manufacturer_detail"] = manufacturer is null ? null : CompanyBrief(manufacturer),
            ["pretty_name"] = string.Join(" | ", new[] { supplier?.Name, manufacturer?.Name, manufacturerPart?.Mpn, item.Sku }
                .Where(x => !string.IsNullOrWhiteSpace(x))),
            ["permissions"] = new Dictionary<string, object?> { ["view"] = true, ["change"] = access.Object(SupplierResource, "change", item.Id), ["delete"] = access.Object(SupplierResource, "delete", item.Id) }
        };
    }

    private static string? QueryValue(HttpContext http, string key) => http.Request.Query[key].LastOrDefault();

    private static bool TryQueryId(HttpContext http, string key, out long? id)
    {
        id = null;
        var raw = QueryValue(http, key);
        if (string.IsNullOrWhiteSpace(raw)) return true;
        if (!long.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ||
            !CategoryRules.IsValidId(parsed)) return false;
        id = parsed;
        return true;
    }

    private static bool TryQueryBool(HttpContext http, string key, out bool? flag)
    {
        flag = null;
        var raw = QueryValue(http, key);
        if (string.IsNullOrWhiteSpace(raw)) return true;
        if (!TryBool(raw, out var parsed)) return false;
        flag = parsed;
        return true;
    }

    private static bool TryBool(string? raw, out bool value)
    {
        value = raw?.ToLowerInvariant() is "true" or "1" or "yes" or "y" or "on" or "t" or "ok";
        return value || raw?.ToLowerInvariant() is "false" or "0" or "no" or "n" or "off" or "f";
    }

    // Search only fields belonging to resources the actor is allowed to see.
    // Snapshot contains no inaccessible Part, Company, or linked manufacturer record.
    private static bool Includes(string? value, string term) =>
        value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;

    private static bool MatchesManufacturerSearch(CatalogManufacturerPart item, Snapshot snapshot, string term) =>
        Includes(item.Mpn, term) || Includes(item.Description, term) ||
        snapshot.PartsById.TryGetValue(item.PartId, out var part) &&
            (Includes(part.Name, term) || Includes(part.InternalPartNumber, term)) ||
        item.ManufacturerId is long manufacturerId &&
            snapshot.CompaniesById.TryGetValue(manufacturerId, out var manufacturer) &&
            Includes(manufacturer.Name, term);

    private static bool MatchesSupplierSearch(CatalogSupplierPart item, Snapshot snapshot, string term) =>
        Includes(item.Sku, term) || Includes(item.Description, term) || Includes(item.Packaging, term) ||
        snapshot.PartsById.TryGetValue(item.PartId, out var part) &&
            (Includes(part.Name, term) || Includes(part.InternalPartNumber, term)) ||
        snapshot.CompaniesById.TryGetValue(item.SupplierId, out var supplier) &&
            Includes(supplier.Name, term) ||
        item.ManufacturerPartId is long manufacturerPartId &&
            snapshot.ManufacturerPartsById.TryGetValue(manufacturerPartId, out var manufacturerPart) &&
            Includes(manufacturerPart.Mpn, term);

    private static IResult ManufacturerQuery(HttpContext http, Snapshot snapshot, SourcingAccess access)
    {
        if (!TryQueryId(http, "part", out var partId) ||
            !TryQueryId(http, "manufacturer", out var manufacturerId) ||
            !TryQueryBool(http, "part_active", out var partActive) ||
            !TryQueryBool(http, "manufacturer_active", out var manufacturerActive))
            return Error("non_field_errors", "Invalid sourcing filter.");

        IEnumerable<CatalogManufacturerPart> rows = snapshot.ManufacturerParts;
        if (partId.HasValue) rows = rows.Where(x => x.PartId == partId.Value);
        if (manufacturerId.HasValue) rows = rows.Where(x => x.ManufacturerId == manufacturerId.Value);
        if (partActive.HasValue) rows = rows.Where(x => snapshot.PartsById[x.PartId].Active == partActive.Value);
        if (manufacturerActive.HasValue) rows = rows.Where(x => x.ManufacturerId is long mid &&
            snapshot.CompaniesById[mid].Active == manufacturerActive.Value);
        if (QueryValue(http, "MPN") is { Length: > 0 } mpn)
            rows = rows.Where(x => string.Equals(x.Mpn, mpn, StringComparison.OrdinalIgnoreCase));

        var search = QueryValue(http, "search");
        if (!string.IsNullOrWhiteSpace(search))
        {
            foreach (var term in search.Split([' ', ',', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                rows = rows.Where(x => MatchesManufacturerSearch(x, snapshot, term));
        }

        var ordering = (QueryValue(http, "ordering") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        var descending = ordering?.StartsWith('-') == true;
        var field = ordering?.TrimStart('-');
        Func<CatalogManufacturerPart, IComparable?> key = field switch
        {
            "MPN" => x => x.Mpn,
            "manufacturer" => x => x.ManufacturerId is long mid ? snapshot.CompaniesById[mid].Name : "",
            "part" => x => snapshot.PartsById[x.PartId].Name,
            _ => x => x.Id
        };
        var ordered = descending ? rows.OrderByDescending(key, ComparableComparer.Instance) : rows.OrderBy(key, ComparableComparer.Instance);
        return Page(http, ordered.ThenBy(x => x.Id), x => ManufacturerRow(x, snapshot, access));
    }

    private static IResult SupplierQuery(HttpContext http, Snapshot snapshot, SourcingAccess access)
    {
        if (!TryQueryId(http, "part", out var partId) ||
            !TryQueryId(http, "supplier", out var supplierId) ||
            !TryQueryId(http, "manufacturer_part", out var manufacturerPartId) ||
            !TryQueryId(http, "manufacturer", out var manufacturerId) ||
            !TryQueryBool(http, "active", out var active) ||
            !TryQueryBool(http, "primary", out var primary) ||
            !TryQueryBool(http, "part_active", out var partActive) ||
            !TryQueryBool(http, "supplier_active", out var supplierActive))
            return Error("non_field_errors", "Invalid sourcing filter.");

        IEnumerable<CatalogSupplierPart> rows = snapshot.SupplierParts;
        if (partId.HasValue) rows = rows.Where(x => x.PartId == partId.Value);
        if (supplierId.HasValue) rows = rows.Where(x => x.SupplierId == supplierId.Value);
        if (manufacturerPartId.HasValue) rows = rows.Where(x => x.ManufacturerPartId == manufacturerPartId.Value);
        if (manufacturerId.HasValue) rows = rows.Where(x => x.ManufacturerPartId is long mid &&
            snapshot.ManufacturerPartsById.TryGetValue(mid, out var mp) && mp.ManufacturerId == manufacturerId.Value);
        if (active.HasValue) rows = rows.Where(x => x.Active == active.Value);
        if (primary.HasValue) rows = rows.Where(x => x.Primary == primary.Value);
        if (partActive.HasValue) rows = rows.Where(x => snapshot.PartsById[x.PartId].Active == partActive.Value);
        if (supplierActive.HasValue) rows = rows.Where(x => snapshot.CompaniesById[x.SupplierId].Active == supplierActive.Value);
        if (QueryValue(http, "SKU") is { Length: > 0 } sku)
            rows = rows.Where(x => string.Equals(x.Sku, sku, StringComparison.OrdinalIgnoreCase));
        if (QueryValue(http, "MPN") is { Length: > 0 } mpn)
            rows = rows.Where(x => x.ManufacturerPartId is long mid &&
                snapshot.ManufacturerPartsById.TryGetValue(mid, out var mp) &&
                string.Equals(mp.Mpn, mpn, StringComparison.OrdinalIgnoreCase));

        var search = QueryValue(http, "search");
        if (!string.IsNullOrWhiteSpace(search))
        {
            foreach (var term in search.Split([' ', ',', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                rows = rows.Where(x => MatchesSupplierSearch(x, snapshot, term));
        }

        var ordering = (QueryValue(http, "ordering") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        var descending = ordering?.StartsWith('-') == true;
        var field = ordering?.TrimStart('-');
        Func<CatalogSupplierPart, IComparable?> key = field switch
        {
            "SKU" => x => x.Sku,
            "supplier" => x => snapshot.CompaniesById[x.SupplierId].Name,
            "manufacturer" => x => x.ManufacturerPartId is long mid && snapshot.ManufacturerPartsById.TryGetValue(mid, out var mp) &&
                mp.ManufacturerId is long mfr ? snapshot.CompaniesById[mfr].Name : "",
            "MPN" => x => x.ManufacturerPartId is long mid && snapshot.ManufacturerPartsById.TryGetValue(mid, out var mp) ? mp.Mpn : "",
            "active" => x => x.Active,
            "primary" => x => x.Primary,
            "packaging" => x => x.Packaging ?? "",
            "pack_quantity" => x => x.PackQuantityNative,
            "part" => x => snapshot.PartsById[x.PartId].Name,
            _ => x => x.Id
        };
        var ordered = descending ? rows.OrderByDescending(key, ComparableComparer.Instance) : rows.OrderBy(key, ComparableComparer.Instance);
        return Page(http, ordered.ThenBy(x => x.Id), x => SupplierRow(x, snapshot, access));
    }

    private sealed class ComparableComparer : IComparer<IComparable?>
    {
        public static ComparableComparer Instance { get; } = new();
        public int Compare(IComparable? x, IComparable? y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x is null) return -1;
            if (y is null) return 1;
            return x.CompareTo(y);
        }
    }

    private static IResult Page<T>(HttpContext http, IEnumerable<T> rows, Func<T, object?> project)
    {
        var all = rows.ToArray();
        var q = http.Request.Query;
        var rawLimit = q["limit"].LastOrDefault();
        var rawOffset = q["offset"].LastOrDefault();
        if (string.IsNullOrWhiteSpace(rawLimit))
        {
            if (!string.IsNullOrWhiteSpace(rawOffset)) return Error("offset", "Offset requires a page size.");
            return Results.Json(all.Select(project).ToArray());
        }
        if (!int.TryParse(rawLimit, NumberStyles.None, CultureInfo.InvariantCulture, out var limit) ||
            limit < 1 || limit > MaxPageSize) return Error("limit", "Page size must be between 1 and 500.");
        var offset = 0;
        if (!string.IsNullOrWhiteSpace(rawOffset) &&
            (!int.TryParse(rawOffset, NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset < 0))
            return Error("offset", "A non-negative integer is required.");

        string Link(int next)
        {
            var pairs = q.Where(x => x.Key is not ("offset" or "limit"))
                .ToDictionary(x => x.Key, x => x.Value.LastOrDefault());
            pairs["limit"] = limit.ToString(CultureInfo.InvariantCulture);
            if (next > 0) pairs["offset"] = next.ToString(CultureInfo.InvariantCulture);
            return QueryHelpers.AddQueryString(http.Request.Scheme + "://" + http.Request.Host + http.Request.Path, pairs);
        }

        return Results.Json(new
        {
            count = all.Length,
            next = (long)offset + limit < all.Length ? Link(offset + limit) : null,
            previous = offset > 0 ? Link(Math.Max(0, offset - limit)) : null,
            results = all.Skip(offset).Take(limit).Select(project).ToArray()
        });
    }

    private static Dictionary<string, object?> Field(string type, string label, bool required = false,
        bool readOnly = false, bool nullable = false) => new()
    {
        ["type"] = type, ["label"] = label, ["required"] = required,
        ["read_only"] = readOnly, ["allow_null"] = nullable
    };

    private static Dictionary<string, object?> Text(string label, int maxLength, bool required = false,
        bool nullable = false, string type = "string")
    {
        var field = Field(type, label, required, nullable: nullable);
        field["allow_blank"] = !required;
        field["max_length"] = maxLength;
        return field;
    }

    private static Dictionary<string, object?> Related(string label, string model, string url,
        bool required = false, bool nullable = true)
    {
        var field = Field("related field", label, required, nullable: nullable);
        field["model"] = model;
        field["api_url"] = url;
        field["pk_field"] = "pk";
        field["filters"] = new Dictionary<string, object?>();
        return field;
    }

    private static Dictionary<string, object?> Fields(bool manufacturer, bool readOnly)
    {
        var fields = manufacturer
            ? new Dictionary<string, object?>
            {
                ["pk"] = Field("integer", "ID", readOnly: true),
                ["part"] = Related("Base Part", "part", "/api/part/", required: true, nullable: false),
                ["manufacturer"] = Related("Manufacturer", "company", "/api/company/", required: true, nullable: false),
                ["MPN"] = Text("Manufacturer Part Number", 100, required: true, nullable: false),
                ["description"] = Text("Description", 250, nullable: true),
                ["link"] = Text("Link", 2000, nullable: true, type: "url")
            }
            : new Dictionary<string, object?>
            {
                ["pk"] = Field("integer", "ID", readOnly: true),
                ["part"] = Related("Base Part", "part", "/api/part/", required: true, nullable: false),
                ["supplier"] = Related("Supplier", "company", "/api/company/", required: true, nullable: false),
                ["manufacturer_part"] = Related("Manufacturer Part", "manufacturerpart", ManufacturerRoute),
                ["SKU"] = Text("Supplier SKU", 100, required: true),
                ["description"] = Text("Description", 250, nullable: true),
                ["link"] = Text("Link", 2000, nullable: true, type: "url"),
                ["active"] = new Dictionary<string, object?>(Field("boolean", "Active")) { ["default"] = true },
                ["primary"] = new Dictionary<string, object?>(Field("boolean", "Primary")) { ["default"] = false },
                ["packaging"] = Text("Packaging", 50, nullable: true),
                ["pack_quantity"] = new Dictionary<string, object?>(Text("Pack Quantity", 25))
                    { ["default"] = "1" },
                ["pack_quantity_native"] = Field("decimal", "Native Pack Quantity", readOnly: true)
            };
        if (readOnly)
            foreach (var field in fields.Values.OfType<Dictionary<string, object?>>())
                field["read_only"] = true;
        return fields;
    }

    private static IResult Metadata(HttpContext http, bool manufacturer, long? id,
        SourcingAccess access, bool canDelete)
    {
        var resource = Resource(manufacturer);
        var actions = new Dictionary<string, object?> { ["GET"] = Fields(manufacturer, readOnly: true) };
        if (id is null && access.Collection(resource, "add"))
            actions["POST"] = Fields(manufacturer, readOnly: false);
        if (id is long pk && access.Object(resource, "change", pk))
            actions["PUT"] = Fields(manufacturer, readOnly: false);
        if (id is long deleteId && access.Object(resource, "delete", deleteId) && canDelete)
            actions["DELETE"] = new Dictionary<string, object?>();
        return Results.Json(new
        {
            name = manufacturer ? "Manufacturer Part List" : "Supplier Part List",
            description = manufacturer ? "Manufacturer part sourcing records." : "Supplier part sourcing records.",
            model = resource, renders = new[] { "application/json" }, parses = new[] { "application/json" }, actions
        });
    }

    private static async Task<IResult> ReadAsync(HttpContext http, MyInvenTreeDbContext db, ICurrentActor current,
        OpaqueSessionStore sessions, bool manufacturer, long? id, CancellationToken ct)
    {
        Headers(http);
        if (http.Request.Path.Value?.EndsWith('/') != true || (id.HasValue && !CategoryRules.IsValidId(id.Value)))
            return Missing();
        if (Actor(current) is not long actor || !AuthTransport.IsAllowed(http)) return Unauthorized();

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if ((await sessions.ResolveAsync(AuthTransport.Session(http), ct))?.AccountId != actor) return Unauthorized();
        var access = await SourcingAccess.LoadAsync(db, actor, ct);
        var resource = Resource(manufacturer);
        if (!access.Collection(resource, "view")) return Forbidden();

        var snapshot = await LoadSnapshotAsync(db, access, actor, ct);
        var rowExists = id is null || (manufacturer
            ? snapshot.ManufacturerParts.Any(x => x.Id == id.Value)
            : snapshot.SupplierParts.Any(x => x.Id == id.Value));
        if (!rowExists) return Missing();

        var canDelete = false;
        if (id is long pk)
        {
            canDelete = access.Object(resource, "delete", pk);
            if (manufacturer && canDelete)
                canDelete = !await db.CatalogSupplierParts.AsNoTracking().AnyAsync(x => x.ManufacturerPartId == pk, ct);
        }
        var allowed = new List<string> { "GET", "HEAD", "OPTIONS" };
        if (id is null && access.Collection(resource, "add")) allowed.Add("POST");
        if (id is long changeId && access.Object(resource, "change", changeId))
        {
            allowed.Add("PUT");
            allowed.Add("PATCH");
        }
        if (id is long && canDelete) allowed.Add("DELETE");
        http.Response.Headers.Allow = string.Join(", ", allowed);

        IResult result;
        if (HttpMethods.IsOptions(http.Request.Method))
            result = Metadata(http, manufacturer, id, access, canDelete);
        else if (HttpMethods.IsHead(http.Request.Method))
            result = Head(http);
        else if (id is long detailId)
            result = Results.Json(manufacturer
                ? ManufacturerRow(snapshot.ManufacturerParts.Single(x => x.Id == detailId), snapshot, access)
                : SupplierRow(snapshot.SupplierParts.Single(x => x.Id == detailId), snapshot, access));
        else
            result = manufacturer ? ManufacturerQuery(http, snapshot, access) : SupplierQuery(http, snapshot, access);

        await tx.CommitAsync(ct);
        return result;
    }

    private sealed class Validation(string field, string message) : Exception(message)
    {
        public string Field { get; } = field;
    }

    private static async Task<Dictionary<string, JsonElement>> Input(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength is > MaxBodyBytes) throw new Validation("non_field_errors", "Request body is too large.");
        var size = request.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (size is { IsReadOnly: false }) size.MaxRequestBodySize = MaxBodyBytes;
        // A missing Content-Length can mean either chunked JSON or a bodyless DELETE.
        // Read at most MaxBodyBytes before parsing to handle both without unbounded buffering.
        using var body = new MemoryStream();
        var chunk = new byte[4096];
        while (true)
        {
            var count = await request.Body.ReadAsync(chunk.AsMemory(), ct);
            if (count == 0) break;
            if (body.Length + count > MaxBodyBytes)
                throw new Validation("non_field_errors", "Request body is too large.");
            body.Write(chunk, 0, count);
        }
        if (body.Length == 0) return new(StringComparer.Ordinal);
        body.Position = 0;
        using var document = await JsonDocument.ParseAsync(body, cancellationToken: ct);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new Validation("non_field_errors", "Expected a JSON object.");
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.EnumerateObject())
            result[property.Name] = property.Value.Clone();
        return result;
    }

    private static long IdValue(JsonElement value, string field)
    {
        long id;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out id) ||
            value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out id))
        {
            if (CategoryRules.IsValidId(id)) return id;
        }
        throw new Validation(field, "Select a valid choice.");
    }

    private static long? NullableId(JsonElement value, string field)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        return IdValue(value, field);
    }

    private static string? StringValue(JsonElement value, string field, int max, bool nullable = false, bool required = false)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            if (nullable) return null;
            throw new Validation(field, "This field may not be null.");
        }
        if (value.ValueKind != JsonValueKind.String) throw new Validation(field, "Not a valid string.");
        var text = value.GetString() ?? "";
        if (text.Length > max) throw new Validation(field, $"Ensure this field has no more than {max} characters.");
        text = text.Trim();
        if (text.Length == 0)
        {
            if (required) throw new Validation(field, "This field may not be blank.");
            return nullable ? null : "";
        }
        return text;
    }

    private static bool BoolValue(JsonElement value, string field)
    {
        if (value.ValueKind == JsonValueKind.True) return true;
        if (value.ValueKind == JsonValueKind.False) return false;
        if (value.ValueKind == JsonValueKind.String && TryBool(value.GetString(), out var flag)) return flag;
        throw new Validation(field, "Must be a valid boolean.");
    }

    private static string? UrlValue(JsonElement value, string field, string? current)
    {
        var text = StringValue(value, field, 2000, nullable: true);
        if (!string.IsNullOrEmpty(text) &&
            (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")))
            throw new Validation(field, "Enter a valid URL.");
        return text;
    }

    private static (string Raw, decimal Native) PackQuantity(string? rawValue, string? partUnits)
    {
        var raw = (rawValue ?? "").Trim();
        if (raw.Length == 0) raw = "1";
        if (raw.Length > 25) throw new Validation("pack_quantity", "Ensure this field has no more than 25 characters.");
        var match = System.Text.RegularExpressions.Regex.Match(raw,
            @"^([+]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+))(?:\s+(.+))?$");
        if (!match.Success ||
            !decimal.TryParse(match.Groups[1].Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var value) || value <= 0)
            throw new Validation("pack_quantity", "Enter a positive decimal pack quantity.");
        var unit = match.Groups[2].Success ? match.Groups[2].Value.Trim() : "";
        if (unit.Length > 0 && (string.IsNullOrWhiteSpace(partUnits) ||
            !string.Equals(unit, partUnits.Trim(), StringComparison.OrdinalIgnoreCase)))
            throw new Validation("pack_quantity", "Pack quantity must use the Part's native units. Unit conversion is not supported in Task 15.");
        var scale = (decimal.GetBits(value)[3] >> 16) & 0x7F;
        if (scale > 10) throw new Validation("pack_quantity", "Pack quantity supports at most 10 decimal places.");
        return (raw, value);
    }

    private static async Task<IResult> WriteAsync(HttpContext http, MyInvenTreeDbContext db, ICurrentActor current,
        OpaqueSessionStore sessions, TimeProvider clock, bool manufacturer, long? id, CancellationToken ct)
    {
        Headers(http);
        if (http.Request.Path.Value?.EndsWith('/') != true || (id.HasValue && !CategoryRules.IsValidId(id.Value)))
            return Missing();
        if (Actor(current) is not long actor || !AuthTransport.IsAllowed(http)) return Unauthorized();

        Dictionary<string, JsonElement>? values = null;
        IResult? inputError = null;
        try { values = await Input(http.Request, ct); }
        catch (Validation e) { inputError = Error(e.Field, e.Message); }
        catch (JsonException) { inputError = Error("non_field_errors", "Invalid JSON."); }

        var resource = Resource(manufacturer);
        var wireId = id?.ToString(CultureInfo.InvariantCulture) ?? "";
        var deleting = HttpMethods.IsDelete(http.Request.Method);
        for (var attempt = 0; attempt < 4; attempt++)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var recipients = deleting
                ? await db.AuthPermissionGrants.AsNoTracking()
                    .Where(g => g.Resource == resource && g.ResourceId == wireId)
                    .Select(g => g.AccountId).Distinct().ToArrayAsync(ct)
                : Array.Empty<long>();
            var accountIds = recipients.Append(actor).Distinct().ToArray();
            var lockedAccounts = await CatalogWriteLocks.LockAccountsAsync(db, accountIds, ct);
            if (!lockedAccounts.Contains(actor)) return Unauthorized();
            if (await sessions.LockAuthenticatedAsync(AuthTransport.Session(http), actor, ct) is null) return Unauthorized();
            if (!await sessions.ValidateCsrfAsync(AuthTransport.Session(http), AuthTransport.Csrf(http), AuthTransport.Header(http), ct))
                return AuthTransport.CsrfDenied();
            await CatalogWriteLocks.LockGrantsAsync(db, lockedAccounts, ct);
            var access = await SourcingAccess.LoadAsync(db, actor, ct);
            if (!access.Collection(resource, "view")) return Forbidden();
            if (id is null && !access.Collection(resource, "add")) return Forbidden();

            await CatalogWriteLocks.LockCompaniesAsync(db, ct);
            await CatalogWriteLocks.LockTreeAsync(db, ct);
            await CatalogWriteLocks.LockSourcingAsync(db, ct);
            if (deleting && await db.AuthPermissionGrants.AsNoTracking().AnyAsync(g =>
                g.Resource == resource && g.ResourceId == wireId && !lockedAccounts.Contains(g.AccountId), ct))
            {
                await tx.RollbackAsync(ct);
                db.ChangeTracker.Clear();
                continue;
            }

            var snapshot = await LoadSnapshotAsync(db, access, actor, ct);
            CatalogManufacturerPart? manufacturerPart = null;
            CatalogSupplierPart? supplierPart = null;
            if (id is long pk)
            {
                if (manufacturer)
                    manufacturerPart = await db.CatalogManufacturerParts.SingleOrDefaultAsync(x => x.Id == pk, ct);
                else
                    supplierPart = await db.CatalogSupplierParts.SingleOrDefaultAsync(x => x.Id == pk, ct);
                var visible = manufacturer
                    ? snapshot.ManufacturerParts.Any(x => x.Id == pk)
                    : snapshot.SupplierParts.Any(x => x.Id == pk);
                if (!visible || (manufacturer ? manufacturerPart is null : supplierPart is null)) return Missing();
                if (!access.Object(resource, deleting ? "delete" : "change", pk)) return Forbidden();
            }
            if (inputError is not null) return inputError;
            values ??= new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            if (deleting)
            {
                if (values.Count != 0) return Error("non_field_errors", "DELETE does not accept a request body.");
                if (manufacturer && await db.CatalogSupplierParts.AnyAsync(x => x.ManufacturerPartId == id, ct))
                    return Conflict("Manufacturer Part is still referenced by Supplier Parts and cannot be deleted.");

                var grants = await db.AuthPermissionGrants.Where(g => g.Resource == resource && g.ResourceId == wireId).ToArrayAsync(ct);
                db.AuthPermissionGrants.RemoveRange(grants);
                foreach (var grant in grants)
                    db.CatalogAuditEvents.Add(Audit(actor, resource, wireId, "revoke_on_delete",
                        new { action = grant.Action }, clock, grant.AccountId));

                if (manufacturer)
                {
                    db.CatalogAuditEvents.Add(Audit(actor, resource, wireId, "delete", ManufacturerRow(manufacturerPart!, snapshot, access), clock));
                    db.CatalogManufacturerParts.Remove(manufacturerPart!);
                }
                else
                {
                    var deletedRow = SupplierRow(supplierPart!, snapshot, access);
                    if (supplierPart!.Primary)
                    {
                        var replacement = await db.CatalogSupplierParts.Where(x => x.PartId == supplierPart.PartId && x.Id != supplierPart.Id)
                            .OrderBy(x => x.Id).FirstOrDefaultAsync(ct);
                        if (replacement is not null && !CanChangeSibling(snapshot, access, replacement.Id)) return Forbidden();
                        // Release the filtered unique index slot before promoting a replacement.
                        supplierPart.Primary = false;
                        var releaseError = await PersistAsync(db, ct);
                        if (releaseError is not null) return releaseError;
                        if (replacement is not null)
                        {
                            replacement.Primary = true;
                            db.CatalogAuditEvents.Add(Audit(actor, SupplierResource, replacement.Id.ToString(CultureInfo.InvariantCulture), "primary_transition", new { before = false, after = true, reason = "delete" }, clock));
                            var promoteError = await PersistAsync(db, ct);
                            if (promoteError is not null) return promoteError;
                        }
                    }
                    db.CatalogAuditEvents.Add(Audit(actor, resource, wireId, "delete", deletedRow, clock));
                    db.CatalogSupplierParts.Remove(supplierPart!);
                }
                var deleteError = await PersistAsync(db, ct);
                if (deleteError is not null) return deleteError;
                await tx.CommitAsync(ct);
                return Results.NoContent();
            }

            var allowed = manufacturer
                ? new[] { "part", "manufacturer", "MPN", "description", "link" }
                : new[] { "part", "supplier", "manufacturer_part", "SKU", "description", "link", "active", "primary", "packaging", "pack_quantity" };
            foreach (var key in values.Keys)
            {
                if (allowed.Contains(key, StringComparer.Ordinal)) continue;
                // Pinned React forms may carry empty legacy metadata-only fields. Accept
                // only their empty representation; never persist tags, notes or stock data.
                if (key == "tags" && values[key].ValueKind == JsonValueKind.Array && values[key].GetArrayLength() == 0) continue;
                if (key == "note" && (values[key].ValueKind == JsonValueKind.Null ||
                    values[key].ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(values[key].GetString()))) continue;
                return Error(key, "This field is not supported in Task 15.");
            }

            var creating = id is null;
            if ((creating || HttpMethods.IsPut(http.Request.Method)) && !values.ContainsKey("part"))
                return Error("part", "This field is required.");
            if (manufacturer)
            {
                if ((creating || HttpMethods.IsPut(http.Request.Method)) && !values.ContainsKey("manufacturer"))
                    return Error("manufacturer", "This field is required.");
                if ((creating || HttpMethods.IsPut(http.Request.Method)) && !values.ContainsKey("MPN"))
                    return Error("MPN", "This field is required.");
                var partId = values.TryGetValue("part", out var partValue) ? IdValue(partValue, "part") : manufacturerPart!.PartId;
                var manufacturerId = values.TryGetValue("manufacturer", out var manufacturerValue)
                    ? IdValue(manufacturerValue, "manufacturer") : manufacturerPart?.ManufacturerId;
                if ((creating || values.ContainsKey("manufacturer")) && manufacturerId is null)
                    return Error("manufacturer", "This field may not be null.");
                if (!snapshot.PartsById.TryGetValue(partId, out var part))
                    return Error("part", "Select a visible Part.");
                if (!part.Purchaseable) return Error("part", "Part must be purchaseable.");
                CatalogCompany? company = null;
                if (manufacturerId is long mid)
                {
                    if (!snapshot.CompaniesById.TryGetValue(mid, out company))
                        return Error("manufacturer", "Select a visible manufacturer.");
                    if (!company.IsManufacturer) return Error("manufacturer", "Selected Company is not a manufacturer.");
                }
                var mpn = values.TryGetValue("MPN", out var mpnValue)
                    ? StringValue(mpnValue, "MPN", 100, nullable: false, required: true) : manufacturerPart?.Mpn;
                var description = values.TryGetValue("description", out var descValue)
                    ? StringValue(descValue, "description", 250, nullable: true) : manufacturerPart?.Description;
                var link = values.TryGetValue("link", out var linkValue)
                    ? UrlValue(linkValue, "link", manufacturerPart?.Link) : manufacturerPart?.Link;

                if (manufacturerPart is not null && manufacturerPart.PartId != partId &&
                    await db.CatalogSupplierParts.AnyAsync(x => x.ManufacturerPartId == manufacturerPart.Id, ct))
                    return Error("part", "Cannot change the base Part while Supplier Parts reference this Manufacturer Part.");

                var before = manufacturerPart is null ? null : ManufacturerRow(manufacturerPart, snapshot, access);
                if (creating)
                {
                    manufacturerPart = new CatalogManufacturerPart();
                    db.CatalogManufacturerParts.Add(manufacturerPart);
                }
                manufacturerPart!.PartId = partId;
                manufacturerPart.ManufacturerId = manufacturerId;
                manufacturerPart.Mpn = mpn;
                manufacturerPart.Description = description;
                manufacturerPart.Link = link;
                var saveError = await PersistAsync(db, ct);
                if (saveError is not null) return saveError;
                if (manufacturerPart.Id is <= 0 or > CategoryRules.MaxId)
                    return Error("non_field_errors", "Manufacturer Part identifier is outside the supported range.");
                var savedId = manufacturerPart.Id.ToString(CultureInfo.InvariantCulture);
                if (creating) AddCreatorGrants(db, actor, resource, savedId, access.Collection(resource, "change"), clock);
                db.CatalogAuditEvents.Add(Audit(actor, resource, savedId, creating ? "create" : "update",
                    new { before, after = ManufacturerRow(manufacturerPart, snapshot, access) }, clock));
                var auditError = await PersistAsync(db, ct);
                if (auditError is not null) return auditError;
                if (creating) access = await SourcingAccess.LoadAsync(db, actor, ct);
                var currentSnapshot = await LoadSnapshotAsync(db, access, actor, ct);
                var response = ManufacturerRow(manufacturerPart, currentSnapshot, access);
                await tx.CommitAsync(ct);
                return Results.Json(response, statusCode: creating ? 201 : 200);
            }
            else
            {
                if ((creating || HttpMethods.IsPut(http.Request.Method)) && !values.ContainsKey("supplier"))
                    return Error("supplier", "This field is required.");
                if ((creating || HttpMethods.IsPut(http.Request.Method)) && !values.ContainsKey("SKU"))
                    return Error("SKU", "This field is required.");

                var partId = values.TryGetValue("part", out var partValue) ? IdValue(partValue, "part") : supplierPart!.PartId;
                var supplierId = values.TryGetValue("supplier", out var supplierValue) ? IdValue(supplierValue, "supplier") : supplierPart!.SupplierId;
                var manufacturerPartId = values.TryGetValue("manufacturer_part", out var mpValue)
                    ? NullableId(mpValue, "manufacturer_part") : supplierPart?.ManufacturerPartId;
                if (!snapshot.PartsById.TryGetValue(partId, out var part))
                    return Error("part", "Select a visible Part.");
                if (!part.Purchaseable) return Error("part", "Part must be purchaseable.");
                if (!snapshot.CompaniesById.TryGetValue(supplierId, out var supplier))
                    return Error("supplier", "Select a visible supplier.");
                if (!supplier.IsSupplier) return Error("supplier", "Selected Company is not a supplier.");

                CatalogManufacturerPart? linkedManufacturer = null;
                if (manufacturerPartId is long mpId)
                {
                    if (!snapshot.ManufacturerPartsById.TryGetValue(mpId, out linkedManufacturer))
                        return Error("manufacturer_part", "Select a visible Manufacturer Part.");
                    if (linkedManufacturer.PartId != partId)
                        return Error("manufacturer_part", "Linked Manufacturer Part must reference the same base Part.");
                }

                var sku = values.TryGetValue("SKU", out var skuValue)
                    ? StringValue(skuValue, "SKU", 100, required: true) : supplierPart!.Sku;
                if (string.IsNullOrWhiteSpace(sku)) return Error("SKU", "This field may not be blank.");
                var description = values.TryGetValue("description", out var descValue)
                    ? StringValue(descValue, "description", 250, nullable: true) : supplierPart?.Description;
                var link = values.TryGetValue("link", out var linkValue)
                    ? UrlValue(linkValue, "link", supplierPart?.Link) : supplierPart?.Link;
                var packaging = values.TryGetValue("packaging", out var packagingValue)
                    ? StringValue(packagingValue, "packaging", 50, nullable: true) : supplierPart?.Packaging;
                var rawPack = values.TryGetValue("pack_quantity", out var packValue)
                    ? StringValue(packValue, "pack_quantity", 25, nullable: true) : supplierPart?.PackQuantity ?? "1";
                var pack = PackQuantity(rawPack, part.Units);
                var active = values.TryGetValue("active", out var activeValue)
                    ? BoolValue(activeValue, "active") : supplierPart?.Active ?? true;
                var primary = values.TryGetValue("primary", out var primaryValue)
                    ? BoolValue(primaryValue, "primary") : supplierPart?.Primary ?? false;

                var before = supplierPart is null ? null : SupplierRow(supplierPart, snapshot, access);
                var oldPartId = supplierPart?.PartId;
                var wasPrimary = supplierPart?.Primary ?? false;
                CatalogSupplierPart? oldPartReplacement = null;
                if (oldPartId is long oldId && oldId != partId && wasPrimary)
                    oldPartReplacement = await db.CatalogSupplierParts.Where(x => x.PartId == oldId && x.Id != supplierPart!.Id)
                        .OrderBy(x => x.Id).FirstOrDefaultAsync(ct);

                if (oldPartReplacement is not null && !CanChangeSibling(snapshot, access, oldPartReplacement.Id)) return Forbidden();

                if (creating)
                {
                    supplierPart = new CatalogSupplierPart { Sku = sku };
                    db.CatalogSupplierParts.Add(supplierPart);
                }
                supplierPart!.PartId = partId;
                supplierPart.SupplierId = supplierId;
                supplierPart.ManufacturerPartId = manufacturerPartId;
                supplierPart.Sku = sku;
                supplierPart.Description = description;
                supplierPart.Link = link;
                supplierPart.Packaging = packaging;
                supplierPart.PackQuantity = pack.Raw;
                supplierPart.PackQuantityNative = pack.Native;
                supplierPart.Active = active;

                var otherRows = await db.CatalogSupplierParts.Where(x => x.PartId == partId && x.Id != supplierPart.Id).ToArrayAsync(ct);
                if (!values.ContainsKey("primary") && creating && !otherRows.Any(x => x.Primary)) primary = true;
                if (primary && otherRows.Any(x => x.Primary && !CanChangeSibling(snapshot, access, x.Id))) return Forbidden();
                if (primary)
                    foreach (var other in otherRows.Where(x => x.Primary))
                    {
                        other.Primary = false;
                        db.CatalogAuditEvents.Add(Audit(actor, resource, other.Id.ToString(CultureInfo.InvariantCulture), "primary_transition", new { before = true, after = false, reason = "promotion" }, clock));
                    }

                // Two-phase primary transition: first clear every conflicting slot,
                // then promote the replacement/current row. EF update ordering must
                // never determine whether a filtered unique index violation occurs.
                supplierPart.Primary = false;
                var releaseError = await PersistAsync(db, ct);
                if (releaseError is not null) return releaseError;
                if (supplierPart.Id is <= 0 or > CategoryRules.MaxId)
                    return Error("non_field_errors", "Supplier Part identifier is outside the supported range.");

                if (oldPartReplacement is not null)
                {
                    oldPartReplacement.Primary = true;
                    db.CatalogAuditEvents.Add(Audit(actor, resource, oldPartReplacement.Id.ToString(CultureInfo.InvariantCulture), "primary_transition", new { before = false, after = true, reason = "move" }, clock));
                    var oldPromoteError = await PersistAsync(db, ct);
                    if (oldPromoteError is not null) return oldPromoteError;
                }

                supplierPart.Primary = primary;
                var saveError = await PersistAsync(db, ct);
                if (saveError is not null) return saveError;
                if (supplierPart.Id is <= 0 or > CategoryRules.MaxId)
                    return Error("non_field_errors", "Supplier Part identifier is outside the supported range.");
                var savedId = supplierPart.Id.ToString(CultureInfo.InvariantCulture);
                if (creating) AddCreatorGrants(db, actor, resource, savedId, access.Collection(resource, "change"), clock);
                db.CatalogAuditEvents.Add(Audit(actor, resource, savedId, creating ? "create" : "update",
                    new { before, after = SupplierRow(supplierPart, snapshot, access) }, clock));
                var auditError = await PersistAsync(db, ct);
                if (auditError is not null) return auditError;
                if (creating) access = await SourcingAccess.LoadAsync(db, actor, ct);
                var currentSnapshot = await LoadSnapshotAsync(db, access, actor, ct);
                var response = SupplierRow(supplierPart, currentSnapshot, access);
                await tx.CommitAsync(ct);
                return Results.Json(response, statusCode: creating ? 201 : 200);
            }
        }
        return Conflict("Concurrent authorization change; retry.");
    }

    private static void AddCreatorGrants(MyInvenTreeDbContext db, long actor, string resource,
        string id, bool canChange, TimeProvider clock)
    {
        foreach (var action in canChange ? new[] { "view", "change" } : new[] { "view" })
        {
            db.AuthPermissionGrants.Add(new AuthPermissionGrant
            { AccountId = actor, Resource = resource, ResourceId = id, Action = action });
            db.CatalogAuditEvents.Add(Audit(actor, resource, id, "creator_grant", new { action }, clock, actor));
        }
    }

    private static CatalogAuditEvent Audit(long actor, string resource, string id, string operation,
        object detail, TimeProvider clock, long? recipient = null) => new()
    {
        ActorId = actor, RecipientId = recipient, Resource = resource, ResourceId = id,
        Operation = operation, Detail = JsonSerializer.Serialize(detail), CreatedAtUtc = clock.GetUtcNow()
    };

    private static async Task<IResult?> PersistAsync(MyInvenTreeDbContext db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException postgres &&
            postgres.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return postgres.ConstraintName switch
            {
                "ux_catalog_manufacturer_parts_identity" => Error("MPN", "This Part / manufacturer / MPN combination already exists."),
                "ux_catalog_supplier_parts_identity" => Error("SKU", "This Part / supplier / SKU combination already exists."),
                "ux_catalog_supplier_parts_primary" => Error("primary", "Only one primary Supplier Part is allowed per Part."),
                _ => Error("non_field_errors", "The sourcing change violates a uniqueness constraint.")
            };
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException postgres &&
            postgres.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return Conflict("A linked Part, Company or Manufacturer Part is still referenced.");
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException postgres &&
            postgres.SqlState == PostgresErrorCodes.CheckViolation)
        {
            return Error("non_field_errors", "The sourcing change violates a data integrity constraint.");
        }
        catch (DbUpdateException)
        {
            return Error("non_field_errors", "The sourcing change violates a uniqueness or integrity constraint.");
        }
    }

    private static async Task<IResult> GuardWriteAsync(Func<Task<IResult>> operation)
    {
        try { return await operation(); }
        catch (Validation error) { return Error(error.Field, error.Message); }
    }
}
