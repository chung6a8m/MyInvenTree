using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Core.Security;
using MyInvenTree.Infrastructure.Persistence;
using MyInvenTree.Infrastructure.Security;
using Testcontainers.PostgreSql;
using Xunit;

namespace MyInvenTree.IntegrationTests;

public sealed class AuthSessionStoreTests
{
    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed record Actor(string? SubjectId, bool IsAuthenticated) : ICurrentActor;
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private static PostgreSqlContainer CreatePostgres() => new PostgreSqlBuilder("postgres:17-bookworm")
        .WithDatabase("myinventree").WithUsername("myinventree")
        .WithPassword(Guid.NewGuid().ToString("N")).Build();

    private static MyInvenTreeDbContext Open(string connection) =>
        new(new DbContextOptionsBuilder<MyInvenTreeDbContext>().UseNpgsql(connection).Options);

    private static async Task<long> SeedAsync(MyInvenTreeDbContext db, CancellationToken ct)
    {
        await db.Database.MigrateAsync(ct);
        var user = new AuthUser
        {
            Username = "synthetic", NormalizedUsername = "SYNTHETIC",
            DisplayName = "Synthetic", Email = "synthetic@example.invalid",
            PasswordHash = "not-a-usable-password-hash"
        };
        db.AuthUsers.Add(user);
        await db.SaveChangesAsync(ct);
        return user.Id;
    }

    [Fact]
    public async Task RotationAndRevocationAreDurableAndOnlyDigestsArePersisted()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = CreatePostgres();
        await pg.StartAsync(ct);
        var connection = pg.GetConnectionString();
        var clock = new TestClock();
        IssuedSession anonymous;
        long accountId;
        await using (var db = Open(connection))
        {
            accountId = await SeedAsync(db, ct);
            var store = new OpaqueSessionStore(db, clock);
            anonymous = await store.CreateAnonymousAsync(Lifetime, ct);
            Assert.Null((await store.ResolveAsync(anonymous.SessionKey, ct))!.AccountId);
        }

