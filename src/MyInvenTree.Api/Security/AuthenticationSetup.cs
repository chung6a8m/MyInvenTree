using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using MyInvenTree.Core.Security;
using MyInvenTree.Infrastructure.Persistence;
using MyInvenTree.Infrastructure.Security;

namespace MyInvenTree.Api.Security;

public static class AuthenticationSetup
{
    public const string Scheme = "OpaqueSession";
    public const string LoginLimit = "password-login";
    public const string SessionLimit = "browser-session";
    public const int SessionRequestsPerMinute = 60;

    public static IServiceCollection AddMyInvenTreeAuthentication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentActor, CurrentActor>();
        services.AddScoped<IPermissionEvaluator, PermissionEvaluator>();
        services.AddScoped<IPermissionGrantSource, DatabasePermissionGrantSource>();
        services.AddScoped<OpaqueSessionStore>();
        services.AddSingleton<IPasswordHasher<AuthUser>, PasswordHasher<AuthUser>>();
        services.AddSingleton<PasswordVerifier>();
        services.AddAuthentication(Scheme)
            .AddScheme<AuthenticationSchemeOptions, OpaqueSessionAuthenticationHandler>(Scheme, _ => { });
        services.AddAuthorization(options =>
        {
            // Every mapped endpoint must make an explicit access decision:
            // AllowAnonymous, RequireAuthorization or a resource permission.
            // Preserve the authenticated 404 for requests with no matched endpoint.
            options.FallbackPolicy = new AuthorizationPolicyBuilder(Scheme)
                .RequireAuthenticatedUser()
                .RequireAssertion(context => context.Resource is HttpContext http && http.GetEndpoint() is null)
                .Build();
        });
        services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
        // Per-process/IP defense in depth, not distributed account lockout.
        // Session GET can INSERT an anonymous row even before login, so it also
        // needs a budget. Bound rejected requests before any authentication lookup.
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                AuthTransport.NoStore(context.HttpContext);
                return ValueTask.CompletedTask;
            };
            options.AddPolicy(LoginLimit, context => PerPeerLimit(context, 10));
            options.AddPolicy(SessionLimit, context => PerPeerLimit(context, SessionRequestsPerMinute));
        });
        return services;
    }

    /// <summary>Use the same security pipeline in production and integration hosts.</summary>
    public static WebApplication UseMyInvenTreeSecurity(this WebApplication app)
    {
        app.UseRouting();
        // IP-only endpoint limits run before authentication can query PostgreSQL.
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        app.Use(AuthTransport.ValidateUnsafeRequest);
        return app;
    }

    private static RateLimitPartition<string> PerPeerLimit(HttpContext context, int permitLimit)
    {
        var peer = context.Connection.RemoteIpAddress;
        if (peer?.IsIPv4MappedToIPv6 == true)
            peer = peer.MapToIPv4();
        return RateLimitPartition.GetFixedWindowLimiter(peer?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit, Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0, AutoReplenishment = true
            });
    }

    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder,
        string resource, string action, string? objectRouteKey = null, bool positiveLongObjectId = false)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(policy => policy.RequireAuthenticatedUser()
            .AddRequirements(new PermissionRequirement(resource, action, objectRouteKey, positiveLongObjectId)));
}

// Mark only endpoints that must not resolve a session, even when a cookie
// is present. Routing metadata works for case/trailing-slash variants too.
internal sealed class SkipSessionAuthenticationMetadata { }

internal sealed record PermissionRequirement(string Resource, string Action, string? ObjectRouteKey,
    bool PositiveLongObjectId = false) : IAuthorizationRequirement;

internal sealed class PermissionAuthorizationHandler(IHttpContextAccessor accessor)
    : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var http = accessor.HttpContext;
        if (http is null || context.User.Identity?.IsAuthenticated != true)
            return;
        string? id = null;
        if (requirement.ObjectRouteKey is not null)
        {
            id = Convert.ToString(http.Request.RouteValues[requirement.ObjectRouteKey], CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(id))
                return;
            // Opt in only for endpoints whose handler binds a positive long.
            // Authorize the canonical object, not a different textual alias.
            if (requirement.PositiveLongObjectId)
            {
                if (!long.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numericId) || numericId <= 0)
                    return;
                id = numericId.ToString(CultureInfo.InvariantCulture);
            }
        }
        else if (requirement.PositiveLongObjectId)
            return;
        // Resolve persistence only for a real authenticated permission requirement.
        // Authorization handlers can be constructed for anonymous/liveness endpoints.
        var evaluator = http.RequestServices.GetRequiredService<IPermissionEvaluator>();
        if (await evaluator.IsGrantedAsync(requirement.Resource, requirement.Action, id, http.RequestAborted))
            context.Succeed(requirement);
    }
}

internal sealed class OpaqueSessionAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // Process liveness must not resolve database services, even with stale cookies.
        if (Context.GetEndpoint()?.Metadata.GetMetadata<SkipSessionAuthenticationMetadata>() is not null ||
            !AuthTransport.IsAllowed(Context) ||
            !Request.Cookies.TryGetValue(AuthTransport.SessionCookie, out var token) || token.Length != 64)
            return AuthenticateResult.NoResult();

        var state = await Context.RequestServices.GetRequiredService<OpaqueSessionStore>()
            .ResolveAsync(token, Context.RequestAborted);
        if (state?.AccountId is not long id)
            return AuthenticateResult.NoResult();

        var identity = new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, id.ToString(CultureInfo.InvariantCulture)) }, Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        AuthTransport.NoStore(Context);
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Response.WriteAsJsonAsync(new { detail = "Authentication credentials were not provided." });
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        AuthTransport.NoStore(Context);
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return Response.WriteAsJsonAsync(new { detail = "You do not have permission to perform this action." });
    }
}

internal sealed class PasswordVerifier
{
    private readonly IPasswordHasher<AuthUser> hasher;
    private readonly AuthUser dummy = new()
    {
        Username = "", NormalizedUsername = "", DisplayName = "", Email = "", PasswordHash = ""
    };

    public PasswordVerifier(IPasswordHasher<AuthUser> hasher)
    {
        this.hasher = hasher;
        dummy.PasswordHash = hasher.HashPassword(dummy, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
    }

    public bool IsValid(AuthUser? account, string password)
    {
        var target = account is { IsActive: true } ? account : dummy;
        try
        {
            var result = hasher.VerifyHashedPassword(target, target.PasswordHash, password);
            return account is { IsActive: true } && result != PasswordVerificationResult.Failed;
        }
        catch (FormatException)
        {
            // An invalid stored hash never authenticates.
            return false;
        }
    }
}
