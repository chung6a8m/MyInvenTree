using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Core.Security;
using MyInvenTree.Infrastructure.Persistence;
using MyInvenTree.Infrastructure.Security;

namespace MyInvenTree.Api.Security;

public static class AuthEndpoints
{
    private static readonly TimeSpan AnonymousLifetime = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(14);
    private static readonly string[] Roles =
        ["admin", "part_category", "part", "company", "pricing", "bom", "stock_location", "stock",
         "build", "purchase_order", "sales_order", "return_order", "transfer_order"];
    private static readonly string[] Actions = ["view", "add", "change", "delete"];

    public static void MapMyInvenTreeAuthentication(this WebApplication app)
    {
        // Classify individual endpoints. Never inherit AllowAnonymous for a
        // future protected endpoint added under the same route prefix.
        var auth = app.MapGroup("/api/auth/v1");
        auth.MapGet("/config", (HttpContext context) =>
        {
            AuthTransport.NoStore(context);
            return !AuthTransport.IsAllowed(context) ? Results.StatusCode(403) : Results.Json(new
            {
                status = 200,
                data = new
                {
                    account = new
                    {
                        login_methods = new[] { "username" }, is_open_for_signup = false,
                        email_verification_by_code_enabled = false, login_by_code_enabled = false,
                        password_reset_by_code_enabled = false, authentication_method = "username"
                    },
                    socialaccount = new { providers = Array.Empty<object>() },
                    mfa = new { supported_types = Array.Empty<string>(), passkey_login_enabled = false },
                    usersessions = new { track_activity = false }
                }
            });
        }).AllowAnonymous();
        auth.MapGet("/auth/session", GetSessionAsync).AllowAnonymous().RequireRateLimiting(AuthenticationSetup.SessionLimit);
        auth.MapPost("/auth/login", LoginAsync).AllowAnonymous().RequireRateLimiting(AuthenticationSetup.LoginLimit);
        auth.MapDelete("/auth/session", LogoutAsync).AllowAnonymous();
        app.MapGet("/auth/", (HttpContext context, ICurrentActor actor) =>
        {
            AuthTransport.NoStore(context);
            return actor.IsAuthenticated ? Results.Ok() : Results.Text("Unauthorized", statusCode: 401);
        }).AllowAnonymous();
        app.MapGet("/api/user/me/roles/", GetRolesAsync).RequireAuthorization();
        app.MapGet("/api/user/me/", GetMeAsync).RequireAuthorization();
    }

    private static IResult Anonymous() => Results.Json(new
    {
        status = 401, data = new { flows = new[] { new { id = "login" } } },
        meta = new { is_authenticated = false }
    }, statusCode: 401);

    private static IResult Session(AuthUser account, SessionState state) => Results.Json(new
    {
        status = 200,
        data = new
        {
            user = new { id = account.Id, display = account.DisplayName, email = account.Email,
                has_usable_password = !string.IsNullOrEmpty(account.PasswordHash), username = account.Username },
            methods = new[] { new { method = "password",
                at = state.AuthenticatedAtUtc!.Value.ToUnixTimeMilliseconds() / 1000.0, username = account.Username } }
        },
        meta = new { is_authenticated = true }
    });

