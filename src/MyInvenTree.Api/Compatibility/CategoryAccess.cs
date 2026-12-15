using System.Globalization;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Core.Modules.Catalog.Categories;
using MyInvenTree.Infrastructure.Persistence;

namespace MyInvenTree.Api.Compatibility;

// Snapshot of actual exact grants, never inferred staff/superuser privileges.
internal sealed class CategoryAccess(AuthPermissionGrant[] grants)
{
    public const string Resource = "partcategory";
    public static async Task<CategoryAccess> LoadAsync(MyInvenTreeDbContext db, long actor, CancellationToken ct) =>
        new(await db.AuthPermissionGrants.AsNoTracking().Where(g => g.AccountId == actor &&
            (g.Resource == Resource || g.Resource == "part" || g.Resource == "parametertemplate" ||
                g.Resource == "partcategoryparametertemplate" || g.Resource == "parameter")).ToArrayAsync(ct));
    public bool Collection(string action, string resource = Resource) =>
        grants.Any(g => g.Resource == resource && g.Action == action && g.ResourceId == "");
    public bool Object(string action, long id, string resource = Resource) =>
        grants.Any(g => g.Resource == resource && g.Action == action && g.ResourceId == WireId(id));
    public long[] Ids(string action, string resource = Resource) => grants
        .Where(g => g.Resource == resource && g.Action == action && g.ResourceId != "")
        .Select(g => long.TryParse(g.ResourceId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) &&
            CategoryRules.IsValidId(id) && WireId(id) == g.ResourceId ? id : 0)
        .Where(id => id > 0).Distinct().ToArray();
    public static string WireId(long id) => id.ToString(CultureInfo.InvariantCulture);
}

internal sealed class CategorySnapshot
{
    public CategoryHierarchy Graph { get; }
    public CategoryNode[] Nodes { get; }
    public Dictionary<long, int> Subcategories { get; } = new();
    public Dictionary<long, int> PartCounts { get; } = new();
    public Dictionary<long, long> TreeIds { get; } = new();
    public Dictionary<long, int> TreeOrder { get; } = new();

    private CategorySnapshot(CategoryHierarchy graph, IEnumerable<long> partCategories)
    {
        Graph = graph;
        Nodes = graph.VisibleNodes.ToArray();
        foreach (var node in Nodes)
        {
            Subcategories[node.Id] = 0;
            PartCounts[node.Id] = 0;
        }
        foreach (var node in Nodes)
            foreach (var ancestor in graph.Path(node.Id).Where(n => n.Id != node.Id))
                Subcategories[ancestor.Id]++;
        foreach (var category in partCategories)
            foreach (var ancestor in graph.Path(category))
                PartCounts[ancestor.Id]++;
        var children = Nodes.GroupBy(n => n.ParentId ?? 0).ToDictionary(g => g.Key,
            g => g.OrderBy(n => n.Name, StringComparer.Ordinal).ThenBy(n => n.Id).ToArray());
        long rootNumber = 0;
        var order = 0;
        foreach (var root in children.GetValueOrDefault(0) ?? [])
        {
            rootNumber++;
            var stack = new Stack<CategoryNode>();
            stack.Push(root);
            while (stack.TryPop(out var node))
            {
                TreeIds[node.Id] = rootNumber;
                TreeOrder[node.Id] = order++;
                if (children.TryGetValue(node.Id, out var descendants))
                    for (var i = descendants.Length - 1; i >= 0; i--) stack.Push(descendants[i]);
            }
        }
    }

    internal static CategoryNode Node(CatalogCategory c) =>
        new(c.Id, c.ParentId, c.Name, c.Description, c.Structural, c.DefaultKeywords, c.Icon);

    public static async Task<CategorySnapshot> LoadAsync(MyInvenTreeDbContext db, CategoryAccess access, CancellationToken ct)
    {
        // Exact-grant SQL filtering occurs before constructing the ancestor-closed
        // graph; the resulting visible graph is the only input to queries/counts.
        var ids = access.Collection("view") ? access.Ids("view") : [];
        var rows = await db.CatalogCategories.AsNoTracking().Where(c => ids.Contains(c.Id)).ToArrayAsync(ct);
        var graph = new CategoryHierarchy(rows.Select(Node));
        var visibleIds = graph.VisibleNodes.Select(n => n.Id).ToArray();
        long[] partCategories = [];
        if (access.Collection("view", "part"))
        {
            var partIds = access.Ids("view", "part");
            partCategories = await db.CatalogParts.AsNoTracking()
                .Where(p => p.CategoryId != null && visibleIds.Contains(p.CategoryId.Value) && partIds.Contains(p.Id))
                .Select(p => p.CategoryId!.Value).ToArrayAsync(ct);
        }
        return new CategorySnapshot(graph, partCategories);
    }

    public Dictionary<string, object?> Row(CategoryNode node, bool tree = false, bool path = false)
    {
        var row = new Dictionary<string, object?>
        {
            ["pk"] = node.Id, ["name"] = node.Name, ["description"] = node.Description,
            ["parent"] = node.ParentId, ["level"] = Graph.Level(node.Id), ["pathstring"] = Graph.PathString(node.Id),
            ["icon"] = node.Icon ?? "", ["structural"] = node.Structural, ["subcategories"] = Subcategories[node.Id]
        };
        if (tree) row["tree_id"] = TreeIds[node.Id];
        else
        {
            row["default_keywords"] = node.DefaultKeywords;
            row["part_count"] = PartCounts[node.Id];
            if (path) row["path"] = Graph.Path(node.Id).Select(n => new { pk = n.Id, name = n.Name }).ToArray();
        }
        // Stock location, starred and parameters are deferred capabilities, not fabricated values.
        return row;
    }
}
