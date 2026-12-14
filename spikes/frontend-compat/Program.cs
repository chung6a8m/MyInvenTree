using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

// Disposable, fixture-backed P0 oracle adapter. Never use as a production host.
var fixtureRoot = Environment.GetEnvironmentVariable("P0_SPIKE_FIXTURES")
    ?? throw new InvalidOperationException("P0_SPIKE_FIXTURES is required");
var password = Environment.GetEnvironmentVariable("P0_SPIKE_PASSWORD");
if (string.IsNullOrEmpty(password) || password.Length < 24)
    throw new InvalidOperationException("A runner-local random P0_SPIKE_PASSWORD is required");
var cases = Directory.EnumerateFiles(fixtureRoot, "*.json", SearchOption.AllDirectories)
    .Select(path => JsonNode.Parse(File.ReadAllText(path))!.AsObject())
    .ToDictionary(node => node["case_id"]!.GetValue<string>(), StringComparer.Ordinal);
const string baseline = "0a803ef22a736a479439a73d4776ed26abb59924";
if (cases.Count != 11 || cases.Values.Any(c => c["upstream"]?["sha"]?.GetValue<string>() != baseline))
    throw new InvalidOperationException("Expected all 11 pinned, reviewed P0 fixtures");

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:8000");
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 65536);
builder.Logging.ClearProviders(); // Never log request bodies, cookies or credentials.
var app = builder.Build();
const string browserOrigin = "http://127.0.0.1:4173";
var sessions = new ConcurrentDictionary<string, SpikeSession>(StringComparer.Ordinal);
var sessionLifetime = TimeSpan.FromMinutes(10);

JsonObject Expected(string id, bool comparison = false) =>
    (comparison ? cases[id]["comparison"]!["expected"]! : cases[id]["expected"]!).AsObject();
JsonNode Body(string id, bool comparison = false) => Expected(id, comparison)["body"]!.DeepClone();
IResult Fixture(HttpContext ctx, string id, bool comparison = false)
{
    var expected = Expected(id, comparison);
    foreach (var name in new[] { "allow", "vary", "cache-control" })
        if (expected["headers"]?[name] is JsonValue value)
            ctx.Response.Headers[name] = value.GetValue<string>();
    return Results.Json(Body(id, comparison), statusCode: expected["status"]!.GetValue<int>());
}
string Token() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
void SetCsrf(HttpContext ctx, bool rotate = false)
{
    if (rotate || !ctx.Request.Cookies.ContainsKey("csrftoken"))
        ctx.Response.Cookies.Append("csrftoken", Token(), new CookieOptions
        {
            Path = "/", HttpOnly = false, SameSite = SameSiteMode.Lax,
            Secure = false, IsEssential = true // HTTP loopback only
        });
}
bool CsrfOk(HttpContext ctx) =>
    ctx.Request.Headers.Origin.ToString() == browserOrigin &&
    ctx.Request.Cookies.TryGetValue("csrftoken", out var token) &&
    token.Length == 64 &&
    CryptographicOperations.FixedTimeEquals(
        System.Text.Encoding.UTF8.GetBytes(token),
        System.Text.Encoding.UTF8.GetBytes(ctx.Request.Headers["X-CSRFToken"].ToString()));
SpikeSession? Actor(HttpContext ctx)
{
    if (!ctx.Request.Cookies.TryGetValue("sessionid", out var id) ||
        !sessions.TryGetValue(id, out var session)) return null;
    if (session.Expires > DateTimeOffset.UtcNow) return session;
    sessions.TryRemove(id, out _);
    return null;
}
void Revoke(HttpContext ctx)
{
    if (ctx.Request.Cookies.TryGetValue("sessionid", out var id))
        sessions.TryRemove(id, out _);
    ctx.Response.Cookies.Delete("sessionid", new CookieOptions
    { Path = "/", HttpOnly = true, SameSite = SameSiteMode.Lax });
}
IResult Denied(int status) => Results.Json(
    new { detail = status == 401 ? "Authentication credentials were not provided." :
        "You do not have permission to perform this action." }, statusCode: status);
