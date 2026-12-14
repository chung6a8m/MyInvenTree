using System.Text.Json;
using System.Text.Json.Nodes;
using MyInvenTree.Api.Security;
using MyInvenTree.Core.Contracts;
using MyInvenTree.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MyInvenTree.Api.Compatibility;

internal static class OptionsEndpoints
{
    private const int MaxBodyBytes = 16384;

    public static void MapMyInvenTreeOptions(this WebApplication app)
    {
        app.MapMethods("/api/part/", new[] { "OPTIONS" }, CollectionAsync)
            .RequirePermission("part", "view");
        app.MapMethods("/api/part/{id:long:min(1)}/", new[] { "OPTIONS" }, DetailOptionsAsync)
            .RequirePermission("part", "view", "id", positiveLongObjectId: true);
        app.MapMethods("/api/part/{id:long:min(1)}/", new[] { "GET", "HEAD" }, DetailAsync)
            .RequirePermission("part", "view", "id", positiveLongObjectId: true);
        app.MapMethods("/api/label/print/", new[] { "OPTIONS" }, LabelOptionsAsync)
            .RequirePermission("label_metadata", "view");
    }

    private static Task<IResult> CollectionAsync(HttpContext context, IOptionsMetadataProvider provider,
        CancellationToken ct) => OptionsAsync(context, provider, OptionsEndpoint.PartCollection, null, ct);

    private static Task<IResult> DetailOptionsAsync(long id, HttpContext context, IOptionsMetadataProvider provider,
        CancellationToken ct) => OptionsAsync(context, provider, OptionsEndpoint.PartDetail, id, ct);

    private static Task<IResult> LabelOptionsAsync(HttpContext context, IOptionsMetadataProvider provider,
        CancellationToken ct) => OptionsAsync(context, provider, OptionsEndpoint.LabelPrintMetadata, null, ct);

    private static async Task<IResult> DetailAsync(long id, HttpContext context, MyInvenTreeDbContext db,
        CancellationToken ct)
    {
        AuthTransport.NoStore(context);
        context.Response.Headers.Vary = "Accept, origin, Accept-Language, Cookie";
        if (!AuthTransport.IsAllowed(context)) return Results.StatusCode(403);
        if (!context.Request.Path.Value!.EndsWith('/'))
            return Results.Json(new { detail = "Not found." }, statusCode: 404);
        var part = await db.CatalogParts.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
        if (part is null) return Results.Json(new { detail = "Not found." }, statusCode: 404);
        context.Response.Headers.Allow = "GET, HEAD, OPTIONS";
        if (HttpMethods.IsHead(context.Request.Method))
        {
            context.Response.ContentType = "application/json";
            return Results.Ok();
        }
        // Only persisted scalar edit values and the baseline default name format.
        // Related entities and aggregates are absent in P1; never fabricate stock.
        return Results.Json(new
        {
            pk = part.Id, name = part.Name, description = part.Description,
            IPN = part.InternalPartNumber, revision = part.Revision, units = part.Units,
            keywords = part.Keywords, link = part.Link, active = part.Active, assembly = part.Assembly,
            component = part.Component, purchaseable = part.Purchaseable, salable = part.Salable,
            testable = part.Testable, trackable = part.Trackable, @virtual = part.Virtual,
            consumable = part.Consumable, is_template = part.IsTemplate, locked = part.Locked,
            default_expiry = part.DefaultExpiry, minimum_stock = part.MinimumStock,
            maximum_stock = part.MaximumStock, creation_date = part.CreationDate,
            full_name = string.Join(" | ", new[] { part.InternalPartNumber, part.Name, part.Revision }
                .Where(value => !string.IsNullOrEmpty(value))),
            category = (long?)null, default_location = (long?)null, responsible = (long?)null,
            revision_of = (long?)null, variant_of = (long?)null
        }, new JsonSerializerOptions());
    }

