namespace MyInvenTree.Infrastructure.Persistence;

// Only Part parameters are supported in Task 13; the wire model type is derived.
public sealed class CatalogParameterTemplate
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string NormalizedName { get; private set; } = null!;
    public string Description { get; set; } = "";
    public string Units { get; set; } = "";
    public string Choices { get; set; } = "";
    public bool Checkbox { get; set; }
    public int UniqueMode { get; set; }
    public bool Enabled { get; set; } = true;
}