IResult CsrfDenied() => Results.Json(new { detail = "CSRF validation failed." }, statusCode: 403);
IResult SessionReply(HttpContext ctx, SpikeSession actor, string id)
{
    ctx.Response.Headers.CacheControl = "no-store, private";
    var body = Body(id);
    var user = body["data"]!["user"]!;
    user["id"] = actor.Admin ? 1 : 2;
    user["display"] = actor.Username;
    user["username"] = actor.Username;
    user["email"] = actor.Username + "@example.invalid";
    var method = body["data"]!["methods"]![0]!;
    method["username"] = actor.Username;
    method["at"] = actor.LoginAt.ToUnixTimeMilliseconds() / 1000.0;
    return Results.Json(body);
}
async Task<JsonObject?> ReadObject(HttpContext ctx)
{
    if (ctx.Request.ContentLength == 0 || ctx.Request.ContentType is null) return null;
    try { return await JsonNode.ParseAsync(ctx.Request.Body, cancellationToken: ctx.RequestAborted) as JsonObject; }
    catch (JsonException) { return null; }
}

app.MapGet("/health/live", () => Results.Ok());
// These are two public, pinned upstream assets, not user media.
if (Environment.GetEnvironmentVariable("P0_SPIKE_STATIC") is string assetRoot)
{
    app.MapGet("/static/img/inventree.png", () => Results.File(Path.Combine(assetRoot, "inventree.png"), "image/png"));
    app.MapGet("/static/img/inventree_splash.jpg", () => Results.File(Path.Combine(assetRoot, "inventree_splash.jpg"), "image/jpeg"));
}
app.MapGet("/api/", (HttpContext ctx) => Fixture(ctx, "auth-bootstrap-01"));
app.MapGet("/api/auth/v1/auth/session", (HttpContext ctx) =>
{
    SetCsrf(ctx);
    var actor = Actor(ctx);
    return actor is null ? Fixture(ctx, "auth-session-anonymous-01") :
        SessionReply(ctx, actor, "auth-session-01");
});
app.MapPost("/api/auth/v1/auth/login", async (HttpContext ctx) =>
{
    if (!CsrfOk(ctx)) return CsrfDenied();
    var input = await ReadObject(ctx);
    var username = input?["username"]?.ToString();
    if (username is not ("p0-admin" or "p0-restricted") ||
        input?["password"]?.ToString() != password)
        return Results.Json(new { status = 400, errors = new[] { new { message = "Invalid credentials" } } }, statusCode: 400);
    Revoke(ctx);
    var now = DateTimeOffset.UtcNow;
    var actor = new SpikeSession(username, username == "p0-admin", now, now + sessionLifetime);
    var id = Token();
    sessions[id] = actor;
    ctx.Response.Cookies.Append("sessionid", id, new CookieOptions
    {
        Path = "/", HttpOnly = true, SameSite = SameSiteMode.Lax,
        Secure = false, IsEssential = true, Expires = actor.Expires
    });
    SetCsrf(ctx, rotate: true);
    return SessionReply(ctx, actor, "auth-login-01");
});
app.MapDelete("/api/auth/v1/auth/session", (HttpContext ctx) =>
{
    if (!CsrfOk(ctx)) return CsrfDenied();
    Revoke(ctx);
    SetCsrf(ctx, rotate: true);
    return Fixture(ctx, "auth-logout-01");
});
app.MapGet("/api/user/me/roles/", (HttpContext ctx) =>
{
    var actor = Actor(ctx);
    if (actor is null) return Denied(401);
    if (actor.Admin) return Fixture(ctx, "auth-roles-01");
    return Results.Json(new { user = 2, username = actor.Username, roles = new { }, permissions = new { },
        is_staff = false, is_superuser = false });
});
app.MapGet("/api/user/me/", (HttpContext ctx) =>
{
    var actor = Actor(ctx);
    if (actor is null) return Denied(401);
    var body = actor.Admin ? Body("auth-roles-01").AsObject() :
        new JsonObject { ["roles"] = new JsonObject(), ["permissions"] = new JsonObject() };
    body["pk"] = actor.Admin ? 1 : 2;
    body["username"] = actor.Username;
    body["email"] = actor.Username + "@example.invalid";
    body["first_name"] = "";
    body["last_name"] = "";
    body["is_staff"] = actor.Admin;
    body["is_superuser"] = actor.Admin;
    body["groups"] = new JsonArray();
    body["profile"] = new JsonObject();
    body["tips"] = new JsonArray();
    return Results.Json(body);
});

