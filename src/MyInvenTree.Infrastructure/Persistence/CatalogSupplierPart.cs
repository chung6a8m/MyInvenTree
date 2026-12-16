namespace MyInvenTree.Infrastructure.Persistence;

public sealed class CatalogSupplierPart
{
    public long Id { get; set; }
    public long PartId { get; set; }
    public long SupplierId { get; set; }
    public long? ManufacturerPartId { get; set; }
    public required string Sku { get; set; }
    public bool Active { get; set; } = true;
    public bool Primary { get; set; }
    public string? Description { get; set; }
    public string? Link { get; set; }
    public string? Packaging { get; set; }
    public string PackQuantity { get; set; } = "1";
    public decimal PackQuantityNative { get; set; } = 1m;
}
