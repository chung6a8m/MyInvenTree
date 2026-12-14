using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Infrastructure.Persistence;
using Npgsql;

// Standalone test-only executable; not referenced by the application or
// published with it. No provisioning/expiry HTTP endpoint or default password.
var connection = Environment.GetEnvironmentVariable("ConnectionStrings__MyInvenTree");
if (Environment.GetEnvironmentVariable("TASK9_ALLOW_TEST_SEED") != "1" ||
    string.IsNullOrWhiteSpace(connection))
    throw new InvalidOperationException("Isolated Task 9 runner only.");
var parsed = new NpgsqlConnectionStringBuilder(connection);
if (parsed.Host != "127.0.0.1" || parsed.Database != "myinventree_task9")
    throw new InvalidOperationException("Refusing to touch a non-Task-9 database.");
await using var db = new MyInvenTreeDbContext(
    new DbContextOptionsBuilder<MyInvenTreeDbContext>().UseNpgsql(connection).Options);
if (args is ["expire"])
{
    var actor = await db.AuthUsers.SingleAsync(x => x.Username == "task9-expired");
    var now = DateTimeOffset.UtcNow;
    var count = await db.AuthSessions.Where(x => x.AccountId == actor.Id &&
            x.RevokedAtUtc == null && x.ExpiresAtUtc > now)
        .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.ExpiresAtUtc, now.AddSeconds(-1)));
    if (count == 0) throw new InvalidOperationException("No live synthetic session to expire.");
    return;
}
if (args is not ["seed"])
    throw new InvalidOperationException("Specify seed or expire.");
var password = Environment.GetEnvironmentVariable("TASK9_TEST_PASSWORD");
if (password is null || password.Length < 32)
    throw new InvalidOperationException("A random runner-only password is required.");
if (await db.AuthUsers.AnyAsync() || await db.CatalogParts.AnyAsync() ||
    await db.AuthSessions.AnyAsync() || await db.OutboxMessages.AnyAsync())
    throw new InvalidOperationException("Task 9 requires a clean synthetic database.");
await using var transaction = await db.Database.BeginTransactionAsync();
var hasher = new PasswordHasher<AuthUser>();
db.CatalogParts.Add(new CatalogPart
{
    Id = 42, Name = "Task 9 persisted part",
    Description = "Persisted in PostgreSQL, not a fixture response",
    InternalPartNumber = "TASK9-42", Revision = "A", Units = "pcs",
    CreationDate = new DateOnly(2026, 1, 1)
});
foreach (var username in new[] { "task9-editor", "task9-restricted", "task9-expired" })
{
    var user = new AuthUser
    {
        Username = username, NormalizedUsername = username.ToUpperInvariant(),
        DisplayName = username, Email = username + "@example.invalid", PasswordHash = ""
    };
    user.PasswordHash = hasher.HashPassword(user, password);
    db.AuthUsers.Add(user);
    await db.SaveChangesAsync();
    if (username != "task9-editor") continue;
    foreach (var action in new[] { "view", "add", "change" })
        db.AuthPermissionGrants.Add(new AuthPermissionGrant { AccountId = user.Id, Resource = "part", Action = action });
    foreach (var action in new[] { "view", "change" })
        db.AuthPermissionGrants.Add(new AuthPermissionGrant { AccountId = user.Id, Resource = "part", Action = action, ResourceId = "42" });
    db.AuthPermissionGrants.Add(new AuthPermissionGrant { AccountId = user.Id, Resource = "label_metadata", Action = "view" });
}
await db.SaveChangesAsync();
await transaction.CommitAsync();
Console.WriteLine("Synthetic Task 9 database seeded.");
