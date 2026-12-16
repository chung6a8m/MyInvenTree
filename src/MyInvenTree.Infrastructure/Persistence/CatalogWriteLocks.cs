using Microsoft.EntityFrameworkCore;

namespace MyInvenTree.Infrastructure.Persistence;

/// <summary>
/// Shared lock protocol for Category, future category-affecting Part writes and
/// grant provisioning. Acquire accounts in ascending order, then session rows,
/// then grants, then the catalog lock, then category/part rows in ascending ID.
/// All callers must keep the same PostgreSQL transaction until commit/rollback.
/// </summary>
public static class CatalogWriteLocks
{
    private static void RequireTransaction(MyInvenTreeDbContext db)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Catalog writes require an explicit transaction.");
    }

    public static async Task<long[]> LockAccountsAsync(MyInvenTreeDbContext db,
        IEnumerable<long> accountIds, CancellationToken ct)
    {
        RequireTransaction(db);
        var ids = accountIds.Distinct().OrderBy(x => x).ToArray();
        if (ids.Length == 0) return [];
        return (await db.Database.SqlQuery<long>(
            $"SELECT id AS \"Value\" FROM auth_users WHERE id = ANY({ids}) ORDER BY id FOR UPDATE")
            .ToListAsync(ct)).ToArray();
    }

    public static async Task LockGrantsAsync(MyInvenTreeDbContext db, IEnumerable<long> accountIds, CancellationToken ct)
    {
        RequireTransaction(db);
        var ids = accountIds.Distinct().OrderBy(x => x).ToArray();
        if (ids.Length == 0) return;
        _ = await db.Database.SqlQuery<long>(
            $"SELECT account_id AS \"Value\" FROM auth_permission_grants WHERE account_id = ANY({ids}) ORDER BY account_id, resource, action, resource_id FOR UPDATE")
            .ToListAsync(ct);
    }

    public static async Task LockCompaniesAsync(MyInvenTreeDbContext db, CancellationToken ct)
    {
        RequireTransaction(db);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1296651264, 14)", ct);
        _ = await db.Database.SqlQueryRaw<long>("SELECT id AS \"Value\" FROM catalog_companies ORDER BY id FOR UPDATE")
            .ToListAsync(ct);
    }

    public static async Task LockTreeAsync(MyInvenTreeDbContext db, CancellationToken ct)
    {
        RequireTransaction(db);
        // Stable application-local two-int advisory namespace, transaction scoped.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1296651264, 11)", ct);
        // Database FKs also protect against orphan writes by clients outside EF.
        _ = await db.Database.SqlQueryRaw<long>("SELECT id AS \"Value\" FROM catalog_categories ORDER BY id FOR UPDATE")
            .ToListAsync(ct);
    }
}
