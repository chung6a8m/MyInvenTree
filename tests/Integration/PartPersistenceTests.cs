using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MyInvenTree.Infrastructure.Persistence;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace MyInvenTree.IntegrationTests;

public sealed class PartPersistenceTests
{
    private const string Prior = "20261215034300_CatalogCategoryHierarchy";
    private static PostgreSqlContainer Container() => new PostgreSqlBuilder("postgres:17-bookworm")
        .WithDatabase("myinventree").WithUsername("myinventree").WithPassword(Guid.NewGuid().ToString("N")).Build();
    private static MyInvenTreeDbContext Context(string connection) =>
        new(new DbContextOptionsBuilder<MyInvenTreeDbContext>().UseNpgsql(connection).Options);

    private static CatalogPart Part(string name, string? ipn, string? revision) =>
        new() { Name = name, InternalPartNumber = ipn, Revision = revision };

    private static async Task Reject(string connection, CatalogPart part, string code, string constraint, CancellationToken ct)
    {
        await using var db = Context(connection);
        db.CatalogParts.Add(part);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(ct));
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(code, postgres.SqlState);
        Assert.Equal(constraint, postgres.ConstraintName);
    }

    [Fact]
    public async Task TupleConstraint_PreservesCaseNullBlankAndDefaultDuplicateIpn()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = Container();
        await pg.StartAsync(ct);
        var connection = pg.GetConnectionString();
        await using (var db = Context(connection))
        {
            Assert.False(db.Database.HasPendingModelChanges());
            await db.Database.MigrateAsync(ct);
            db.CatalogParts.AddRange(Part("Name", "IPN", "A"), Part("name", "IPN", "A"),
                Part("Name", "ipn", "A"), Part("Different", "IPN", "A"),
                Part("Blank", "", ""), Part("Null", "", null), Part("Null", "", null),
                Part("Legacy null IPN", null, "A"), Part("Legacy null IPN", null, "A"));
            await db.SaveChangesAsync(ct);
        }
        await Reject(connection, Part("Name", "IPN", "A"), PostgresErrorCodes.UniqueViolation, "ux_catalog_parts_name_ipn_revision", ct);
        await Reject(connection, Part("Blank", "", ""), PostgresErrorCodes.UniqueViolation, "ux_catalog_parts_name_ipn_revision", ct);
        await Reject(connection, Part("   ", "", ""), PostgresErrorCodes.CheckViolation, "ck_catalog_parts_name", ct);
        var negative = Part("Negative", "", "");
        negative.MinimumStock = -1;
        await Reject(connection, negative, PostgresErrorCodes.CheckViolation, "ck_catalog_parts_thresholds", ct);
        await using var verify = Context(connection);
        Assert.Equal(9, await verify.CatalogParts.CountAsync(ct));
    }

    [Fact]
    public async Task PopulatedUpgradeAndDowngrade_PreserveRowsGrantsAndSequence()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = Container();
        await pg.StartAsync(ct);
        var connection = pg.GetConnectionString();
        await using (var db = Context(connection))
        {
            await db.GetService<IMigrator>().MigrateAsync(Prior, ct);
            var part = Part("Legacy Part", null, null);
            part.Id = 701;
            db.CatalogParts.Add(part);
            db.AuthUsers.Add(new AuthUser { Id = 51, Username = "p2", NormalizedUsername = "P2",
                DisplayName = "P2", Email = "p2@example.invalid", PasswordHash = "synthetic-not-for-login" });
            await db.SaveChangesAsync(ct);
            db.AuthPermissionGrants.Add(new AuthPermissionGrant { AccountId = 51, Resource = "part", Action = "view", ResourceId = "701" });
            await db.SaveChangesAsync(ct);
        }
        await using (var db = Context(connection))
        {
            await db.Database.MigrateAsync(ct);
            await db.Database.MigrateAsync(ct);
            Assert.Empty(await db.Database.GetPendingMigrationsAsync(ct));
            Assert.False(db.Database.HasPendingModelChanges());
            var retained = await db.CatalogParts.SingleAsync(x => x.Id == 701, ct);
            Assert.Equal("Legacy Part", retained.Name);
            Assert.Null(retained.InternalPartNumber);
            Assert.Null(retained.Revision);
            Assert.True(await db.AuthPermissionGrants.AnyAsync(g => g.AccountId == 51 && g.Resource == "part" && g.ResourceId == "701", ct));
            var created = Part("After upgrade", "", "");
            db.CatalogParts.Add(created);
            await db.SaveChangesAsync(ct);
            Assert.True(created.Id > 701);
            await db.GetService<IMigrator>().MigrateAsync(Prior, ct);
        }
        await using (var db = Context(connection))
        {
            Assert.Equal(2, await db.CatalogParts.CountAsync(ct));
            Assert.Equal(1, await db.AuthPermissionGrants.CountAsync(ct));
            await db.Database.MigrateAsync(ct);
            Assert.Equal(2, await db.CatalogParts.CountAsync(ct));
        }
    }

    [Fact]
    public async Task ConflictingLegacyTuple_UpgradeFailsWithoutDiscardingRows()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = Container();
        await pg.StartAsync(ct);
        var connection = pg.GetConnectionString();
        await using (var db = Context(connection))
        {
            await db.GetService<IMigrator>().MigrateAsync(Prior, ct);
            db.CatalogParts.AddRange(Part("Conflict", "IPN", "A"), Part("Conflict", "IPN", "A"));
            await db.SaveChangesAsync(ct);
            var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.MigrateAsync(ct));
            Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
        }
        await using var verify = Context(connection);
        Assert.Equal(2, await verify.CatalogParts.CountAsync(ct));
        Assert.Equal(Prior, (await verify.Database.GetAppliedMigrationsAsync(ct)).Last());
    }
}
