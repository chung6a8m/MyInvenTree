using Microsoft.EntityFrameworkCore;

namespace MyInvenTree.Infrastructure.Persistence;

public sealed class MyInvenTreeDbContext(DbContextOptions<MyInvenTreeDbContext> options)
    : DbContext(options)
{
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<AuthUser> AuthUsers => Set<AuthUser>();
    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();
    public DbSet<AuthPermissionGrant> AuthPermissionGrants => Set<AuthPermissionGrant>();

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

        var user = modelBuilder.Entity<AuthUser>();
        user.ToTable("auth_users");
        user.HasKey(x => x.Id).HasName("pk_auth_users");
        user.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        user.Property(x => x.Username).HasColumnName("username").HasMaxLength(150).IsRequired();
        user.Property(x => x.NormalizedUsername).HasColumnName("normalized_username").HasMaxLength(150).IsRequired();
        user.Property(x => x.DisplayName).HasColumnName("display_name").HasMaxLength(300).IsRequired();
        user.Property(x => x.Email).HasColumnName("email").HasMaxLength(320).IsRequired();
        user.Property(x => x.PasswordHash).HasColumnName("password_hash").HasMaxLength(1024).IsRequired();
        user.Property(x => x.IsActive).HasColumnName("is_active");
        user.Property(x => x.IsStaff).HasColumnName("is_staff");
        user.Property(x => x.IsSuperuser).HasColumnName("is_superuser");
        user.HasIndex(x => x.NormalizedUsername).IsUnique().HasDatabaseName("ux_auth_users_normalized_username");

        var session = modelBuilder.Entity<AuthSession>();
        session.ToTable("auth_sessions");
        session.HasKey(x => x.SessionKeyHash).HasName("pk_auth_sessions");
        session.Property(x => x.SessionKeyHash).HasColumnName("session_key_hash").HasMaxLength(64).ValueGeneratedNever();
        session.Property(x => x.CsrfTokenHash).HasColumnName("csrf_token_hash").HasMaxLength(64).IsRequired();
        session.Property(x => x.AccountId).HasColumnName("account_id");
        session.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
        session.Property(x => x.ExpiresAtUtc).HasColumnName("expires_at_utc");
        session.Property(x => x.AuthenticatedAtUtc).HasColumnName("authenticated_at_utc");
        session.Property(x => x.RevokedAtUtc).HasColumnName("revoked_at_utc");
        session.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId)
            .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_auth_sessions_auth_users");
        session.HasIndex(x => x.AccountId).HasDatabaseName("ix_auth_sessions_account_id");
        session.HasIndex(x => x.ExpiresAtUtc).HasDatabaseName("ix_auth_sessions_expires_at_utc");

        var grant = modelBuilder.Entity<AuthPermissionGrant>();
        grant.ToTable("auth_permission_grants");
        grant.HasKey(x => new { x.AccountId, x.Resource, x.Action, x.ResourceId }).HasName("pk_auth_permission_grants");
        grant.Property(x => x.AccountId).HasColumnName("account_id");
        grant.Property(x => x.Resource).HasColumnName("resource").HasMaxLength(128);
        grant.Property(x => x.Action).HasColumnName("action").HasMaxLength(32);
        grant.Property(x => x.ResourceId).HasColumnName("resource_id").HasMaxLength(128);
        grant.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId)
            .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_auth_permission_grants_auth_users");
    }
}
