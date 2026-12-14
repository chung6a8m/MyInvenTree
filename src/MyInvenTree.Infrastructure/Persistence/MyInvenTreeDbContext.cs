using Microsoft.EntityFrameworkCore;

namespace MyInvenTree.Infrastructure.Persistence;

public sealed class MyInvenTreeDbContext(DbContextOptions<MyInvenTreeDbContext> options)
    : DbContext(options)
{
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var outbox = modelBuilder.Entity<OutboxMessage>();
        outbox.ToTable("outbox_messages");
        outbox.HasKey(message => message.Id).HasName("pk_outbox_messages");
        outbox.Property(message => message.Id).HasColumnName("id").ValueGeneratedNever();
        outbox.Property(message => message.State).HasColumnName("state").HasMaxLength(32).IsRequired();
        outbox.Property(message => message.Payload).HasColumnName("payload").HasColumnType("jsonb").IsRequired();
        outbox.Property(message => message.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
        outbox.Property(message => message.ProcessedAtUtc).HasColumnName("processed_at_utc");
        outbox.HasIndex(message => new { message.State, message.CreatedAtUtc })
            .HasDatabaseName("ix_outbox_messages_state_created_at_utc");
    }
}