    private static async Task<IResult> OptionsAsync(HttpContext context,
        IOptionsMetadataProvider provider, OptionsEndpoint endpoint, long? id, CancellationToken ct)
    {
        AuthTransport.NoStore(context);
        context.Response.Headers.Vary = "Accept, origin, Accept-Language, Cookie";
        if (!AuthTransport.IsAllowed(context)) return Results.StatusCode(403);
        if (!context.Request.Path.Value!.EndsWith('/'))
            return Results.Json(new { detail = "Not found." }, statusCode: 404);
        if (context.Request.ContentLength is > MaxBodyBytes) return Results.StatusCode(413);
        // Bound chunked bodies as well as Content-Length. Read only; no persistence mutation.
        var bytes = new byte[MaxBodyBytes + 1];
        int length = 0;
        while (length < bytes.Length)
        {
            var n = await context.Request.Body.ReadAsync(bytes.AsMemory(length), ct);
            if (n == 0) break;
            length += n;
        }
        if (length > MaxBodyBytes) return Results.StatusCode(413);

        JsonElement? values = null;
        if (length > 0)
        {
            if (!context.Request.HasJsonContentType())
                return Results.Json(new { detail = "Unsupported media type." }, statusCode: 415);
            try
            {
                using var doc = JsonDocument.Parse(bytes.AsMemory(0, length),
                    new JsonDocumentOptions { MaxDepth = 32 });
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                    return Results.Json(new { detail = "Expected a JSON object." }, statusCode: 400);
                values = doc.RootElement.Clone();
            }
            catch (JsonException)
            {
                return Results.Json(new { detail = "Invalid JSON." }, statusCode: 400);
            }
        }

        var actions = new JsonObject();
        var label = endpoint == OptionsEndpoint.LabelPrintMetadata;
        var methods = endpoint switch
        {
            OptionsEndpoint.LabelPrintMetadata => new[] { (OptionsAction.Post, "POST") },
            OptionsEndpoint.PartDetail => new[] { (OptionsAction.Get, "GET"), (OptionsAction.Put, "PUT"), (OptionsAction.Delete, "DELETE") },
            _ => new[] { (OptionsAction.Get, "GET"), (OptionsAction.Post, "POST"), (OptionsAction.Put, "PUT") }
        };
        foreach (var (action, method) in methods)
        {
            try
            {
                actions[method] = await provider.GetOptionsAsync(
                    new OptionsMetadataContext(endpoint, action, id, values), ct);
            }
            catch (MetadataContextException error)
            {
                return Results.Json(new Dictionary<string, string[]> { [error.Field] = [error.Message] }, statusCode: 400);
            }
            catch (UnauthorizedAccessException)
            {
                // No descriptor for a denied action. Never infer permission from form data.
            }
            catch (KeyNotFoundException) when (id.HasValue && action == OptionsAction.Put)
            {
                // Pinned metadata omits PUT on missing detail instances.
            }
        }
        if (actions.Count == 0)
            return Results.Json(new { detail = "You do not have permission to perform this action." }, statusCode: 403);
        // Do not claim HTTP methods or parsers that are not implemented.
        context.Response.Headers.Allow = id.HasValue ? "GET, HEAD, OPTIONS" : "OPTIONS";
        var body = new JsonObject
        {
            ["name"] = label ? "Label Print" : id.HasValue ? "Part Detail" : "Part List",
            ["description"] = label ? "API endpoint for printing labels." : id.HasValue ? "API endpoint for detail view of a single Part object."
                : "API endpoint for accessing a list of Part objects, or creating a new Part instance.",
            ["renders"] = new JsonArray("application/json"),
            ["parses"] = new JsonArray("application/json"),
            ["actions"] = actions
        };
        if (!label) body["model"] = "part";
        if (IncludesContext(context.Request))
            body["context"] = new JsonObject();
        return Results.Json(body);
    }

    // Django QueryDict.get uses the final value; pinned str2bool accepts
    // these case-insensitive true spellings (without trimming whitespace).
    internal static bool IncludesContext(HttpRequest request) =>
        request.Query["context"].LastOrDefault()?.ToLowerInvariant() is
            "1" or "y" or "yes" or "t" or "true" or "ok" or "on";
}