    private static async Task<IResult> GetSessionAsync(HttpContext context, OpaqueSessionStore store,
        MyInvenTreeDbContext db, CancellationToken ct)
    {
        AuthTransport.NoStore(context);
        if (!AuthTransport.IsAllowed(context))
            return Results.StatusCode(403);
        var key = AuthTransport.Session(context);
        var state = await store.ResolveAsync(key, ct);
        if (state is null)
        {
            AuthTransport.WriteCookies(context, await store.CreateAnonymousAsync(AnonymousLifetime, ct));
            return Anonymous();
        }
        var csrf = AuthTransport.Csrf(context);
        if (!await store.ValidateCsrfAsync(key, csrf, csrf, ct))
        {
            var fresh = await store.RefreshCsrfAsync(key, ct);
            if (fresh is null)
                return Anonymous();
            AuthTransport.WriteCsrf(context, fresh, state.ExpiresAtUtc);
        }
        if (state.AccountId is not long id)
            return Anonymous();
        var account = await db.AuthUsers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.IsActive, ct);
        return account is null ? Anonymous() : Session(account, state);
    }

    private sealed record LoginRequest(string? Username, string? Password);

    private static IResult InvalidLogin() => Results.Json(new
    {
        status = 400,
        errors = new[] { new { message = "The username and/or password you specified are not correct.",
            code = "username_password_mismatch", param = "password" } }
    }, statusCode: 400);

    private static async Task<IResult> LoginAsync(HttpContext context, OpaqueSessionStore store,
        MyInvenTreeDbContext db, PasswordVerifier verifier, CancellationToken ct)
    {
        AuthTransport.NoStore(context);
        if (context.Request.ContentLength is > 16384)
            return Results.StatusCode(413);
        var sizeFeature = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (sizeFeature is { IsReadOnly: false })
            sizeFeature.MaxRequestBodySize = 16384;
        LoginRequest? input;
        try { input = await context.Request.ReadFromJsonAsync<LoginRequest>(cancellationToken: ct); }
        catch (JsonException) { return InvalidLogin(); }
        catch (InvalidOperationException) { return InvalidLogin(); }
        if (input?.Username is not { Length: > 0 and <= 150 } username ||
            input.Password is not { Length: > 0 and <= 1024 } password)
            return InvalidLogin();

        // allauth LoginView rejects login on an authenticated browser session.
        // Do not silently switch the actor shared by other tabs. CSRF/origin
        // validation has already run; the existing session remains intact.
        if (context.User.Identity?.IsAuthenticated == true)
            return Results.Json(new { status = 409 }, statusCode: 409);

        var normalized = username.ToUpperInvariant();
        var account = await db.AuthUsers.AsNoTracking()
            .SingleOrDefaultAsync(x => x.NormalizedUsername == normalized, ct);
        if (!verifier.IsValid(account, password) || account is null)
            return InvalidLogin();

        var issued = await store.RotateToAuthenticatedAsync(AuthTransport.Session(context),
            AuthTransport.Csrf(context), AuthTransport.Header(context), account.Id, SessionLifetime, ct);
        if (issued is null)
            return AuthTransport.CsrfDenied();
        AuthTransport.WriteCookies(context, issued);
        return Session(account, issued.State);
    }

    private static async Task<IResult> LogoutAsync(HttpContext context, OpaqueSessionStore store, CancellationToken ct)
    {
        AuthTransport.NoStore(context);
        if (!await store.RevokeAsync(AuthTransport.Session(context), AuthTransport.Csrf(context), AuthTransport.Header(context), ct))
            return AuthTransport.CsrfDenied();
        AuthTransport.ClearCookies(context);
        return Anonymous();
    }

    private static async Task<AuthUser?> GetAccountAsync(ICurrentActor actor, MyInvenTreeDbContext db, CancellationToken ct)
    {
        if (!actor.IsAuthenticated || !long.TryParse(actor.SubjectId, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return null;
        return await db.AuthUsers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.IsActive, ct);
    }

    private static async Task<(Dictionary<string, string[]?> Roles, Dictionary<string, string[]> Permissions)>
        ProjectGrantsAsync(AuthUser account, IPermissionGrantSource source, CancellationToken ct)
    {
        var grants = await source.GetGrantsAsync(account.Id.ToString(CultureInfo.InvariantCulture), ct);
        var collections = grants.Where(g => g.ResourceId is null && Actions.Contains(g.Action) &&
            !string.IsNullOrWhiteSpace(g.Resource) && g.Resource != "*").ToArray();
        // Only actual collection grants are projected. Do not advertise upstream
        // model permissions or expand superuser/group/object grants into wildcards.
        var permissions = collections.GroupBy(g => g.Resource, StringComparer.Ordinal).ToDictionary(
            g => g.Key, g => g.Select(x => x.Action).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray());
        var roles = Roles.ToDictionary(role => role, role =>
        {
            var resource = role == "part_category" ? "partcategory" : role;
            var actions = Actions.Where(action => collections.Any(g => g.Resource == resource && g.Action == action)).ToArray();
            return actions.Length == 0 ? null : actions;
        });
        return (roles, permissions);
    }

    // The pinned React client treats is_superuser as an unconditional role/model
    // permission and is_staff as access to administrative screens. Neither broad
    // capability exists in Task 7. Do not project stored legacy flags as supported
    // capabilities; authorization and the advertised grants remain explicit.
    private static async Task<IResult> GetRolesAsync(HttpContext context, ICurrentActor actor,
        MyInvenTreeDbContext db, IPermissionGrantSource source, CancellationToken ct)
    {
        AuthTransport.NoStore(context);
        var account = await GetAccountAsync(actor, db, ct);
        if (account is null)
            return Results.Json(new { detail = "Authentication credentials were not provided." }, statusCode: 401);
        var (roles, permissions) = await ProjectGrantsAsync(account, source, ct);
        return Results.Json(new { user = account.Id, username = account.Username, roles, permissions,
            is_staff = false, is_superuser = false });
    }

    private static async Task<IResult> GetMeAsync(HttpContext context, ICurrentActor actor,
        MyInvenTreeDbContext db, IPermissionGrantSource source, CancellationToken ct)
    {
        AuthTransport.NoStore(context);
        var account = await GetAccountAsync(actor, db, ct);
        if (account is null)
            return Results.Json(new { detail = "Authentication credentials were not provided." }, statusCode: 401);
        var (roles, permissions) = await ProjectGrantsAsync(account, source, ct);
        return Results.Json(new
        {
            pk = account.Id, username = account.Username, first_name = "", last_name = "", email = account.Email,
            groups = Array.Empty<object>(), is_staff = false, is_superuser = false,
            is_active = account.IsActive,
            profile = new { language = (string?)null, theme = (string?)null, widgets = (object?)null,
                displayname = account.DisplayName, position = (string?)null, status = (string?)null,
                location = (string?)null, active = account.IsActive, contact = (object?)null,
                type = (string?)null, organisation = (object?)null, primary_group = (object?)null },
            tips = Array.Empty<object>(), roles, permissions
        });
    }
}
