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
if (args is ["verify-task12", var rawId])
{
    if (!long.TryParse(rawId, out var pk) || pk <= 42)
        throw new InvalidOperationException("Expected generated test Part ID.");
    var part = await db.CatalogParts.AsNoTracking().SingleAsync(p => p.Id == pk);
    if (part.Name != "Task12 browser renamed" || part.Description != "Task12 persisted from React")
        throw new InvalidOperationException("Persisted Part does not match the browser mutation.");
    var actor = await db.AuthUsers.SingleAsync(u => u.Username == "task9-editor");
    var resourceId = pk.ToString(System.Globalization.CultureInfo.InvariantCulture);
    var actions = await db.AuthPermissionGrants.Where(g => g.AccountId == actor.Id && g.Resource == "part" &&
        g.ResourceId == resourceId).Select(g => g.Action).OrderBy(a => a).ToArrayAsync();
    if (!actions.SequenceEqual(new[] { "change", "view" }))
        throw new InvalidOperationException("Unexpected creator grants.");
    if (!await db.CatalogAuditEvents.AnyAsync(a => a.Resource == "part" && a.ResourceId == resourceId && a.Operation == "create") ||
        !await db.CatalogAuditEvents.AnyAsync(a => a.Resource == "part" && a.ResourceId == resourceId && a.Operation == "update"))
        throw new InvalidOperationException("Missing transactional Part audit.");
    Console.WriteLine("Task 12 browser Part database and grant state verified.");
    return;
}
if (args is not ["seed"])
    throw new InvalidOperationException("Specify seed, expire or verify-task12.");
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
var roots = new[] {
    new CatalogCategory { Name = "Task11 visible root" },
    new CatalogCategory { Name = "Task11 destination" },
    new CatalogCategory { Name = "Task11 deletable" },
    new CatalogCategory { Name = "Task11 hidden root" }
};
db.CatalogCategories.AddRange(roots);
await db.SaveChangesAsync();
foreach (var username in new[] { "task11-editor", "task11-reader" })
{
    var actor = new AuthUser { Username = username, NormalizedUsername = username.ToUpperInvariant(),
        DisplayName = username, Email = username + "@example.invalid", PasswordHash = "" };
    actor.PasswordHash = hasher.HashPassword(actor, password);
    db.AuthUsers.Add(actor);
    await db.SaveChangesAsync();
    var editor = username == "task11-editor";
    foreach (var action in editor ? new[] { "view", "add", "change", "delete" } : new[] { "view" })
        db.AuthPermissionGrants.Add(new AuthPermissionGrant { AccountId = actor.Id, Resource = "partcategory", Action = action });
    foreach (var category in editor ? roots.AsEnumerable() : roots.Take(1))
        foreach (var action in editor ? new[] { "view", "change", "delete" } : new[] { "view" })
            db.AuthPermissionGrants.Add(new AuthPermissionGrant { AccountId = actor.Id, Resource = "partcategory", Action = action,
                ResourceId = category.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) });
}
// Task 12 read-only actor has only the explicit visible Part grant.
var reader = new AuthUser { Username = "task12-reader", NormalizedUsername = "TASK12-READER",
    DisplayName = "Task 12 reader", Email = "task12-reader@example.invalid", PasswordHash = "" };
reader.PasswordHash = hasher.HashPassword(reader, password);
db.AuthUsers.Add(reader);
await db.SaveChangesAsync();
db.AuthPermissionGrants.AddRange(
    new AuthPermissionGrant { AccountId = reader.Id, Resource = "part", Action = "view" },
    new AuthPermissionGrant { AccountId = reader.Id, Resource = "part", Action = "view", ResourceId = "42" });
// Explicit test seed IDs are installed after migrations; realign identity without
// resetting any high-water mark, so browser-created IDs follow legacy 42.
await db.Database.ExecuteSqlRawAsync("""
    SELECT setval(pg_get_serial_sequence('catalog_parts','id'),
        GREATEST(COALESCE((SELECT max(id) FROM catalog_parts), 1), (SELECT last_value FROM catalog_parts_id_seq)),
        EXISTS (SELECT 1 FROM catalog_parts) OR (SELECT is_called FROM catalog_parts_id_seq));
    """);
await db.SaveChangesAsync();
await transaction.CommitAsync();
Console.WriteLine("Synthetic Task 9 database seeded.");
