using System.Data;
using System.Globalization;
using System.Net.Mail;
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
/// Narrow InvenTree-compatible Company adapter. It exposes only the P2 scalar
/// contract and exact-grant authorization; sourcing, contacts, addresses, tags,
/// image, notes and duplicate workflows remain deferred.
/// </summary>
internal static class CompanyEndpoints
{
    private const string Route = "/api/company/";
    private const int MaxBodyBytes = 16384;
    private const int MaxPageSize = 500;
    private static readonly string[] WritableFields =
    [
        "name", "description", "website", "phone", "email", "contact", "link",
        "active", "is_supplier", "is_manufacturer", "is_customer", "is_internal",
        "currency", "tax_id"
    ];

    public static void MapMyInvenTreeCompanies(this WebApplication app)
    {
        app.MapMethods(Route, ["GET", "HEAD", "OPTIONS"], CollectionAsync).RequireAuthorization();
        app.MapMethods(Route + "{id:long:min(1)}/", ["GET", "HEAD", "OPTIONS"], DetailAsync).RequireAuthorization();
        app.MapPost(Route, CreateAsync).RequireAuthorization();
        app.MapMethods(Route + "{id:long:min(1)}/", ["PUT", "PATCH", "DELETE"], ChangeAsync).RequireAuthorization();
    }

    private static IResult Error(string field, string message) =>
        Results.Json(new Dictionary<string, string[]> { [field] = [message] }, statusCode: 400);
    private static IResult Unauthorized() =>
        Results.Json(new { detail = "Authentication credentials were not provided." }, statusCode: 401);
    private static IResult Forbidden() =>
        Results.Json(new { detail = "You do not have permission to perform this action." }, statusCode: 403);
    private static IResult Missing() => Results.Json(new { detail = "Not found." }, statusCode: 404);
    private static long? Actor(ICurrentActor actor) =>
        actor.IsAuthenticated && long.TryParse(actor.SubjectId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) &&
        CategoryRules.IsValidId(id) ? id : null;
    private static void Headers(HttpContext http)
    {
        AuthTransport.NoStore(http);
        http.Response.Headers.Vary = "Accept, origin, Accept-Language, Cookie";
    }
    private static bool HasSlash(HttpContext http) => http.Request.Path.Value?.EndsWith('/') == true;
    private static bool Truth(string? value) => value?.ToLowerInvariant() is "true" or "1" or "yes" or "y" or "on" or "t" or "ok";
    private static bool TryBool(string? value, out bool flag)
    {
        flag = Truth(value);
        return flag || value?.ToLowerInvariant() is "false" or "0" or "no" or "n" or "off" or "f";
    }

    private static Task<IResult> CollectionAsync(HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor,
        OpaqueSessionStore sessions, CancellationToken ct) => ReadAsync(http, db, actor, sessions, null, ct);
    private static Task<IResult> DetailAsync(long id, HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor,
        OpaqueSessionStore sessions, CancellationToken ct) => ReadAsync(http, db, actor, sessions, id, ct);

    private static async Task<IResult> ReadAsync(HttpContext http, MyInvenTreeDbContext db, ICurrentActor current,
        OpaqueSessionStore sessions, long? id, CancellationToken ct)
    {
        Headers(http);
        if (!HasSlash(http) || (id.HasValue && !CategoryRules.IsValidId(id.Value))) return Missing();
        if (Actor(current) is not long actor || !AuthTransport.IsAllowed(http)) return Unauthorized();

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if ((await sessions.ResolveAsync(AuthTransport.Session(http), ct))?.AccountId != actor) return Unauthorized();
        var access = await CompanyAccess.LoadAsync(db, actor, ct);
        if (!access.Collection("view")) return Forbidden();

        var visibleIds = access.Ids("view");
        var rows = db.CatalogCompanies.AsNoTracking().Where(c => visibleIds.Contains(c.Id));
        CatalogCompany? company = null;
        if (id is long pk)
        {
            company = await rows.SingleOrDefaultAsync(c => c.Id == pk, ct);
            if (company is null) return Missing();
        }

        var allowedMethods = new List<string> { "GET", "HEAD", "OPTIONS" };
        if (id is null && access.Collection("add")) allowedMethods.Add("POST");
        if (id is long changeId && access.Object("change", changeId))
        {
            allowedMethods.Add("PUT");
            allowedMethods.Add("PATCH");
        }
        if (id is long deleteId && access.Object("delete", deleteId)) allowedMethods.Add("DELETE");
        http.Response.Headers.Allow = string.Join(", ", allowedMethods);

        IResult result;
        if (HttpMethods.IsOptions(http.Request.Method))
            result = Metadata(http, access, id);
        else if (id.HasValue)
            result = HttpMethods.IsHead(http.Request.Method) ? Head(http) : Results.Json(Row(company!));
        else if (HttpMethods.IsHead(http.Request.Method))
            result = Head(http);
        else
            result = await QueryAsync(http, rows, ct);

        await tx.CommitAsync(ct);
        return result;
    }

