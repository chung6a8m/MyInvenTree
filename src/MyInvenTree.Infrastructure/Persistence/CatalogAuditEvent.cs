namespace MyInvenTree.Infrastructure.Persistence;

// Append in the same transaction as the category or grant mutation. No bearer
// credentials or password hashes in audit details; actor IDs survive account removal.
public sealed class CatalogAuditEvent
{
    public long Id { get; set; }
    public long ActorId { get; init; }
    public long? RecipientId { get; init; }
    public required string Resource { get; init; }
    public required string ResourceId { get; init; }
    public required string Operation { get; init; }
    public string Detail { get; init; } = "{}";
    public DateTimeOffset CreatedAtUtc { get; init; }
}
