namespace MyInvenTree.Api.Compatibility;

/// <summary>Server-owned, metadata-only configuration. No driver, device I/O, plugin
/// execution or label job is enabled by configuring a profile. No profiles by default.</summary>
public sealed class LabelMetadataSettings
{
    public long[] TemplateIds { get; set; } = [];
    public LabelMediaProfile[] Profiles { get; set; } = [];

    internal bool IsValid()
    {
        if (TemplateIds is null || Profiles is null ||
            (TemplateIds.Length == 0) != (Profiles.Length == 0) ||
            TemplateIds.Length > 128 || Profiles.Length > 128 ||
            TemplateIds.Any(x => x <= 0) || TemplateIds.Distinct().Count() != TemplateIds.Length)
            return false;
        return Profiles.All(p => p is not null && p.Id != Guid.Empty &&
            !string.IsNullOrWhiteSpace(p.Name) && p.Name.Length <= 100 &&
            p.MediaWidths is { Length: > 0 and <= 64 } &&
            p.MediaWidths.All(w => w is > 0 and <= 1000) &&
            p.MediaWidths.Distinct().Count() == p.MediaWidths.Length &&
            p.MediaWidths.Contains(p.DefaultWidth)) &&
            Profiles.Select(p => p.Id).Distinct().Count() == Profiles.Length;
    }
}

public sealed class LabelMediaProfile
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public int[] MediaWidths { get; set; } = [];
    public int DefaultWidth { get; set; }
}
