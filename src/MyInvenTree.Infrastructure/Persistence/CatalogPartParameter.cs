namespace MyInvenTree.Infrastructure.Persistence;

// Typed Part ownership; never use an arbitrary model type / model ID pair.
public sealed class CatalogPartParameter
{
    public long Id { get; set; }
    public long PartId { get; set; }
    public long TemplateId { get; set; }
    public string Data { get; set; } = "";
    public string NormalizedData { get; private set; } = null!;
    public decimal? DataNumeric { get; set; }
    public string Note { get; set; } = "";
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public long? UpdatedById { get; set; }
}