    private static IResult Head(HttpContext http)
    {
        http.Response.ContentType = "application/json";
        return Results.Ok();
    }

    private static async Task<IResult> QueryAsync(HttpContext http, IQueryable<CatalogCompany> source, CancellationToken ct)
    {
        var q = http.Request.Query;
        string? Value(string key) => q[key].LastOrDefault();
        var rows = source;

        if (Value("name") is { Length: > 0 } name)
            rows = rows.Where(c => c.Name == name);

        foreach (var field in new[] { "active", "is_supplier", "is_manufacturer", "is_customer", "is_internal" })
        {
            if (Value(field) is not { Length: > 0 } raw) continue;
            if (!TryBool(raw, out var flag)) return Error(field, "Must be a valid boolean.");
            rows = field switch
            {
                "active" => rows.Where(c => c.Active == flag),
                "is_supplier" => rows.Where(c => c.IsSupplier == flag),
                "is_manufacturer" => rows.Where(c => c.IsManufacturer == flag),
                "is_customer" => rows.Where(c => c.IsCustomer == flag),
                "is_internal" => rows.Where(c => c.IsInternal == flag),
                _ => rows
            };
        }

        var search = Value("search");
        if (!string.IsNullOrWhiteSpace(search))
        {
            var terms = search.Split([' ', ',', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(term => term.ToLowerInvariant()).ToArray();
            foreach (var term in terms)
                rows = rows.Where(c => c.Name.ToLower().Contains(term) ||
                    c.Description.ToLower().Contains(term) || c.Website.ToLower().Contains(term) ||
                    c.TaxId.ToLower().Contains(term));
        }

        var ordering = (Value("ordering") ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(x => x.TrimStart('-') is "name" or "active").ToArray();
        IOrderedQueryable<CatalogCompany>? ordered = null;
        foreach (var order in ordering)
        {
            var descending = order.StartsWith('-');
            var field = order.TrimStart('-');
            ordered = (ordered, field, descending) switch
            {
                (null, "name", false) => rows.OrderBy(c => c.Name),
                (null, "name", true) => rows.OrderByDescending(c => c.Name),
                (null, "active", false) => rows.OrderBy(c => c.Active),
                (null, "active", true) => rows.OrderByDescending(c => c.Active),
                (_, "name", false) => ordered!.ThenBy(c => c.Name),
                (_, "name", true) => ordered!.ThenByDescending(c => c.Name),
                (_, "active", false) => ordered!.ThenBy(c => c.Active),
                (_, "active", true) => ordered!.ThenByDescending(c => c.Active),
                _ => ordered
            };
        }
        ordered ??= rows.OrderBy(c => c.Name);
        var all = await ordered.ThenBy(c => c.Id).ToArrayAsync(ct);

        if (Value("limit") is not { Length: > 0 } rawLimit)
        {
            if (Value("offset") is { Length: > 0 }) return Error("offset", "Offset requires a page size.");
            return Results.Json(all.Select(Row).ToArray());
        }
        if (!int.TryParse(rawLimit, NumberStyles.None, CultureInfo.InvariantCulture, out var limit) ||
            limit < 1 || limit > MaxPageSize)
            return Error("limit", "Page size must be between 1 and 500.");
        var offset = 0;
        if (Value("offset") is { Length: > 0 } rawOffset &&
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
            results = all.Skip(offset).Take(limit).Select(Row).ToArray()
        });
    }

    private static Dictionary<string, object?> Row(CatalogCompany c) => new()
    {
        ["pk"] = c.Id, ["name"] = c.Name, ["description"] = c.Description,
        ["website"] = c.Website, ["phone"] = c.Phone, ["email"] = c.Email,
        ["contact"] = c.Contact, ["link"] = c.Link, ["active"] = c.Active,
        ["is_supplier"] = c.IsSupplier, ["is_manufacturer"] = c.IsManufacturer,
        ["is_customer"] = c.IsCustomer, ["is_internal"] = c.IsInternal,
        ["currency"] = c.Currency, ["tax_id"] = c.TaxId
    };

    private static Dictionary<string, object?> Field(string type, string label, bool required = false,
        bool readOnly = false, bool allowNull = false) => new()
    { ["type"] = type, ["label"] = label, ["required"] = required, ["read_only"] = readOnly, ["allow_null"] = allowNull };

    private static Dictionary<string, object?> Text(string label, int max, bool required = false,
        bool nullable = false, string type = "string")
    {
        var field = Field(type, label, required, allowNull: nullable);
        field["allow_blank"] = !required;
        field["max_length"] = max;
        return field;
    }

    private static Dictionary<string, object?> Fields()
    {
        var fields = new Dictionary<string, object?>
        {
            ["pk"] = Field("integer", "ID", readOnly: true),
            ["name"] = Text("Name", 100, true),
            ["description"] = Text("Description", 500),
            ["website"] = Text("Website", 2000, type: "url"),
            ["link"] = Text("Link", 2000, type: "url"),
            ["phone"] = Text("Phone", 50),
            ["email"] = Text("Email", 254, nullable: true, type: "email"),
            ["contact"] = Text("Contact", 100),
            ["tax_id"] = Text("Tax ID", 50),
            ["currency"] = CurrencyField(),
            ["active"] = new Dictionary<string, object?>(Field("boolean", "Active")) { ["default"] = true },
            ["is_supplier"] = new Dictionary<string, object?>(Field("boolean", "Supplier")) { ["default"] = true },
            ["is_manufacturer"] = new Dictionary<string, object?>(Field("boolean", "Manufacturer")) { ["default"] = false },
            ["is_customer"] = new Dictionary<string, object?>(Field("boolean", "Customer")) { ["default"] = false },
            ["is_internal"] = new Dictionary<string, object?>(Field("boolean", "Internal")) { ["default"] = false }
        };
        return fields;
    }

    private static Dictionary<string, object?> CurrencyField()
    {
        var field = new Dictionary<string, object?>(Field("choice", "Currency", true))
        {
            ["allow_blank"] = false, ["max_length"] = 3, ["default"] = "USD",
            ["choices"] = CompatibilityCurrencyCatalog.DefaultChoices.Select(c =>
                new { value = c.Code, display_name = c.Code + " - " + c.Name }).ToArray()
        };
        return field;
    }

    private static IResult Metadata(HttpContext http, CompanyAccess access, long? id)
    {
        var actions = new Dictionary<string, object?> { ["GET"] = Fields() };
        if (id is null && access.Collection("add")) actions["POST"] = Fields();
        if (id is long pk && access.Object("change", pk)) actions["PUT"] = Fields();
        if (id is long deleteId && access.Object("delete", deleteId)) actions["DELETE"] = new Dictionary<string, object?>();
        var metadata = new Dictionary<string, object?>
        {
            ["name"] = id.HasValue ? "Company Detail" : "Company List",
            ["description"] = id.HasValue ? "API endpoint for detail view of a single Company object." :
                "API endpoint for accessing a list of Company objects, or creating a new Company instance.",
            ["model"] = "company", ["renders"] = new[] { "application/json" },
            ["parses"] = new[] { "application/json" }, ["actions"] = actions
        };
        if (OptionsEndpoints.IncludesContext(http.Request)) metadata["context"] = new { };
        return Results.Json(metadata);
    }

    private sealed class Validation(string field, string message) : Exception(message)
    {
        public string Field { get; } = field;
    }
    private static IResult Invalid(string field, string message) => throw new Validation(field, message);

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
        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in doc.RootElement.EnumerateObject())
            if (!values.TryAdd(property.Name, property.Value.Clone())) Invalid("non_field_errors", "Duplicate field.");
        return values;
    }

