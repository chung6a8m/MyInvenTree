using Microsoft.EntityFrameworkCore;
using MyInvenTree.Infrastructure.Persistence;

namespace MyInvenTree.Api.Compatibility;

internal static class PartAccess
{
    public const string Resource = "part";
    public static IQueryable<CatalogPart> Visible(MyInvenTreeDbContext db, CategoryAccess access, CategorySnapshot categories)
    {
        var partIds = access.Collection("view", Resource) ? access.Ids("view", Resource) : [];
        var categoryIds = access.Collection("view") ? categories.Nodes.Select(n => n.Id).ToArray() : [];
        return db.CatalogParts.AsNoTracking().Where(p => partIds.Contains(p.Id) &&
            (p.CategoryId == null || categoryIds.Contains(p.CategoryId.Value)));
    }
    public static bool LinkedCategoryVisible(CatalogPart part, CategoryAccess access, CategorySnapshot categories) =>
        part.CategoryId is not long id || (access.Collection("view") && categories.Graph.Contains(id));
}
