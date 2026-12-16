namespace MyInvenTree.Infrastructure.Persistence;

public sealed class CatalogCategoryParameterTemplate
{
    public long Id { get; set; }
    public long CategoryId { get; set; }
    public long TemplateId { get; set; }
    public string DefaultValue { get; set; } = "";
}
