using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Core.Modules.Catalog.Categories;
using MyInvenTree.Infrastructure.Persistence;

namespace MyInvenTree.Infrastructure.Security;

/// <summary>Trusted offline grant writer. The caller authenticates the operator
/// at the deployment/CLI boundary. Never registered as a grant HTTP endpoint.</summary>
public sealed class ParameterGrantManager(MyInvenTreeDbContext db, TimeProvider clock)
{
    public const string Template = "parametertemplate";
    public const string Assignment = "partcategoryparametertemplate";
    public const string Value = "parameter";
    public static bool IsSupported(string resource) => resource is Template or Assignment or Value;

    public async Task<bool> SetAsync(long authenticatedOperator, long recipient, string resource, string action,
        long? id, bool enabled, CancellationToken ct)
    {
        if (authenticatedOperator <= 0 || recipient <= 0 || !IsSupported(resource) ||
            action is not ("view" or "add" or "change" or "delete") ||
            (id.HasValue && (!CategoryRules.IsValidId(id.Value) || action == "add")))
            throw new ArgumentException("Invalid Parameter grant.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var accounts = new[] { authenticatedOperator, recipient }.Distinct().ToArray();
        var locked = await CatalogWriteLocks.LockAccountsAsync(db, accounts, ct);
        if (locked.Length != accounts.Length ||
            await db.AuthUsers.CountAsync(u => accounts.Contains(u.Id) && u.IsActive, ct) != accounts.Length)
            throw new UnauthorizedAccessException("Active operator and recipient required.");
        await CatalogWriteLocks.LockGrantsAsync(db, accounts, ct);
        await CatalogWriteLocks.LockTreeAsync(db, ct);
        if (id is long pk && enabled)
        {
            var exists = resource switch
            {
                Template => await db.CatalogParameterTemplates.AnyAsync(x => x.Id == pk, ct),
                Assignment => await db.CatalogCategoryParameterTemplates.AnyAsync(x => x.Id == pk, ct),
                Value => await db.CatalogPartParameters.AnyAsync(x => x.Id == pk, ct),
                _ => false
            };
            if (!exists) throw new ArgumentException("Parameter resource does not exist.");
        }
        var resourceId = id?.ToString(CultureInfo.InvariantCulture) ?? "";
        var existing = await db.AuthPermissionGrants.SingleOrDefaultAsync(g => g.AccountId == recipient &&
            g.Resource == resource && g.Action == action && g.ResourceId == resourceId, ct);
        if ((existing is not null) == enabled)
        {
            await tx.CommitAsync(ct);
            return false;
        }
        if (enabled) db.AuthPermissionGrants.Add(new AuthPermissionGrant
        { AccountId = recipient, Resource = resource, Action = action, ResourceId = resourceId });
        else db.AuthPermissionGrants.Remove(existing!);
        db.CatalogAuditEvents.Add(new CatalogAuditEvent
        {
            ActorId = authenticatedOperator, RecipientId = recipient, Resource = resource, ResourceId = resourceId,
            Operation = enabled ? "grant" : "revoke", Detail = JsonSerializer.Serialize(new { action }),
            CreatedAtUtc = clock.GetUtcNow()
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
