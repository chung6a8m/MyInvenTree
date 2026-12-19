using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Core.Modules.Catalog.Categories;
using MyInvenTree.Infrastructure.Persistence;

namespace MyInvenTree.Infrastructure.Security;

/// <summary>Trusted offline grant writer for the two Task 15 sourcing resources.</summary>
public sealed class SourcingGrantManager(MyInvenTreeDbContext db, TimeProvider clock)
{
    private static readonly string[] Resources = ["manufacturerpart", "supplierpart"];

    public async Task<bool> SetAsync(long authenticatedOperator, long recipient, string resource,
        string action, long? resourceId, bool enabled, CancellationToken ct)
    {
        if (authenticatedOperator <= 0 || recipient <= 0 || !Resources.Contains(resource, StringComparer.Ordinal) ||
            action is not ("view" or "add" or "change" or "delete") ||
            (resourceId.HasValue && (!CategoryRules.IsValidId(resourceId.Value) || action == "add")))
            throw new ArgumentException("Invalid sourcing grant.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var accounts = new[] { authenticatedOperator, recipient }.Distinct().ToArray();
        var locked = await CatalogWriteLocks.LockAccountsAsync(db, accounts, ct);
        if (locked.Length != accounts.Length ||
            await db.AuthUsers.CountAsync(u => accounts.Contains(u.Id) && u.IsActive, ct) != accounts.Length)
            throw new UnauthorizedAccessException("Active operator and recipient required.");
        await CatalogWriteLocks.LockGrantsAsync(db, accounts, ct);
        await CatalogWriteLocks.LockCompaniesAsync(db, ct);
        await CatalogWriteLocks.LockTreeAsync(db, ct);
        await CatalogWriteLocks.LockSourcingAsync(db, ct);

        if (resourceId is long id && enabled)
        {
            var exists = resource == "manufacturerpart"
                ? await db.CatalogManufacturerParts.AnyAsync(x => x.Id == id, ct)
                : await db.CatalogSupplierParts.AnyAsync(x => x.Id == id, ct);
            if (!exists) throw new ArgumentException("Sourcing object does not exist.");
        }

        var wireId = resourceId?.ToString(CultureInfo.InvariantCulture) ?? "";
        var existing = await db.AuthPermissionGrants.SingleOrDefaultAsync(g => g.AccountId == recipient &&
            g.Resource == resource && g.Action == action && g.ResourceId == wireId, ct);
        if ((existing is not null) == enabled)
        {
            await tx.CommitAsync(ct);
            return false;
        }
        if (enabled)
            db.AuthPermissionGrants.Add(new AuthPermissionGrant
            { AccountId = recipient, Resource = resource, Action = action, ResourceId = wireId });
        else
            db.AuthPermissionGrants.Remove(existing!);

        db.CatalogAuditEvents.Add(new CatalogAuditEvent
        {
            ActorId = authenticatedOperator, RecipientId = recipient, Resource = resource,
            ResourceId = wireId, Operation = enabled ? "grant" : "revoke",
            Detail = JsonSerializer.Serialize(new { action }), CreatedAtUtc = clock.GetUtcNow()
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
