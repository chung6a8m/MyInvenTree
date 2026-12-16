namespace MyInvenTree.Infrastructure.Persistence;

/// <summary>P2 Company scalar data. Sourcing relationships are introduced by Task 15 with restrictive foreign keys.</summary>
public sealed class CatalogCompany
{
    public long Id { get; set; }
    public required string Name { get; set; }
    public string Description { get; set; } = "";
    public string Website { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? Email { get; set; } = "";
    public string Contact { get; set; } = "";
    public string Link { get; set; } = "";
    public bool Active { get; set; } = true;
    public bool IsSupplier { get; set; } = true;
    public bool IsManufacturer { get; set; }
    public bool IsCustomer { get; set; }
    public bool IsInternal { get; set; }
    public string Currency { get; set; } = "USD";
    public string TaxId { get; set; } = "";
}
