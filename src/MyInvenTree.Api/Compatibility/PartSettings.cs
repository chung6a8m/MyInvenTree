using MyInvenTree.Core.Modules.Catalog.Parts;
using System.Text.RegularExpressions;

namespace MyInvenTree.Api.Compatibility;

// Startup-scoped policy, deliberately no public settings mutation. All Part
// writers in one deployment must use the same configuration. A switch from
// allow-duplicate to unique must be preceded by a data audit.
internal sealed class PartSettings
{
    public bool AllowDuplicateIpn { get; set; } = true;
    public bool AllowEditIpn { get; set; } = true;
    public bool EnableRevision { get; set; } = true;
    public bool EnableLocking { get; set; } = true;
    public string IpnRegex { get; set; } = "";
    public bool IsValid()
    {
        if (IpnRegex is null || IpnRegex.Length > 512) return false;
        try { _ = new Regex(IpnRegex, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)); return true; }
        catch (ArgumentException) { return false; }
    }
}
