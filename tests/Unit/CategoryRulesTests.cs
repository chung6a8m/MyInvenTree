using MyInvenTree.Core.Modules.Catalog.Categories;
using Xunit;

namespace MyInvenTree.UnitTests;

public sealed class CategoryRulesTests
{
    private static CategoryNode Node(long id, long? parent, string name) =>
        new(id, parent, name, "", false, null, null);

    [Fact]
    public void Graph_DerivesPathsAndRejectsHiddenAncestorsAndCycles()
    {
        var graph = new CategoryHierarchy(new[]
        {
            Node(1, null, "Root"), Node(2, 1, "Child"), Node(3, 2, "Grand"),
            Node(4, 99, "Hidden orphan"), Node(5, 4, "Hidden grand"),
            Node(6, 7, "Cycle A"), Node(7, 6, "Cycle B")
        });
        Assert.Equal(new long[] { 1, 2, 3 }, graph.VisibleNodes.Select(n => n.Id).OrderBy(x => x));
        Assert.Equal("Root/Child/Grand", graph.PathString(3));
        Assert.Equal(2, graph.Level(3));
        Assert.True(graph.IsDescendant(3, 1));
        Assert.False(graph.CanReparent(1, 3));
        Assert.False(graph.CanReparent(2, 2));
        Assert.True(graph.CanReparent(3, 1));
        Assert.True(graph.CanReparent(3, null));
        Assert.False(graph.CanReparent(3, 4));
    }

    [Fact]
    public void Duplicates_AreExactWithinParentIncludingRoot()
    {
        var nodes = new[] { Node(1, null, "Root"), Node(2, 1, "Child") };
        Assert.True(CategoryRules.DuplicateSibling(nodes, "Root", null));
        Assert.False(CategoryRules.DuplicateSibling(nodes, "root", null));
        Assert.False(CategoryRules.DuplicateSibling(nodes, "Root", null, 1));
        Assert.True(CategoryRules.DuplicateSibling(nodes, "Child", 1));
        Assert.False(CategoryRules.DuplicateSibling(nodes, "Child", 9));
    }

    [Fact]
    public void Scope_RejectsUnsafeDeleteStructuralAndIdentifiers()
    {
        Assert.False(CategoryRules.IsValidId(0));
        Assert.True(CategoryRules.IsValidId(CategoryRules.MaxId));
        Assert.False(CategoryRules.IsValidId(CategoryRules.MaxId + 1));
        Assert.False(CategoryRules.IsValidName("  "));
        Assert.False(CategoryRules.IsValidName(new string('a', 101)));
        Assert.True(CategoryRules.IsValidName("Part Category"));
        Assert.False(CategoryRules.MayBeStructural(true, true));
        Assert.True(CategoryRules.MayBeStructural(true, false));
        Assert.True(CategoryRules.MayDelete(false, false, false, false));
        Assert.False(CategoryRules.MayDelete(true, false, false, false));
        Assert.False(CategoryRules.MayDelete(false, true, false, false));
        Assert.False(CategoryRules.MayDelete(false, false, true, false));
        Assert.False(CategoryRules.MayDelete(false, false, false, true));
    }
}
