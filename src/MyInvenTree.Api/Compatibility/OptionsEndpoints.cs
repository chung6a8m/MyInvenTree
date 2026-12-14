using System.Text.Json;
using System.Text.Json.Nodes;
using MyInvenTree.Api.Security;
using MyInvenTree.Core.Contracts;

namespace MyInvenTree.Api.Compatibility;

internal static class OptionsEndpoints
{
    private const int MaxBodyBytes = 16384;

    public static void MapMyInvenTreeOptions(this WebApplication app)
    {
        app.MapMethods("/api/part/", new[] { "OPTIONS" }, CollectionAsync)
            .RequirePermission("part", "view");
    }

    private static async Task<IResult> CollectionAsync(HttpContext context,
        IOptionsMetadataProvider provider, CancellationToken ct)
    {
        AuthTransport.NoStore(context);
        if (!AuthTransport.IsAllowed(context)) return Results.StatusCode(403);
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
        foreach (var (action, method) in new[] {
            (OptionsAction.Get, "GET"), (OptionsAction.Post, "POST"), (OptionsAction.Put, "PUT") })
        {
            try
            {
                actions[method] = await provider.GetOptionsAsync(
                    new OptionsMetadataContext(OptionsEndpoint.PartCollection, action, null, values), ct);
            }
            catch (UnauthorizedAccessException)
            {
                // No descriptor for a denied action. Never infer permission from form data.
            }
        }
        if (actions.Count == 0)
            return Results.Json(new { detail = "You do not have permission to perform this action." }, statusCode: 403);
        // No pretend GET/write routes or HTML/form parsers. Only OPTIONS is implemented.
        context.Response.Headers.Allow = "OPTIONS";
        return Results.Json(new
        {
            name = "Part List",
            description = "API endpoint for accessing a list of Part objects, or creating a new Part instance.",
            renders = new[] { "application/json" },
            parses = new[] { "application/json" },
            actions, model = "part"
        });
    }
}
