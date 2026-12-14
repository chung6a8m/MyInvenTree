using System.Text.Json.Serialization;

namespace MyInvenTree.Infrastructure.Persistence;

// Persistence entity, not a compatibility DTO. Provisioning and password verification
// belong to the authentication adapter; never return this entity from an endpoint.
public sealed class AuthUser
{
    public long Id { get; set; }
    public required string Username { get; init; }
    public required string NormalizedUsername { get; init; }
    public required string DisplayName { get; init; }
    public required string Email { get; init; }
    [JsonIgnore]
    public required string PasswordHash { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsStaff { get; set; }
    public bool IsSuperuser { get; set; }
}
