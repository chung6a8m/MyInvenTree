using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Infrastructure.Persistence;

namespace MyInvenTree.Infrastructure.Security;

public sealed record SessionState(long? AccountId, DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc, DateTimeOffset? AuthenticatedAtUtc);

// Secret-bearing values are for transport to cookies only. Not a response DTO.
public sealed class IssuedSession
{
    [JsonIgnore]
    public required string SessionKey { get; init; }
    [JsonIgnore]
    public required string CsrfToken { get; init; }
    public required SessionState State { get; init; }
}

/// <summary>
/// Server-side opaque sessions. The HTTP adapter must separately validate origin,
/// authenticate passwords and choose lifetime from reviewed policy. No endpoint is
/// registered by this class. A context belongs to a single request, not a singleton.
/// </summary>
public sealed class OpaqueSessionStore(MyInvenTreeDbContext db, TimeProvider clock)
{
    private static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    private static string? Digest(string? token)
    {
        if (token is null || token.Length != 64 ||
            token.Any(ch => !(ch is >= '0' and <= '9' or >= 'a' and <= 'f')))
            return null;
        return Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token))).ToLowerInvariant();
    }

    private static string? MatchedCsrfDigest(string? cookie, string? header)
    {
        var left = Digest(cookie);
        var right = Digest(header);
        return left is not null && right is not null &&
            CryptographicOperations.FixedTimeEquals(Convert.FromHexString(left), Convert.FromHexString(right))
            ? left : null;
    }

    private IQueryable<AuthSession> ActiveSessions(DateTimeOffset now) =>
        db.AuthSessions.Where(x => x.RevokedAtUtc == null && x.ExpiresAtUtc > now &&
            (x.AccountId == null || db.AuthUsers.Any(u => u.Id == x.AccountId && u.IsActive)));

    private static DateTimeOffset Expiry(DateTimeOffset now, TimeSpan lifetime)
    {
        if (lifetime <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(lifetime));
        return now.Add(lifetime);
    }

    private async Task<IssuedSession> IssueAsync(long? accountId, DateTimeOffset now,
        DateTimeOffset expires, CancellationToken ct)
    {
        var key = NewToken();
        var csrf = NewToken();
        var session = new AuthSession
        {
            SessionKeyHash = Digest(key)!,
            CsrfTokenHash = Digest(csrf)!,
            AccountId = accountId,
            CreatedAtUtc = now,
            ExpiresAtUtc = expires,
            AuthenticatedAtUtc = accountId.HasValue ? now : null
        };
        db.AuthSessions.Add(session);
        await db.SaveChangesAsync(ct);
        return new IssuedSession
        {
            SessionKey = key,
            CsrfToken = csrf,
            State = new SessionState(accountId, now, expires, session.AuthenticatedAtUtc)
        };
    }

    public Task<IssuedSession> CreateAnonymousAsync(TimeSpan lifetime, CancellationToken ct)
    {
        var now = clock.GetUtcNow().ToUniversalTime();
        return IssueAsync(null, now, Expiry(now, lifetime), ct);
    }

    public async Task<SessionState?> ResolveAsync(string? sessionKey, CancellationToken ct)
    {
        var keyHash = Digest(sessionKey);
        if (keyHash is null)
            return null;
        var now = clock.GetUtcNow().ToUniversalTime();
        return await ActiveSessions(now).AsNoTracking().Where(x => x.SessionKeyHash == keyHash)
            .Select(x => new SessionState(x.AccountId, x.CreatedAtUtc, x.ExpiresAtUtc, x.AuthenticatedAtUtc))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<bool> ValidateCsrfAsync(string? sessionKey, string? csrfCookie, string? csrfHeader,
        CancellationToken ct)
    {
        var keyHash = Digest(sessionKey);
        var csrfHash = MatchedCsrfDigest(csrfCookie, csrfHeader);
        if (keyHash is null || csrfHash is null)
            return false;
        var now = clock.GetUtcNow().ToUniversalTime();
        var stored = await ActiveSessions(now).AsNoTracking().Where(x => x.SessionKeyHash == keyHash)
            .Select(x => x.CsrfTokenHash).SingleOrDefaultAsync(ct);
        return stored is not null && CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(stored), Encoding.ASCII.GetBytes(csrfHash));
    }

    // Refresh a lost/stale readable CSRF cookie without authenticating or extending
    // the session. A concurrent rotation/revocation prevents the update.
    public async Task<string?> RefreshCsrfAsync(string? sessionKey, CancellationToken ct)
    {
        var keyHash = Digest(sessionKey);
        if (keyHash is null)
            return null;
        var now = clock.GetUtcNow().ToUniversalTime();
        var token = NewToken();
        var digest = Digest(token)!;
        var changed = await ActiveSessions(now).Where(x => x.SessionKeyHash == keyHash)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.CsrfTokenHash, digest), ct);
        return changed == 1 ? token : null;
    }

    /// <summary>
    /// Call only after password verification and origin validation by the trusted
    /// authentication adapter. Rotation revokes the predecessor and creates the
    /// successor in one transaction. Parallel replays can win at most once.
    /// </summary>
    public async Task<IssuedSession?> RotateToAuthenticatedAsync(string? predecessorKey,
        string? csrfCookie, string? csrfHeader, long verifiedAccountId, TimeSpan lifetime, CancellationToken ct)
    {
        var keyHash = Digest(predecessorKey);
        var csrfHash = MatchedCsrfDigest(csrfCookie, csrfHeader);
        if (keyHash is null || csrfHash is null || verifiedAccountId <= 0)
            return null;

        var now = clock.GetUtcNow().ToUniversalTime();
        var expires = Expiry(now, lifetime);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!await db.AuthUsers.AnyAsync(x => x.Id == verifiedAccountId && x.IsActive, ct))
            return null;

        // Include session-bound CSRF, expiry and revocation in the atomic predicate.
        var changed = await ActiveSessions(now)
            .Where(x => x.SessionKeyHash == keyHash && x.CsrfTokenHash == csrfHash)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.RevokedAtUtc, (DateTimeOffset?)now), ct);
        if (changed != 1)
            return null;

        var issued = await IssueAsync(verifiedAccountId, now, expires, ct);
        await transaction.CommitAsync(ct);
        return issued;
    }

    public async Task<bool> RevokeAsync(string? sessionKey, string? csrfCookie, string? csrfHeader,
        CancellationToken ct)
    {
        var keyHash = Digest(sessionKey);
        var csrfHash = MatchedCsrfDigest(csrfCookie, csrfHeader);
        if (keyHash is null || csrfHash is null)
            return false;
        var now = clock.GetUtcNow().ToUniversalTime();
        var changed = await ActiveSessions(now)
            .Where(x => x.SessionKeyHash == keyHash && x.CsrfTokenHash == csrfHash)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.RevokedAtUtc, (DateTimeOffset?)now), ct);
        return changed == 1;
    }
}
