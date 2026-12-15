using System.Text;

namespace MyInvenTree.Core.Modules.Catalog.Categories;

public sealed record CategoryNode(long Id, long? ParentId, string Name, string Description,
    bool Structural, string? DefaultKeywords, string? Icon);

/// <summary>Pure adjacency-list rules; no HTTP, EF, authorization source or MPTT state.</summary>
public static class CategoryRules
{
    public const long MaxId = 9007199254740991;
    public const int NameLength = 100;
    public const int DescriptionLength = 250;
    public const int KeywordsLength = 250;
    public const int IconLength = 100;

    public static bool IsValidId(long id) => id is > 0 and <= MaxId;

    public static bool IsValidName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && Fits(name.Trim(), NameLength);
    public static bool Fits(string? value, int max)
    {
        if (value is null) return true;
        var count = 0;
        foreach (var rune in value.EnumerateRunes())
            if (++count > max) return false;
        return true;
    }

    public static bool DuplicateSibling(IEnumerable<CategoryNode> nodes, string name, long? parent, long? except = null) =>
        nodes.Any(n => n.Id != except && n.ParentId == parent && string.Equals(n.Name, name, StringComparison.Ordinal));

    public static bool MayBeStructural(bool structural, bool hasDirectParts) => !structural || !hasDirectParts;
    public static bool MayDelete(bool hasChildren, bool hasParts, bool deleteChildren, bool deleteParts) =>
        !hasChildren && !hasParts && !deleteChildren && !deleteParts;
}

/// <summary>
/// Compute paths from actual rows. A graph assembled from exact authorized rows
/// excludes every orphaned descendant and cycle before projection. Iterative traversal
/// avoids recursion on untrusted/deep category input.
/// </summary>
public sealed class CategoryHierarchy
{
    private readonly Dictionary<long, CategoryNode> nodes;
    private readonly Dictionary<long, long[]> paths = new();

    public CategoryHierarchy(IEnumerable<CategoryNode> candidates)
    {
        nodes = candidates.ToDictionary(n => n.Id);
        foreach (var id in nodes.Keys)
        {
            var seen = new HashSet<long>();
            var chain = new List<long>();
            long? cursor = id;
            while (cursor is long key && nodes.TryGetValue(key, out var node) && seen.Add(key))
            {
                chain.Add(key);
                cursor = node.ParentId;
            }
            if (cursor is null)
            {
                chain.Reverse();
                paths[id] = chain.ToArray();
            }
        }
    }

    public IEnumerable<CategoryNode> VisibleNodes => paths.Keys.Select(id => nodes[id]);
    public bool Contains(long id) => paths.ContainsKey(id);

    public IReadOnlyList<CategoryNode> Path(long id) =>
        paths.TryGetValue(id, out var path)
            ? path.Select(key => nodes[key]).ToArray()
            : Array.Empty<CategoryNode>();

    public string PathString(long id) => string.Join("/", Path(id).Select(node => node.Name));
    public int Level(long id) => paths.TryGetValue(id, out var path) ? path.Length - 1 : -1;
    public bool IsDescendant(long id, long ancestor) =>
        id != ancestor && paths.TryGetValue(id, out var path) && path.Contains(ancestor);
    public bool CanReparent(long id, long? parent) =>
        Contains(id) && (parent is null || (Contains(parent.Value) && parent.Value != id && !IsDescendant(parent.Value, id)));
}
