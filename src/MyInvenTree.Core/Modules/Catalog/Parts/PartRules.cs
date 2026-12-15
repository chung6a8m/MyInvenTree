using System.Text.RegularExpressions;
using MyInvenTree.Core.Modules.Catalog.Categories;

namespace MyInvenTree.Core.Modules.Catalog.Parts;

/// <summary>Selected Part rules. Physical unit conversion is not implemented.
/// The stage allowlist covers the captured unit spellings only.</summary>
public static class PartRules
{
    public const decimal MaxThreshold = 9999999999999.999999m;
    public static bool ValidThreshold(decimal value) =>
        value >= 0 && value <= MaxThreshold && decimal.Round(value, 6) == value;
    public static bool ValidText(string? value, int max) =>
        value is null || (!value.Contains('\0') && CategoryRules.Fits(value, max));
    // Exact spellings accepted by the 52-case pinned upstream supplemental
    // capture. No inference of aliases, conversions, custom units, or Pint.
    public static bool ValidUnit(string? unit) => unit is null or "" or
        "piece" or "each" or "ea" or "pcs" or "dozen" or "dz" or
        "m" or "cm" or "mm" or "kg" or "g" or "mg" or "L" or "mL" or
        "s" or "A" or "V" or "ohm" or "R" or "F" or "Hz" or "W" or
        "µF" or "m/s" or "kg/m^3";
    public static bool ValidLink(string? link) => string.IsNullOrEmpty(link) ||
        (Uri.TryCreate(link, UriKind.Absolute, out var url) && url.Scheme is "http" or "https" &&
            !string.IsNullOrEmpty(url.Host) && string.IsNullOrEmpty(url.UserInfo));
    public static bool MayDelete(bool active, bool locked, bool lockingEnabled) =>
        !active && (!locked || !lockingEnabled);
    public static bool DuplicateTuple(string name, string? ipn, string? revision,
        string otherName, string? otherIpn, string? otherRevision) =>
        ipn is not null && revision is not null && otherIpn is not null && otherRevision is not null &&
        name == otherName && ipn == otherIpn && revision == otherRevision;
    public static bool ValidIpn(string? value, string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return true;
        try { return Regex.IsMatch(value ?? "", pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)); }
        catch (ArgumentException) { return false; }
        catch (RegexMatchTimeoutException) { return false; }
    }
}
