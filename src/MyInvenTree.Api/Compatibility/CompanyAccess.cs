using System.Globalization;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Core.Modules.Catalog.Categories;
using MyInvenTree.Infrastructure.Persistence;

namespace MyInvenTree.Api.Compatibility;

/// <summary>Company permissions are exact grants; staff and superuser flags are not authority.</summary>
internal sealed class CompanyAccess(AuthPermissionGrant[] grants)
{
    public const string Resource = "company";

    public static async Task<CompanyAccess> LoadAsync(MyInvenTreeDbContext db, long actor, CancellationToken ct) =>
        new(await db.AuthPermissionGrants.AsNoTracking()
            .Where(g => g.AccountId == actor && g.Resource == Resource).ToArrayAsync(ct));

    public bool Collection(string action) =>
        grants.Any(g => g.Action == action && g.ResourceId == "");

    public bool Object(string action, long id) =>
        grants.Any(g => g.Action == action && g.ResourceId == WireId(id));

    public long[] Ids(string action) => grants
        .Where(g => g.Action == action && g.ResourceId != "")
        .Select(g => long.TryParse(g.ResourceId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) &&
            CategoryRules.IsValidId(id) && WireId(id) == g.ResourceId ? id : 0)
        .Where(id => id > 0).Distinct().ToArray();

    public static string WireId(long id) => id.ToString(CultureInfo.InvariantCulture);
}
