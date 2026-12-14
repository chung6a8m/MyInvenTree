using System.Globalization;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Core.Security;
using MyInvenTree.Infrastructure.Persistence;

namespace MyInvenTree.Infrastructure.Security;

/// <summary>Active accounts only; no implicit staff/superuser grants.</summary>
public sealed class DatabasePermissionGrantSource(MyInvenTreeDbContext db) : IPermissionGrantSource
{
    public async ValueTask<IReadOnlyCollection<PermissionGrant>> GetGrantsAsync(string subjectId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!long.TryParse(subjectId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
            id <= 0 || subjectId != id.ToString(CultureInfo.InvariantCulture))
            return Array.Empty<PermissionGrant>();

        var rows = await db.AuthPermissionGrants.AsNoTracking()
            .Where(x => x.AccountId == id && x.Account.IsActive)
            .Select(x => new { x.Resource, x.Action, x.ResourceId }).ToListAsync(ct);
        return rows.Select(x => new PermissionGrant(x.Resource, x.Action,
            x.ResourceId == "" ? null : x.ResourceId)).ToArray();
    }
}
