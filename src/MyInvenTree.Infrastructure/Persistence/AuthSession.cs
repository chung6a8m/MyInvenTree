using System.Text.Json.Serialization;

namespace MyInvenTree.Infrastructure.Persistence;

// Anonymous sessions also exist so pre-login CSRF is bound to a server-side record.
public sealed class AuthSession
{
    [JsonIgnore]
    public required string SessionKeyHash { get; init; }
    [JsonIgnore]
    public required string CsrfTokenHash { get; init; }
    public long? AccountId { get; init; }
    [JsonIgnore]
    public AuthUser? Account { get; init; }
    public required DateTimeOffset CreatedAtUtc { get; init; }
    public required DateTimeOffset ExpiresAtUtc { get; init; }
    public DateTimeOffset? AuthenticatedAtUtc { get; init; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
}
