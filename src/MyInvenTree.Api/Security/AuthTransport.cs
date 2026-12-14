using System.Net;
using Microsoft.AspNetCore.Http;
using MyInvenTree.Infrastructure.Security;

namespace MyInvenTree.Api.Security;

internal static class AuthTransport
{
    public const string SessionCookie = "sessionid";
    public const string CsrfCookie = "csrftoken";
    public const string CsrfHeader = "X-CSRFToken";

    // HTTPS is required except for an explicitly enabled local-development loopback.
    // Forwarded headers are not trusted by this component. A reverse proxy deployment
    // must separately configure trusted forwarding and its canonical public origin.
    public static bool IsAllowed(HttpContext context)
    {
        var request = context.Request;
        if (!Uri.TryCreate(request.Scheme + "://" + request.Host.Value, UriKind.Absolute, out var origin))
            return false;
        var configured = context.RequestServices.GetRequiredService<IConfiguration>()["Authentication:PublicOrigin"];
        if (string.IsNullOrEmpty(configured) && (!origin.IsLoopback || !IsLoopbackPeer(context)))
            return false;
        if (!string.IsNullOrEmpty(configured))
        {
            if (!Uri.TryCreate(configured, UriKind.Absolute, out var expected) ||
                expected.AbsolutePath != "/" || !string.IsNullOrEmpty(expected.Query) ||
                !string.IsNullOrEmpty(expected.Fragment) || !string.IsNullOrEmpty(expected.UserInfo) ||
                !SameOrigin(origin, expected))
                return false;
        }
        return request.IsHttps || (request.Scheme == "http" && origin.IsLoopback && IsLoopbackPeer(context) &&
            context.RequestServices.GetRequiredService<IConfiguration>().GetValue<bool>("Authentication:AllowLoopbackHttp"));
    }

    // A loopback Host header alone does not establish that the connection is local.
    // Missing peer addresses fail closed. Do not read untrusted forwarding headers.
    private static bool IsLoopbackPeer(HttpContext context)
    {
        var peer = context.Connection.RemoteIpAddress;
        return peer is not null && IPAddress.IsLoopback(peer.IsIPv4MappedToIPv6 ? peer.MapToIPv4() : peer);
    }

    private static bool SameOrigin(Uri left, Uri right) =>
        left.Scheme == right.Scheme && string.Equals(left.IdnHost, right.IdnHost, StringComparison.OrdinalIgnoreCase)
        && left.Port == right.Port && string.IsNullOrEmpty(right.UserInfo);

    private static bool ValidOrigin(HttpContext context)
    {
        var request = context.Request;
        if (!IsAllowed(context) ||
            !Uri.TryCreate(request.Scheme + "://" + request.Host.Value, UriKind.Absolute, out var target))
            return false;
        if (request.Headers.TryGetValue("Origin", out var origin))
            return origin.Count == 1 && Uri.TryCreate(origin[0], UriKind.Absolute, out var source)
                && source.AbsolutePath == "/" && string.IsNullOrEmpty(source.Query)
                && string.IsNullOrEmpty(source.Fragment) && SameOrigin(target, source);
        return request.Headers.TryGetValue("Referer", out var referer) && referer.Count == 1
            && Uri.TryCreate(referer[0], UriKind.Absolute, out var refUri) && SameOrigin(target, refUri);
    }

    public static string? Session(HttpContext context) => context.Request.Cookies[SessionCookie];
    public static string? Csrf(HttpContext context) => context.Request.Cookies[CsrfCookie];
    public static string? Header(HttpContext context)
    {
        var values = context.Request.Headers[CsrfHeader];
        return values.Count == 1 ? values[0] : null;
    }

    public static void NoStore(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate, private";
        context.Response.Headers.Pragma = "no-cache";
    }

    public static IResult CsrfDenied() =>
        Results.Json(new { detail = "CSRF verification failed." }, statusCode: 403);

    public static async Task ValidateUnsafeRequest(HttpContext context, Func<Task> next)
    {
        if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method) ||
            HttpMethods.IsOptions(context.Request.Method))
        {
            await next();
            return;
        }
        NoStore(context);
        if (!ValidOrigin(context) ||
            !await context.RequestServices.GetRequiredService<OpaqueSessionStore>()
                .ValidateCsrfAsync(Session(context), Csrf(context), Header(context), context.RequestAborted))
        {
            await CsrfDenied().ExecuteAsync(context);
            return;
        }
        await next();
    }

    private static CookieOptions Cookie(HttpContext context, bool httpOnly, DateTimeOffset expiry) => new()
    {
        HttpOnly = httpOnly, Secure = context.Request.IsHttps, SameSite = SameSiteMode.Lax,
        Path = "/", Expires = expiry, IsEssential = true
    };

    public static void WriteCookies(HttpContext context, IssuedSession session)
    {
        context.Response.Cookies.Append(SessionCookie, session.SessionKey, Cookie(context, true, session.State.ExpiresAtUtc));
        WriteCsrf(context, session.CsrfToken, session.State.ExpiresAtUtc);
    }

    public static void WriteCsrf(HttpContext context, string token, DateTimeOffset expiry) =>
        context.Response.Cookies.Append(CsrfCookie, token, Cookie(context, false, expiry));

    public static void ClearCookies(HttpContext context)
    {
        context.Response.Cookies.Delete(SessionCookie, Cookie(context, true, DateTimeOffset.UnixEpoch));
        context.Response.Cookies.Delete(CsrfCookie, Cookie(context, false, DateTimeOffset.UnixEpoch));
    }
}
