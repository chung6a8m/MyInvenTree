namespace MyInvenTree.Infrastructure.Persistence;

// Persistence skeleton only. A future dispatcher owns retry and delivery semantics.
public sealed class OutboxMessage
{
    public required Guid Id { get; init; }
    public string State { get; set; } = "pending";
    public required string Payload { get; init; }
    public required DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset? ProcessedAtUtc { get; set; }
}