        IssuedSession authenticated;
        await using (var db = Open(connection))
        {
            var store = new OpaqueSessionStore(db, clock);
            Assert.True(await store.ValidateCsrfAsync(anonymous.SessionKey, anonymous.CsrfToken, anonymous.CsrfToken, ct));
            var rotated = await store.RotateToAuthenticatedAsync(anonymous.SessionKey,
                anonymous.CsrfToken, anonymous.CsrfToken, accountId, Lifetime, ct);
            Assert.NotNull(rotated);
            authenticated = rotated;
            Assert.NotEqual(anonymous.SessionKey, authenticated.SessionKey);
            Assert.NotEqual(anonymous.CsrfToken, authenticated.CsrfToken);
            Assert.Null(await store.ResolveAsync(anonymous.SessionKey, ct));
            Assert.False(await store.ValidateCsrfAsync(authenticated.SessionKey, anonymous.CsrfToken, anonymous.CsrfToken, ct));
            var other = new AuthUser
            {
                Username = "other", NormalizedUsername = "OTHER", DisplayName = "Other",
                Email = "other@example.invalid", PasswordHash = "not-a-usable-password-hash"
            };
            db.AuthUsers.Add(other);
            await db.SaveChangesAsync(ct);
            // Direct store calls must not switch or reissue an authenticated session.
            Assert.Null(await store.RotateToAuthenticatedAsync(authenticated.SessionKey,
                authenticated.CsrfToken, authenticated.CsrfToken, other.Id, Lifetime, ct));
            Assert.Null(await store.RotateToAuthenticatedAsync(authenticated.SessionKey,
                authenticated.CsrfToken, authenticated.CsrfToken, accountId, Lifetime, ct));
            Assert.Equal(accountId, (await store.ResolveAsync(authenticated.SessionKey, ct))!.AccountId);
            Assert.True(await store.ValidateCsrfAsync(authenticated.SessionKey, authenticated.CsrfToken, authenticated.CsrfToken, ct));
            var rows = await db.AuthSessions.AsNoTracking().ToListAsync(ct);
            Assert.Equal(2, rows.Count);
            var expectedKey = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(authenticated.SessionKey))).ToLowerInvariant();
            var saved = Assert.Single(rows.Where(x => x.AccountId == accountId));
            Assert.Equal(expectedKey, saved.SessionKeyHash);
            Assert.NotEqual(authenticated.SessionKey, saved.SessionKeyHash);
            Assert.NotEqual(authenticated.CsrfToken, saved.CsrfTokenHash);
            Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(authenticated.CsrfToken))).ToLowerInvariant(),
                saved.CsrfTokenHash);
            Assert.NotNull(Assert.Single(rows.Where(x => x.AccountId == null)).RevokedAtUtc);
        }

        await using (var db = Open(connection))
        {
            var store = new OpaqueSessionStore(db, clock);
            Assert.Equal(accountId, (await store.ResolveAsync(authenticated.SessionKey, ct))!.AccountId);
            Assert.True(await store.RevokeAsync(authenticated.SessionKey, authenticated.CsrfToken, authenticated.CsrfToken, ct));
            Assert.False(await store.RevokeAsync(authenticated.SessionKey, authenticated.CsrfToken, authenticated.CsrfToken, ct));
        }
        await using (var db = Open(connection))
            Assert.Null(await new OpaqueSessionStore(db, clock).ResolveAsync(authenticated.SessionKey, ct));
    }

    [Fact]
    public async Task CrossSessionPairMissingMalformedAndExpiredTokensAreRejected()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = CreatePostgres();
        await pg.StartAsync(ct);
        await using var db = Open(pg.GetConnectionString());
        var id = await SeedAsync(db, ct);
        var clock = new TestClock();
        var store = new OpaqueSessionStore(db, clock);
        var first = await store.CreateAnonymousAsync(Lifetime, ct);
        var second = await store.CreateAnonymousAsync(Lifetime, ct);
        Assert.False(await store.ValidateCsrfAsync(first.SessionKey, second.CsrfToken, second.CsrfToken, ct));
        Assert.False(await store.ValidateCsrfAsync(first.SessionKey, first.CsrfToken, second.CsrfToken, ct));
        Assert.False(await store.ValidateCsrfAsync(first.SessionKey, first.CsrfToken, null, ct));
        Assert.False(await store.ValidateCsrfAsync(first.SessionKey, null, first.CsrfToken, ct));
        Assert.False(await store.RevokeAsync(first.SessionKey, second.CsrfToken, second.CsrfToken, ct));
        Assert.Null(await store.RotateToAuthenticatedAsync(first.SessionKey, second.CsrfToken, second.CsrfToken, id, Lifetime, ct));
        Assert.Null(await store.ResolveAsync("malformed!", ct));
        Assert.NotNull(await store.ResolveAsync(first.SessionKey, ct));
        clock.Now = clock.Now.Add(Lifetime); // expiry boundary, not revoke
        Assert.Null(await store.ResolveAsync(first.SessionKey, ct));
        Assert.False(await store.ValidateCsrfAsync(first.SessionKey, first.CsrfToken, first.CsrfToken, ct));
        Assert.Null(await store.RotateToAuthenticatedAsync(first.SessionKey, first.CsrfToken, first.CsrfToken, id, Lifetime, ct));
        Assert.Equal(2, await db.AuthSessions.CountAsync(x => x.RevokedAtUtc == null, ct));
    }

    [Fact]
    public async Task ConcurrentRotationOfSamePredecessorHasExactlyOneWinner()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = CreatePostgres();
        await pg.StartAsync(ct);
        var connection = pg.GetConnectionString();
        var clock = new TestClock();
        IssuedSession anonymous;
        long id;
        await using (var seed = Open(connection))
        {
            id = await SeedAsync(seed, ct);
            anonymous = await new OpaqueSessionStore(seed, clock).CreateAnonymousAsync(Lifetime, ct);
        }
        await using var left = Open(connection);
        await using var right = Open(connection);
        var first = new OpaqueSessionStore(left, clock).RotateToAuthenticatedAsync(
            anonymous.SessionKey, anonymous.CsrfToken, anonymous.CsrfToken, id, Lifetime, ct);
        var second = new OpaqueSessionStore(right, clock).RotateToAuthenticatedAsync(
            anonymous.SessionKey, anonymous.CsrfToken, anonymous.CsrfToken, id, Lifetime, ct);
        var results = await Task.WhenAll(first, second);
        var winner = Assert.Single(results.Where(x => x is not null));
        await using var verify = Open(connection);
        var store = new OpaqueSessionStore(verify, clock);
        Assert.Null(await store.ResolveAsync(anonymous.SessionKey, ct));
        Assert.NotNull(await store.ResolveAsync(winner!.SessionKey, ct));
        Assert.Equal(1, await verify.AuthSessions.CountAsync(x => x.AccountId == id && x.RevokedAtUtc == null, ct));
    }

    [Fact]
    public async Task ConcurrentCsrfRecoveryConvergesAcrossContextsWithoutChangingSession()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = CreatePostgres();
        await pg.StartAsync(ct);
        var connection = pg.GetConnectionString();
        var clock = new TestClock();
        IssuedSession session;
        IssuedSession other;
        // Simulate a row created by the prior random-CSRF implementation.
        var legacyToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var legacyDigest = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(legacyToken))).ToLowerInvariant();
        var keyDigest = "";
        await using (var seed = Open(connection))
        {
            var id = await SeedAsync(seed, ct);
            var store = new OpaqueSessionStore(seed, clock);
            var prelogin = await store.CreateAnonymousAsync(Lifetime, ct);
            var rotated = await store.RotateToAuthenticatedAsync(prelogin.SessionKey,
                prelogin.CsrfToken, prelogin.CsrfToken, id, Lifetime, ct);
            Assert.NotNull(rotated);
            session = rotated;
            other = await store.CreateAnonymousAsync(Lifetime, ct);
            keyDigest = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(session.SessionKey))).ToLowerInvariant();
            await seed.AuthSessions.Where(x => x.SessionKeyHash == keyDigest)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.CsrfTokenHash, legacyDigest), ct);
        }

        await using var left = Open(connection);
        await using var right = Open(connection);
        var results = await Task.WhenAll(
            new OpaqueSessionStore(left, clock).RefreshCsrfAsync(session.SessionKey, ct),
            new OpaqueSessionStore(right, clock).RefreshCsrfAsync(session.SessionKey, ct));
        Assert.True(results.All(x => x == session.CsrfToken), "Both repairs must return the same valid CSRF token.");

        await using var verify = Open(connection);
        var verifier = new OpaqueSessionStore(verify, clock);
        Assert.Equal(session.State, await verifier.ResolveAsync(session.SessionKey, ct));
        Assert.True(await verifier.ValidateCsrfAsync(session.SessionKey, results[0], results[1], ct));
        Assert.False(await verifier.ValidateCsrfAsync(session.SessionKey, legacyToken, legacyToken, ct));
        Assert.False(await verifier.ValidateCsrfAsync(other.SessionKey, results[0], results[1], ct));
        Assert.True(await verifier.RefreshCsrfAsync(session.SessionKey, ct) == session.CsrfToken);
        var saved = await verify.AuthSessions.AsNoTracking().SingleAsync(x => x.SessionKeyHash == keyDigest, ct);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(session.CsrfToken))).ToLowerInvariant(),
            saved.CsrfTokenHash);
        Assert.True(await verifier.RevokeAsync(session.SessionKey, results[0], results[1], ct));
        Assert.Null(await verifier.RefreshCsrfAsync(session.SessionKey, ct));
        clock.Now = clock.Now.Add(Lifetime);
        Assert.Null(await verifier.RefreshCsrfAsync(other.SessionKey, ct));
    }

    [Fact]
    public async Task DisabledAccountAndUnknownOrMissingGrantsDeny()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = CreatePostgres();
        await pg.StartAsync(ct);
        await using var db = Open(pg.GetConnectionString());
        var id = await SeedAsync(db, ct);
        var clock = new TestClock();
        var store = new OpaqueSessionStore(db, clock);
        var anonymous = await store.CreateAnonymousAsync(Lifetime, ct);
        var authenticated = await store.RotateToAuthenticatedAsync(anonymous.SessionKey,
            anonymous.CsrfToken, anonymous.CsrfToken, id, Lifetime, ct);
        Assert.NotNull(authenticated);
        db.AuthPermissionGrants.Add(new AuthPermissionGrant { AccountId = id, Resource = "part", Action = "view", ResourceId = "42" });
        await db.SaveChangesAsync(ct);
        var subject = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var grants = new DatabasePermissionGrantSource(db);
        var evaluator = new PermissionEvaluator(new Actor(subject, true), grants);
        Assert.True(await evaluator.IsGrantedAsync("part", "view", "42", ct));
        Assert.False(await evaluator.IsGrantedAsync("part", "view", "43", ct));
        Assert.False(await evaluator.IsGrantedAsync("part", "change", "42", ct));
        Assert.Empty(await grants.GetGrantsAsync("unknown", ct));
        await db.AuthUsers.Where(x => x.Id == id).ExecuteUpdateAsync(u => u.SetProperty(x => x.IsActive, false), ct);
        Assert.Null(await store.ResolveAsync(authenticated.SessionKey, ct));
        Assert.False(await evaluator.IsGrantedAsync("part", "view", "42", ct));
        var fresh = await store.CreateAnonymousAsync(Lifetime, ct);
        Assert.Null(await store.RotateToAuthenticatedAsync(fresh.SessionKey, fresh.CsrfToken, fresh.CsrfToken, id, Lifetime, ct));
    }
}
