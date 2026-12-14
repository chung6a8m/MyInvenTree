using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using MyInvenTree.Infrastructure.Persistence;
using Testcontainers.PostgreSql;
using Xunit;

namespace MyInvenTree.IntegrationTests;

public sealed class DatabaseMigrationTests
{
    private const string Database = "myinventree";
    private const string Username = "myinventree";

    // Each test owns a disposable PostgreSQL instance with a random host port and password.
    private static PostgreSqlContainer CreatePostgres() =>
        new PostgreSqlBuilder("postgres:17-bookworm")
            .WithDatabase(Database)
            .WithUsername(Username)
            .WithPassword(Guid.NewGuid().ToString("N"))
            .Build();

    private static MyInvenTreeDbContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<MyInvenTreeDbContext>()
            .UseNpgsql(connectionString).Options);

    private static OutboxMessage NewMessage(Guid id) => new()
    {
        Id = id,
        Payload = """{"kind":"synthetic","quantity":2}""",
        CreatedAtUtc = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero)
    };

    [Fact]
    public async Task FreshDatabase_MigratesTwiceWithoutError()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = CreatePostgres();
        await postgres.StartAsync(ct);

        // Exercise the actual API registration, not only a test-only DbContext.
        using var factory = new WebApplicationFactory<Program>();
        using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:MyInvenTree"] = postgres.GetConnectionString()
                })));

        var id = Guid.NewGuid();
        string[] applied;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            Assert.NotEmpty(db.Database.GetMigrations());
            Assert.False(db.Database.HasPendingModelChanges());
            Assert.Empty(await db.Database.GetAppliedMigrationsAsync(ct));
            await db.Database.MigrateAsync(ct);
            applied = (await db.Database.GetAppliedMigrationsAsync(ct)).ToArray();
            Assert.Equal(db.Database.GetMigrations().ToArray(), applied);
            Assert.Empty(await db.Database.GetPendingMigrationsAsync(ct));

            db.OutboxMessages.Add(NewMessage(id));
            await db.SaveChangesAsync(ct);
        }

        // A new context must neither reapply migrations nor lose committed data.
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            await db.Database.MigrateAsync(ct);
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync(ct)).ToArray());
            Assert.Empty(await db.Database.GetPendingMigrationsAsync(ct));
            var saved = await db.OutboxMessages.SingleAsync(ct);
            Assert.Equal(id, saved.Id);
            Assert.Equal("pending", saved.State);
            Assert.Equal(NewMessage(id).CreatedAtUtc, saved.CreatedAtUtc);
        }
    }

    [Fact]
    public async Task DuplicateOutboxId_IsRejected()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = CreatePostgres();
        await postgres.StartAsync(ct);
        var connectionString = postgres.GetConnectionString();
        var id = Guid.NewGuid();

        await using (var db = CreateContext(connectionString))
        {
            await db.Database.MigrateAsync(ct);
            db.OutboxMessages.Add(NewMessage(id));
            await db.SaveChangesAsync(ct);
        }

        // Separate change trackers ensure PostgreSQL, not EF tracking, rejects the duplicate.
        await AssertDuplicateRejectedAsync(connectionString, id, ct);
        await using var verification = CreateContext(connectionString);
        Assert.Equal(id, (await verification.OutboxMessages.SingleAsync(ct)).Id);
    }

    [Fact]
    public async Task SyntheticBackup_RestoresSchemaDataAndConstraint()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = CreatePostgres();
        await postgres.StartAsync(ct);
        var source = postgres.GetConnectionString();
        var message = NewMessage(Guid.NewGuid());
        message.State = "processed";
        message.ProcessedAtUtc = message.CreatedAtUtc.AddMinutes(1);
        string[] applied;

        await using (var db = CreateContext(source))
        {
            await db.Database.MigrateAsync(ct);
            db.OutboxMessages.Add(message);
            await db.SaveChangesAsync(ct);
            applied = (await db.Database.GetAppliedMigrationsAsync(ct)).ToArray();
            Assert.NotEmpty(applied);
        }

        // Restore into a different disposable PostgreSQL instance, not the source cluster.
        const string dump = "/tmp/myinventree-synthetic.dump";
        await RunAsync(postgres, ct, "pg_dump", "-U", Username, "-d", Database,
            "--format=custom", "--file=" + dump);
        var archive = await postgres.ReadFileAsync(dump, ct);
        Assert.NotEmpty(archive);

        await using var destination = CreatePostgres();
        await destination.StartAsync(ct);
        var restored = destination.GetConnectionString();
        await using (var db = CreateContext(restored))
        {
            Assert.Empty(await db.Database.GetAppliedMigrationsAsync(ct));
        }

        // No EF migration is applied to the destination before restore.
        await destination.CopyAsync(archive, dump, ct: ct);
        await RunAsync(destination, ct, "pg_restore", "-U", Username, "-d", Database,
            "--exit-on-error", "--no-owner", "--no-privileges", dump);
        await using (var db = CreateContext(restored))
        {
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync(ct)).ToArray());
            Assert.Empty(await db.Database.GetPendingMigrationsAsync(ct));
            var saved = await db.OutboxMessages.SingleAsync(ct);
            Assert.Equal(message.Id, saved.Id);
            Assert.Equal(message.State, saved.State);
            Assert.Equal(message.CreatedAtUtc, saved.CreatedAtUtc);
            Assert.Equal(message.ProcessedAtUtc, saved.ProcessedAtUtc);
            using var payload = System.Text.Json.JsonDocument.Parse(saved.Payload);
            Assert.Equal("synthetic", payload.RootElement.GetProperty("kind").GetString());
            Assert.Equal(2, payload.RootElement.GetProperty("quantity").GetInt32());
        }

        await AssertDuplicateRejectedAsync(restored, message.Id, ct);
        await using var verification = CreateContext(restored);
        Assert.Equal(message.Id, (await verification.OutboxMessages.SingleAsync(ct)).Id);
    }

    private static async Task AssertDuplicateRejectedAsync(string connectionString, Guid id, CancellationToken ct)
    {
        await using var db = CreateContext(connectionString);
        db.OutboxMessages.Add(NewMessage(id));
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(ct));
        var postgresError = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgresError.SqlState);
        Assert.Equal("pk_outbox_messages", postgresError.ConstraintName);
    }

    private static async Task RunAsync(PostgreSqlContainer postgres, CancellationToken ct, params string[] command)
    {
        var result = await postgres.ExecAsync(command, ct);
        Assert.True(result.ExitCode == 0, $"{command[0]} failed: {result.Stderr}");
    }
}
