using Microsoft.Extensions.FileProviders;
using MyInvenTree.Api.Security;

namespace MyInvenTree.Api.Compatibility;

internal static class FrontendHosting
{
    // Opt-in operator configuration. No request-controlled filesystem path,
    // network fetch, API response rewriting, or SPA fallback outside /web.
    public static void UseMyInvenTreeFrontend(this WebApplication app)
    {
        var root = app.Configuration["Frontend:Root"];
        var images = app.Configuration["Frontend:ImageRoot"];
        if (string.IsNullOrWhiteSpace(root) && string.IsNullOrWhiteSpace(images))
            return;
        if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(images) ||
            !Path.IsPathFullyQualified(root) || !Path.IsPathFullyQualified(images) ||
            !File.Exists(Path.Combine(root, "index.html")) ||
            !File.Exists(Path.Combine(images, "inventree.png")) ||
            !File.Exists(Path.Combine(images, "inventree_splash.jpg")))
            throw new InvalidOperationException("Configure absolute Frontend:Root and Frontend:ImageRoot paths to built pinned assets.");

        var web = new PhysicalFileProvider(root);
        var img = new PhysicalFileProvider(images);
        app.Lifetime.ApplicationStopped.Register(web.Dispose);
        app.Lifetime.ApplicationStopped.Register(img.Dispose);
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = web,
            RequestPath = "/web",
            OnPrepareResponse = response =>
            {
                if (response.File.Name == "index.html")
                    AuthTransport.NoStore(response.Context);
            }
        });
        app.UseStaticFiles(new StaticFileOptions { FileProvider = img, RequestPath = "/static/img" });
        app.MapFallbackToFile("/web/{*path:nonfile}", "index.html", new StaticFileOptions
        {
            FileProvider = web,
            OnPrepareResponse = response => AuthTransport.NoStore(response.Context)
        }).AllowAnonymous().WithMetadata(new SkipSessionAuthenticationMetadata());
    }
}
