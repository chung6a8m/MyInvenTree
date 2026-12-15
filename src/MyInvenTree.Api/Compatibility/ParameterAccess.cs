using Microsoft.EntityFrameworkCore;
using MyInvenTree.Infrastructure.Persistence;
using MyInvenTree.Infrastructure.Security;

namespace MyInvenTree.Api.Compatibility;

// Read visibility must be derived from exact grants for the child, template,
// typed parent and the parent's ancestor-closed category snapshot.
internal sealed class ParameterAccess
{
    public CategoryAccess Grants { get; }
    public CategorySnapshot Categories { get; }
    public Dictionary<long, CatalogParameterTemplate> Templates { get; }
    public Dictionary<long, CatalogPart> Parts { get; }
    private ParameterAccess(CategoryAccess grants, CategorySnapshot categories,
        Dictionary<long, CatalogParameterTemplate> templates, Dictionary<long, CatalogPart> parts)
    {
        Grants = grants; Categories = categories; Templates = templates; Parts = parts;
    }
    public static async Task<ParameterAccess> LoadAsync(MyInvenTreeDbContext db, CategoryAccess grants, CancellationToken ct)
    {
        var categories = await CategorySnapshot.LoadAsync(db, grants, ct);
        var ids = grants.Collection("view", ParameterGrantManager.Template) ?
            grants.Ids("view", ParameterGrantManager.Template) : [];
        var templates = await db.CatalogParameterTemplates.AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
        var parts = await PartAccess.Visible(db, grants, categories).ToDictionaryAsync(p => p.Id, ct);
        return new(grants, categories, templates, parts);
    }

    public IQueryable<CatalogCategoryParameterTemplate> Assignments(MyInvenTreeDbContext db)
    {
        var childIds = Grants.Collection("view", ParameterGrantManager.Assignment) ?
            Grants.Ids("view", ParameterGrantManager.Assignment) : [];
        var categoryIds = Categories.Nodes.Select(n => n.Id).ToArray();
        var templateIds = Templates.Keys.ToArray();
        return db.CatalogCategoryParameterTemplates.AsNoTracking().Where(a =>
            childIds.Contains(a.Id) && categoryIds.Contains(a.CategoryId) && templateIds.Contains(a.TemplateId));
    }

    public IQueryable<CatalogPartParameter> Values(MyInvenTreeDbContext db)
    {
        var childIds = Grants.Collection("view", ParameterGrantManager.Value) ?
            Grants.Ids("view", ParameterGrantManager.Value) : [];
        var partIds = Parts.Keys.ToArray();
        var templateIds = Templates.Keys.ToArray();
        return db.CatalogPartParameters.AsNoTracking().Where(p =>
            childIds.Contains(p.Id) && partIds.Contains(p.PartId) && templateIds.Contains(p.TemplateId));
    }

    public bool ParentAllows(string resource, long parent, string action) => resource switch
    {
        ParameterGrantManager.Assignment => Categories.Graph.Contains(parent) &&
            Grants.Object(action, parent, CategoryAccess.Resource),
        ParameterGrantManager.Value => Parts.ContainsKey(parent) && Grants.Object(action, parent, PartAccess.Resource),
        _ => true
    };
}
