using System.Text.Json.Nodes;
using MyInvenTree.Api.Security;

namespace MyInvenTree.Api.Compatibility;

public static class BootstrapEndpoints
{
    // Client protocol baseline, not a claim that all upstream APIs are implemented.
    public const int ClientApiVersion = 570;

    public static void MapMyInvenTreeBootstrap(this WebApplication app)
    {
        app.MapMethods("/api/", new[] { "GET", "HEAD", "OPTIONS" }, ServerInfo)
            .AllowAnonymous()
            // This is a public projection even if a stale session cookie is present.
            // Do not resolve the database or disclose privileged diagnostics here.
            .WithMetadata(new SkipSessionAuthenticationMetadata());
        app.MapGet("/api/settings/global/", BootstrapSettings.GlobalSettings).RequireAuthorization();
        app.MapGet("/api/settings/user/", BootstrapSettings.UserSettings).RequireAuthorization();
        app.MapGet("/api/generic/status/", BootstrapStatusCatalog.Get).RequireAuthorization();
        app.MapMethods("/api/icons/", new[] { "GET", "HEAD" }, BootstrapIconCatalog.List)
            .AllowAnonymous().WithMetadata(new SkipSessionAuthenticationMetadata());
        app.MapMethods("/static/tabler-icons/{file}", new[] { "GET", "HEAD" }, BootstrapIconCatalog.Font)
            .AllowAnonymous().WithMetadata(new SkipSessionAuthenticationMetadata());
        // Pinned ObservabilityEnd acknowledges calls without creating a trace
        // when TRACING_ENABLED is false. Task 7 still validates Origin/CSRF.
        app.MapPost("/api/system-internal/observability/end", TraceEnd).AllowAnonymous();
    }

    private static async Task<IResult> TraceEnd(HttpContext context, CancellationToken ct)
    {
        AuthTransport.NoStore(context);
        const int maxBodyBytes = 16384;
        if (context.Request.ContentLength is > maxBodyBytes) return Results.StatusCode(413);
        // Also enforce the cap for chunked/unknown-length requests. Discard
        // bounded bytes without parsing, recording or retaining trace data.
        var buffer = new byte[4096];
        var remaining = maxBodyBytes;
        while (true)
        {
            var read = await context.Request.Body.ReadAsync(
                buffer.AsMemory(0, Math.Min(buffer.Length, remaining + 1)), ct);
            if (read == 0) break;
            if (read > remaining) return Results.StatusCode(413);
            remaining -= read;
        }
        // Tracing is not enabled in P1. Match the pinned disabled-tracing
        // branch; no request data is logged, no trace or durable work is created.
        return Results.Json(new { status = "ok" });
    }

    private static IResult ServerInfo(HttpContext context, IConfiguration configuration, IHostEnvironment environment)
    {
        AuthTransport.NoStore(context);
        context.Response.Headers.Vary = "Accept, origin, Accept-Language, Cookie";
        if (!AuthTransport.IsAllowed(context))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        context.Response.Headers.Allow = "GET, HEAD, OPTIONS";
        if (HttpMethods.IsOptions(context.Request.Method))
        {
            // Root is a public APIView, not a serializer-backed form. The
            // captured root metadata has no actions/model and is actor-independent.
            var metadata = new JsonObject
            {
                ["name"] = "Info",
                ["description"] = "JSON endpoint for InvenTree server information.\n\nUse to confirm that the server is running, etc.",
                ["renders"] = new JsonArray("application/json"),
                ["parses"] = new JsonArray("application/json")
            };
            if (OptionsEndpoints.IncludesContext(context.Request))
                metadata["context"] = new JsonObject();
            return Results.Json(metadata);
        }
        if (HttpMethods.IsHead(context.Request.Method))
        {
            context.Response.ContentType = "application/json";
            return Results.Ok();
        }
        var instance = configuration["Bootstrap:InstanceName"];
        var version = typeof(BootstrapEndpoints).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        // Explicit allowlist: no generic configuration enumeration, connection
        // string, host/environment variables, settings store or user identity.
        // Only supported capabilities may be enabled. These flags deliberately
        // differ from the isolated Django capture when a feature is absent.
        return Results.Json(new
        {
            server = "MyInvenTree",
            id = (string?)null,
            version,
            instance = string.IsNullOrWhiteSpace(instance) ? "MyInvenTree" : instance,
            apiVersion = ClientApiVersion,
            worker_running = false,
            worker_count = 0,
            worker_pending_tasks = 0,
            plugins_enabled = false,
            plugins_install_disabled = true,
            email_configured = false,
            debug_mode = environment.IsDevelopment(),
            docker_mode = false,
            default_locale = "en-us",
            customize = new
            {
                // Pinned paths; the actual React/static asset hosting is Task 9.
                logo = "/static/img/inventree.png",
                splash = "/static/img/inventree_splash.jpg",
                login_message = (string?)null,
                navbar_message = (string?)null,
                disable_theme_storage = false
            },
            active_plugins = false,
            system_health = (bool?)null,
            database = (string?)null,
            platform = (string?)null,
            installer = (string?)null,
            target = (string?)null,
            django_admin = (string?)null,
            settings = new
            {
                sso_enabled = false,
                sso_registration = false,
                registration_enabled = false,
                password_forgotten_enabled = false
            },
            system_state = new { cors_allow_all = false }
        });
    }
}
