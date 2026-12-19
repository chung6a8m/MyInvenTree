namespace MyInvenTree.Infrastructure.Persistence;

public sealed class CatalogManufacturerPart
{
    public long Id { get; set; }
    public long PartId { get; set; }
    public long? ManufacturerId { get; set; }
    public string? Mpn { get; set; }
    public string? Description { get; set; }
    public string? Link { get; set; }
}
