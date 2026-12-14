using System.Text.Json.Serialization;

namespace MyInvenTree.Infrastructure.Persistence;

public sealed class AuthPermissionGrant
{
    public required long AccountId { get; init; }
    [JsonIgnore]
    public AuthUser Account { get; init; } = null!;
    public required string Resource { get; init; }
    public required string Action { get; init; }
    // Empty string represents a collection-level grant, never an object wildcard.
    public string ResourceId { get; init; } = "";
}
