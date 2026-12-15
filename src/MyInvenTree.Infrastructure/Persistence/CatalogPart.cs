namespace MyInvenTree.Infrastructure.Persistence;

// P1 selected Part edit-read foundation. P2 extends this entity with real
// relations, constraints and write use cases; no synthetic rows are seeded in production.
public sealed class CatalogPart
{
    public long Id { get; set; }
    public required string Name { get; set; }
    public long? CategoryId { get; set; }
    public string Description { get; set; } = "";
    public string? InternalPartNumber { get; set; }
    public string? Revision { get; set; }
    public string? Units { get; set; } = "";
    public string? Keywords { get; set; }
    public string? Link { get; set; }
    public bool Active { get; set; } = true;
    public bool Assembly { get; set; }
    public bool Component { get; set; } = true;
    public bool Purchaseable { get; set; } = true;
    public bool Salable { get; set; }
    public bool Testable { get; set; }
    public bool Trackable { get; set; }
    public bool Virtual { get; set; }
    public bool Consumable { get; set; }
    public bool IsTemplate { get; set; }
    public bool Locked { get; set; }
    public long DefaultExpiry { get; set; }
    public decimal MinimumStock { get; set; }
    public decimal MaximumStock { get; set; }
    public DateOnly? CreationDate { get; set; }
}
