namespace MyInvenTree.Infrastructure.Persistence;

// Persistence row. The domain uses an adjacency list; paths/counts are projections,
// not duplicated mutable fields. Mutations must use CatalogWriteLocks.
public sealed class CatalogCategory
{
    public long Id { get; set; }
    public required string Name { get; set; }
    public string Description { get; set; } = "";
    public long? ParentId { get; set; }
    public bool Structural { get; set; }
    public string? DefaultKeywords { get; set; }
    public string? Icon { get; set; }
}
