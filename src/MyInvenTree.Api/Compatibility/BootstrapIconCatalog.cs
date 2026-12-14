using System.Text.Json;
using MyInvenTree.Api.Security;

namespace MyInvenTree.Api.Compatibility;

// Actual pinned Tabler catalogue; no fixture replay and no invented font URLs.
// Deployment prepares the assets with scripts/import-task8-icons.sh.
internal static class BootstrapIconCatalog
{
    private static readonly Dictionary<string, string> FontTypes = new(StringComparer.Ordinal)
    {
        ["tabler-icons.woff2"] = "font/woff2",
        ["tabler-icons.woff"] = "font/woff",
        ["tabler-icons.ttf"] = "font/ttf"
    };

    private static string AssetDirectory(IHostEnvironment environment) =>
        Path.Combine(environment.ContentRootPath, "CompatibilityAssets", "tabler-icons");

    public static IResult List(HttpContext context, IHostEnvironment environment)
    {
        AuthTransport.NoStore(context);
        if (!AuthTransport.IsAllowed(context)) return Results.StatusCode(403);
        var directory = AssetDirectory(environment);
        var catalog = Path.Combine(directory, "icons.json");
        try
        {
            if (!File.Exists(catalog) || !File.Exists(Path.Combine(directory, "LICENSE")) ||
                FontTypes.Keys.Any(file => !File.Exists(Path.Combine(directory, file))) ||
                new FileInfo(catalog).Length > 2_000_000)
                return Results.StatusCode(503);
            using var stream = File.OpenRead(catalog);
            using var document = JsonDocument.Parse(stream);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return Results.StatusCode(503);
            context.Response.Headers.Allow = "GET, HEAD";
            if (HttpMethods.IsHead(context.Request.Method))
            {
                context.Response.ContentType = "application/json";
                return Results.Ok();
            }
            return Results.Json(new[]
            {
                new
                {
                    name = "Tabler Icons",
                    prefix = "ti",
                    fonts = new Dictionary<string, string>
                    {
                        ["woff2"] = "/static/tabler-icons/tabler-icons.woff2",
                        ["woff"] = "/static/tabler-icons/tabler-icons.woff",
                        ["truetype"] = "/static/tabler-icons/tabler-icons.ttf"
                    },
                    icons = document.RootElement.Clone()
                }
            });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return Results.StatusCode(503);
        }
    }

    public static IResult Font(HttpContext context, IHostEnvironment environment, string file)
    {
        if (!AuthTransport.IsAllowed(context)) return Results.StatusCode(403);
        if (!FontTypes.TryGetValue(file, out var contentType)) return Results.NotFound();
        var path = Path.Combine(AssetDirectory(environment), file);
        if (!File.Exists(path)) return Results.StatusCode(503);
        context.Response.Headers.CacheControl = "public, max-age=3600";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        if (HttpMethods.IsHead(context.Request.Method))
        {
            context.Response.ContentType = contentType;
            context.Response.ContentLength = new FileInfo(path).Length;
            return Results.Ok();
        }
        return Results.File(path, contentType);
    }
}
