using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MyInvenTree.Infrastructure.Persistence;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace MyInvenTree.IntegrationTests;

// SQL probes intentionally use the stable proposed physical names rather than depend on
// not-yet-written entity types, so the preimplementation RED build is independent.
public sealed class CategoryPersistenceTests
{
    private const string P1 = "20261214183100_CatalogPartRead";
    private static PostgreSqlContainer Container() => new PostgreSqlBuilder("postgres:17-bookworm")
        .WithDatabase("myinventree").WithUsername("myinventree").WithPassword(Guid.NewGuid().ToString("N")).Build();
    private static MyInvenTreeDbContext Context(string connection) =>
        new(new DbContextOptionsBuilder<MyInvenTreeDbContext>().UseNpgsql(connection).Options);

    [Fact]
    public async Task PopulatedP1Upgrade_PreservesPartIdsGrantsAndAdvancesIdentity()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = Container();
        await pg.StartAsync(ct);
        var connection = pg.GetConnectionString();
        await using (var db = Context(connection))
        {
            await db.GetService<IMigrator>().MigrateAsync(P1, ct);
            // This raw insert represents a populated pre-P2 database, even after the
            // current EF model has a CategoryId property the old schema does not have.
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO catalog_parts(id,name,description,active,assembly,component,purchaseable,salable,
                    testable,trackable,virtual,consumable,is_template,locked,default_expiry,minimum_stock,maximum_stock)
                VALUES (701,'P1 retained','P1 data',TRUE,FALSE,TRUE,TRUE,FALSE,FALSE,FALSE,FALSE,FALSE,FALSE,FALSE,0,0,0)
                """, ct);
            db.AuthUsers.Add(new AuthUser { Id = 51, Username = "p1", NormalizedUsername = "P1",
                DisplayName = "P1", Email = "p1@example.invalid", PasswordHash = "synthetic-not-for-login" });
            await db.SaveChangesAsync(ct);
            db.AuthPermissionGrants.Add(new AuthPermissionGrant { AccountId = 51, Resource = "part",
                Action = "view", ResourceId = "701" });
            await db.SaveChangesAsync(ct);
        }
        await using (var db = Context(connection))
        {
            await db.Database.MigrateAsync(ct);
            await db.Database.MigrateAsync(ct);
            Assert.Empty(await db.Database.GetPendingMigrationsAsync(ct));
            Assert.False(db.Database.HasPendingModelChanges());
            var retained = await db.CatalogParts.SingleAsync(x => x.Id == 701, ct);
            Assert.Equal("P1 retained", retained.Name);
            Assert.Equal("P1 data", retained.Description);
            Assert.True(await db.AuthPermissionGrants.AnyAsync(g => g.AccountId == 51 &&
                g.Resource == "part" && g.Action == "view" && g.ResourceId == "701", ct));
            await using var sql = new NpgsqlConnection(connection);
            await sql.OpenAsync(ct);
            Assert.Equal(DBNull.Value, await Scalar(sql, "SELECT category_id FROM catalog_parts WHERE id = 701", ct));
            var next = new CatalogPart { Name = "new after upgrade" };
            db.CatalogParts.Add(next);
            await db.SaveChangesAsync(ct);
            Assert.True(next.Id > 701, "The populated upgrade must advance the Part identity sequence.");
        }
    }

    [Fact]
    public async Task DatabaseConstraints_RejectOrphanDuplicateAndUnsafeIdentity()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = Container();
        await pg.StartAsync(ct);
        var connection = pg.GetConnectionString();
        await using (var db = Context(connection))
        {
            await db.Database.MigrateAsync(ct);
            Assert.False(db.Database.HasPendingModelChanges());
        }
        await using var sql = new NpgsqlConnection(connection);
        await sql.OpenAsync(ct);
        var root = Assert.IsType<long>(await Scalar(sql, """
            INSERT INTO catalog_categories(name,description,structural) VALUES ('Root','',FALSE) RETURNING id
            """, ct));
        var second = Assert.IsType<long>(await Scalar(sql, """
            INSERT INTO catalog_categories(name,description,structural) VALUES ('root','',FALSE) RETURNING id
            """, ct));
        Assert.NotEqual(root, second);
        await Reject(sql, """
            INSERT INTO catalog_categories(name,description,structural) VALUES ('Root','',FALSE)
            """, PostgresErrorCodes.UniqueViolation, ct);
        await Execute(sql, $"INSERT INTO catalog_categories(name,description,structural,parent_id) VALUES ('Child','',FALSE,{root})", ct);
        await Execute(sql, $"INSERT INTO catalog_categories(name,description,structural,parent_id) VALUES ('Child','',FALSE,{second})", ct);
        await Reject(sql, $"INSERT INTO catalog_categories(name,description,structural,parent_id) VALUES ('Child','',FALSE,{root})",
            PostgresErrorCodes.UniqueViolation, ct);
        await Reject(sql, "INSERT INTO catalog_categories(name,description,structural,parent_id) VALUES ('Orphan','',FALSE,9007199254740991)",
            PostgresErrorCodes.ForeignKeyViolation, ct);
        await Reject(sql, $"DELETE FROM catalog_categories WHERE id={root}", PostgresErrorCodes.ForeignKeyViolation, ct);
        await Reject(sql, "INSERT INTO catalog_categories(id,name,description,structural) VALUES (9007199254740992,'Unsafe','',FALSE)",
            PostgresErrorCodes.CheckViolation, ct);
        Assert.Equal(4L, await Scalar(sql, "SELECT COUNT(*) FROM catalog_categories", ct));
    }

    private static async Task<object?> Scalar(NpgsqlConnection connection, string query, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(query, connection);
        return await cmd.ExecuteScalarAsync(ct);
    }
    private static async Task Execute(NpgsqlConnection connection, string query, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(query, connection);
        await cmd.ExecuteNonQueryAsync(ct);
    }
    private static async Task Reject(NpgsqlConnection connection, string query, string code, CancellationToken ct)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => Execute(connection, query, ct));
        Assert.Equal(code, error.SqlState);
    }
}