// Source-audited auxiliary endpoints: explicit synthetic stubs, NOT captured contracts.
app.MapGet("/api/auth/v1/config", () => Results.Json(new
{
    status = 200, data = new { account = new { login_methods = new[] { "username" } },
        socialaccount = new { providers = Array.Empty<object>() } }
}));
app.MapGet("/auth/", (HttpContext ctx) => Actor(ctx) is null ? Denied(401) : Results.Json(new { }));
foreach (var path in new[] { "/api/settings/global/", "/api/settings/user/", "/api/icons/" })
    app.MapGet(path, (HttpContext ctx) => Actor(ctx) is null ? Denied(401) : Results.Json(Array.Empty<object>()));
app.MapGet("/api/generic/status/", (HttpContext ctx) => Actor(ctx) is null ? Denied(401) : Results.Json(new { }));
app.MapPost("/api/system-internal/observability/end", (HttpContext ctx) =>
    Actor(ctx) is null ? Denied(401) : !CsrfOk(ctx) ? CsrfDenied() : Results.NoContent());

IResult PartOptions(HttpContext ctx, string id)
{
    var actor = Actor(ctx);
    if (actor is null) return Denied(401);
    if (!actor.Admin) return Fixture(ctx, "part-form-permission-01");
    return Fixture(ctx, id);
}
app.MapMethods("/api/part/", ["OPTIONS"], (HttpContext ctx) => PartOptions(ctx, "part-form-options-01"));
app.MapMethods("/api/part/1/", ["OPTIONS"], (HttpContext ctx) => PartOptions(ctx, "part-form-edit-options-01"));
app.MapGet("/api/part/1/", (HttpContext ctx) =>
{
    var actor = Actor(ctx);
    if (actor is null) return Denied(401);
    return actor.Admin ? Results.Json(new { pk = 1, name = "P0 synthetic part", description = "P0 contract capture" }) : Denied(403);
});
app.MapMethods("/api/label/print/", ["OPTIONS"], async (HttpContext ctx) =>
{
    var actor = Actor(ctx);
    if (actor is null) return Denied(401);
    if (!actor.Admin) return Denied(403);
    const string id = "part-form-dependent-01";
    var input = await ReadObject(ctx);
    // Initial (bodyless) form opening uses the first synthetic test machine.
    // Explicit context must match a captured machine; never return arbitrary metadata.
    if (input is null && ctx.Request.ContentType is null) return Fixture(ctx, id, comparison: true);
    var machine = input?["machine"]?.ToString();
    if (machine == cases[id]["comparison"]!["request"]!["body"]!["machine"]!.GetValue<string>())
        return Fixture(ctx, id, comparison: true);
    if (machine == cases[id]["request"]!["body"]!["machine"]!.GetValue<string>())
        return Fixture(ctx, id);
    return Results.Json(new { detail = "Unknown synthetic machine context" }, statusCode: 400);
});
// No Part write, label print, plugin, real users or database. Unmapped API paths remain 404.
app.Run();

sealed record SpikeSession(string Username, bool Admin, DateTimeOffset LoginAt, DateTimeOffset Expires);
