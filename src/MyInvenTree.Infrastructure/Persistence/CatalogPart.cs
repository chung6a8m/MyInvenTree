namespace MyInvenTree.Infrastructure.Persistence;

// Canonical Part persistence row, shared by P1 and P2. Stock and future related
// resources are separate; all catalog mutations use the shared lock protocol.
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