    private static bool Bool(JsonElement value, string field)
    {
        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False) return value.GetBoolean();
        if (value.ValueKind == JsonValueKind.String && TryBool(value.GetString(), out var flag)) return flag;
        throw new Validation(field, "Must be a valid boolean.");
    }

    private static string StringValue(JsonElement value, string field, int max, bool nullable = false)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            if (nullable) return null!;
            throw new Validation(field, "This field may not be null.");
        }
        if (value.ValueKind != JsonValueKind.String) throw new Validation(field, "Not a valid string.");
        var text = value.GetString()!.Trim();
        if (text.Contains('\0') || !CategoryRules.Fits(text, max))
            throw new Validation(field, $"Ensure this field has no more than {max} characters.");
        if (field == "name" && string.IsNullOrWhiteSpace(text))
            throw new Validation(field, "This field may not be blank.");
        if (field == "email" && text.Length > 0 && (!MailAddress.TryCreate(text, out var address) ||
            !string.Equals(address!.Address, text, StringComparison.OrdinalIgnoreCase)))
            throw new Validation(field, "Enter a valid email address.");
        if (field is "website" or "link" && text.Length > 0 &&
            (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")))
            throw new Validation(field, "Enter a valid URL.");
        return text;
    }

    private static string Currency(JsonElement value)
    {
        var currency = StringValue(value, "currency", 3);
        if (!CompatibilityCurrencyCatalog.DefaultChoices.Any(c => c.Code == currency))
            throw new Validation("currency", "Select a valid choice.");
        return currency;
    }

    private static bool Flag(Dictionary<string, JsonElement> values, string field, bool current, bool fallback) =>
        values.TryGetValue(field, out var value) ? Bool(value, field) : current || fallback;

    private static async Task<IResult> WriteAsync(HttpContext http, MyInvenTreeDbContext db, ICurrentActor current,
        OpaqueSessionStore sessions, TimeProvider clock, long? id, CancellationToken ct)
    {
        Headers(http);
        if (!HasSlash(http) || (id.HasValue && !CategoryRules.IsValidId(id.Value))) return Missing();
        if (Actor(current) is not long actor || !AuthTransport.IsAllowed(http)) return Unauthorized();
        var deleting = HttpMethods.IsDelete(http.Request.Method);

        Dictionary<string, JsonElement>? parsed = null;
        IResult? inputError = null;
        try { parsed = await Input(http.Request, ct); }
        catch (Validation error) { inputError = Error(error.Field, error.Message); }
        catch (JsonException) { inputError = Error("non_field_errors", "Invalid JSON."); }

        var resourceId = id.HasValue ? CompanyAccess.WireId(id.Value) : "";
        for (var attempt = 0; attempt < 4; attempt++)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var recipients = deleting
                ? await db.AuthPermissionGrants.AsNoTracking()
                    .Where(g => g.Resource == CompanyAccess.Resource && g.ResourceId == resourceId)
                    .Select(g => g.AccountId).Distinct().ToArrayAsync(ct)
                : Array.Empty<long>();
            var accountIds = recipients.Append(actor).Distinct().ToArray();
            var lockedAccounts = await CatalogWriteLocks.LockAccountsAsync(db, accountIds, ct);
            if (!lockedAccounts.Contains(actor)) return Unauthorized();
            if (await sessions.LockAuthenticatedAsync(AuthTransport.Session(http), actor, ct) is null) return Unauthorized();
            if (!await sessions.ValidateCsrfAsync(AuthTransport.Session(http), AuthTransport.Csrf(http), AuthTransport.Header(http), ct))
                return AuthTransport.CsrfDenied();
            await CatalogWriteLocks.LockGrantsAsync(db, lockedAccounts, ct);
            var access = await CompanyAccess.LoadAsync(db, actor, ct);
            if (!access.Collection("view")) return Forbidden();
            if (id is null && !access.Collection("add")) return Forbidden();

            await CatalogWriteLocks.LockCompaniesAsync(db, ct);
            if (deleting && await db.AuthPermissionGrants.AsNoTracking().AnyAsync(g =>
                g.Resource == CompanyAccess.Resource && g.ResourceId == resourceId && !lockedAccounts.Contains(g.AccountId), ct))
            {
                await tx.RollbackAsync(ct);
                db.ChangeTracker.Clear();
                continue;
            }

            CatalogCompany? company = null;
            if (id is long pk)
            {
                company = await db.CatalogCompanies.SingleOrDefaultAsync(c => c.Id == pk, ct);
                if (company is null || !access.Object("view", pk)) return Missing();
                if (!access.Object(deleting ? "delete" : "change", pk)) return Forbidden();
            }
            if (inputError is not null) return inputError;
            var values = parsed!;
            if (deleting)
            {
                if (values.Count != 0) return Error("non_field_errors", "DELETE does not accept a request body.");
                var grants = await db.AuthPermissionGrants.Where(g =>
                    g.Resource == CompanyAccess.Resource && g.ResourceId == resourceId).ToArrayAsync(ct);
                db.AuthPermissionGrants.RemoveRange(grants);
                foreach (var grant in grants)
                    db.CatalogAuditEvents.Add(Audit(actor, resourceId, "revoke_on_delete",
                        new { action = grant.Action }, clock, grant.AccountId));
                db.CatalogCompanies.Remove(company!);
                db.CatalogAuditEvents.Add(Audit(actor, resourceId, "delete", Row(company!), clock));
                var deleteError = await PersistAsync(db, ct);
                if (deleteError is not null) return deleteError;
                await tx.CommitAsync(ct);
                return Results.NoContent();
            }

            foreach (var key in values.Keys)
                if (!WritableFields.Contains(key, StringComparer.Ordinal))
                    return Error(key, "This field is not supported in Task 14.");

            var creating = company is null;
            if ((creating || HttpMethods.IsPut(http.Request.Method)) && !values.ContainsKey("name"))
                return Error("name", "This field is required.");
            if (HttpMethods.IsPut(http.Request.Method) && !values.ContainsKey("currency"))
                return Error("currency", "This field is required.");

            var name = values.TryGetValue("name", out var nameValue)
                ? StringValue(nameValue, "name", 100) : company?.Name ?? "";
            if (string.IsNullOrWhiteSpace(name)) return Error("name", "This field may not be blank.");
            var description = values.TryGetValue("description", out var descriptionValue)
                ? StringValue(descriptionValue, "description", 500) : company?.Description ?? "";
            var website = values.TryGetValue("website", out var websiteValue)
                ? StringValue(websiteValue, "website", 2000) : company?.Website ?? "";
            var link = values.TryGetValue("link", out var linkValue)
                ? StringValue(linkValue, "link", 2000) : company?.Link ?? "";
            var phone = values.TryGetValue("phone", out var phoneValue)
                ? StringValue(phoneValue, "phone", 50) : company?.Phone ?? "";
            var email = values.TryGetValue("email", out var emailValue)
                ? StringValue(emailValue, "email", 254, nullable: true) : company is null ? "" : company.Email;
            var contact = values.TryGetValue("contact", out var contactValue)
                ? StringValue(contactValue, "contact", 100) : company?.Contact ?? "";
            var taxId = values.TryGetValue("tax_id", out var taxValue)
                ? StringValue(taxValue, "tax_id", 50) : company?.TaxId ?? "";
            var currency = values.TryGetValue("currency", out var currencyValue)
                ? Currency(currencyValue) : company?.Currency ?? "USD";

            var before = company is null ? null : Row(company);
            if (creating)
            {
                company = new CatalogCompany { Name = name };
                db.CatalogCompanies.Add(company);
            }
            company!.Name = name;
            company.Description = description;
            company.Website = website;
            company.Link = link;
            company.Phone = phone;
            company.Email = email;
            company.Contact = contact;
            company.TaxId = taxId;
            company.Currency = currency;
            company.Active = Flag(values, "active", company.Active, creating);
            var nextIsSupplier = Flag(values, "is_supplier", company.IsSupplier, creating);
            var nextIsManufacturer = Flag(values, "is_manufacturer", company.IsManufacturer, false);
            // Role flags are FK eligibility for Task 15. The Company advisory lock
            // serializes this check with sourcing writes, preventing a role-removal race.
            if (!creating && company.IsSupplier && !nextIsSupplier &&
                await db.CatalogSupplierParts.AnyAsync(x => x.SupplierId == company.Id, ct))
                return Error("is_supplier", "Cannot remove the supplier role while Supplier Parts reference this Company.");
            if (!creating && company.IsManufacturer && !nextIsManufacturer &&
                await db.CatalogManufacturerParts.AnyAsync(x => x.ManufacturerId == company.Id, ct))
                return Error("is_manufacturer", "Cannot remove the manufacturer role while Manufacturer Parts reference this Company.");
            company.IsSupplier = nextIsSupplier;
            company.IsManufacturer = nextIsManufacturer;
            company.IsCustomer = Flag(values, "is_customer", company.IsCustomer, false);
            company.IsInternal = Flag(values, "is_internal", company.IsInternal, false);

            var createOrUpdateError = await PersistAsync(db, ct);
            if (createOrUpdateError is not null) return createOrUpdateError;
            if (company.Id is <= 0 or > CategoryRules.MaxId)
                return Error("non_field_errors", "Company identifier is outside the supported range.");
            var savedId = CompanyAccess.WireId(company.Id);
            if (creating)
            {
                foreach (var action in access.Collection("change") ? new[] { "view", "change" } : new[] { "view" })
                {
                    db.AuthPermissionGrants.Add(new AuthPermissionGrant
                    { AccountId = actor, Resource = CompanyAccess.Resource, ResourceId = savedId, Action = action });
                    db.CatalogAuditEvents.Add(Audit(actor, savedId, "creator_grant", new { action }, clock, actor));
                }
            }
            db.CatalogAuditEvents.Add(Audit(actor, savedId, creating ? "create" : "update",
                new { before, after = Row(company) }, clock));
            var grantOrAuditError = await PersistAsync(db, ct);
            if (grantOrAuditError is not null) return grantOrAuditError;
            await tx.CommitAsync(ct);
            return Results.Json(Row(company), statusCode: creating ? 201 : 200);
        }
        return Results.Json(new { detail = "Concurrent authorization change; retry." }, statusCode: 409);
    }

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
            return postgres.ConstraintName == "ux_catalog_companies_name_email"
                ? Error("non_field_errors", "Company with this name and email already exists.")
                : Error("non_field_errors", "The Company change violates a data integrity constraint.");
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException postgres &&
            postgres.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return Results.Json(new { detail = "The Company is still referenced and cannot be deleted." }, statusCode: 409);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException postgres &&
            postgres.SqlState == PostgresErrorCodes.CheckViolation)
        {
            return Error("non_field_errors", "The Company change violates a data integrity constraint.");
        }
        catch (DbUpdateException)
        {
            return Error("non_field_errors", "The Company change violates a uniqueness or integrity constraint.");
        }
    }

    private static CatalogAuditEvent Audit(long actor, string id, string operation, object detail,
        TimeProvider clock, long? recipient = null) =>
        new()
        {
            ActorId = actor, RecipientId = recipient, Resource = CompanyAccess.Resource,
            ResourceId = id, Operation = operation, Detail = JsonSerializer.Serialize(detail),
            CreatedAtUtc = clock.GetUtcNow()
        };

    private static async Task<IResult> GuardWriteAsync(Func<Task<IResult>> operation)
    {
        try { return await operation(); }
        catch (Validation error) { return Error(error.Field, error.Message); }
    }

    private static Task<IResult> CreateAsync(HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor,
        OpaqueSessionStore sessions, TimeProvider clock, CancellationToken ct) =>
        GuardWriteAsync(() => WriteAsync(http, db, actor, sessions, clock, null, ct));
    private static Task<IResult> ChangeAsync(long id, HttpContext http, MyInvenTreeDbContext db, ICurrentActor actor,
        OpaqueSessionStore sessions, TimeProvider clock, CancellationToken ct) =>
        GuardWriteAsync(() => WriteAsync(http, db, actor, sessions, clock, id, ct));
}
