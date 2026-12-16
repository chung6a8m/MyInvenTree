using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Core.Modules.Catalog.Categories;
using MyInvenTree.Infrastructure.Persistence;

namespace MyInvenTree.Infrastructure.Security;

/// <summary>Trusted offline Company grant writer. Never exposed as a web endpoint.</summary>
public sealed class CompanyGrantManager(MyInvenTreeDbContext db, TimeProvider clock)
{
    public const string Resource = "company";

    public async Task<bool> SetAsync(long authenticatedOperator, long recipient, string action,
        long? companyId, bool enabled, CancellationToken ct)
    {
        if (authenticatedOperator <= 0 || recipient <= 0 ||
            action is not ("view" or "add" or "change" or "delete") ||
            (companyId.HasValue && (!CategoryRules.IsValidId(companyId.Value) || action == "add")))
            throw new ArgumentException("Invalid Company grant.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var accounts = new[] { authenticatedOperator, recipient }.Distinct().ToArray();
        var locked = await CatalogWriteLocks.LockAccountsAsync(db, accounts, ct);
        if (locked.Length != accounts.Length ||
            await db.AuthUsers.CountAsync(u => accounts.Contains(u.Id) && u.IsActive, ct) != accounts.Length)
            throw new UnauthorizedAccessException("Active operator and recipient required.");
        await CatalogWriteLocks.LockGrantsAsync(db, accounts, ct);
        await CatalogWriteLocks.LockCompaniesAsync(db, ct);
        if (companyId is long id && enabled && !await db.CatalogCompanies.AnyAsync(c => c.Id == id, ct))
            throw new ArgumentException("Company does not exist.");

        var resourceId = companyId?.ToString(CultureInfo.InvariantCulture) ?? "";
        var existing = await db.AuthPermissionGrants.SingleOrDefaultAsync(g => g.AccountId == recipient &&
            g.Resource == Resource && g.Action == action && g.ResourceId == resourceId, ct);
        if ((existing is not null) == enabled)
        {
            await tx.CommitAsync(ct);
            return false;
        }
        if (enabled)
            db.AuthPermissionGrants.Add(new AuthPermissionGrant
            { AccountId = recipient, Resource = Resource, Action = action, ResourceId = resourceId });
        else
            db.AuthPermissionGrants.Remove(existing!);

        db.CatalogAuditEvents.Add(new CatalogAuditEvent
        {
            ActorId = authenticatedOperator, RecipientId = recipient, Resource = Resource,
            ResourceId = resourceId, Operation = enabled ? "grant" : "revoke",
            Detail = JsonSerializer.Serialize(new { action }), CreatedAtUtc = clock.GetUtcNow()
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
