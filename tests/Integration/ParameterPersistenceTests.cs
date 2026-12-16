using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MyInvenTree.Infrastructure.Persistence;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace MyInvenTree.IntegrationTests;

public sealed class ParameterPersistenceTests
{
    private const string Prior = "20261215054000_CatalogPartConstraints";
    private const string Current = "20261215103800_CatalogParameters";
    private const string Latest = "20261216120000_CatalogCompanies";
    private static PostgreSqlContainer Container() => new PostgreSqlBuilder("postgres:17-bookworm")
        .WithDatabase("myinventree").WithUsername("myinventree").WithPassword(Guid.NewGuid().ToString("N")).Build();
    private static MyInvenTreeDbContext Context(string connection) =>
        new(new DbContextOptionsBuilder<MyInvenTreeDbContext>().UseNpgsql(connection).Options);

    private static async Task Reject(string connection, object row, string state, string constraint, CancellationToken ct)
    {
        await using var db = Context(connection);
        db.Add(row);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(ct));
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(state, postgres.SqlState);
        Assert.Equal(constraint, postgres.ConstraintName);
    }

    [Fact]
    public async Task CleanMigration_TypedForeignKeysAndUniquenessConstraints()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = Container();
        await pg.StartAsync(ct);
        var connection = pg.GetConnectionString();
        long partId, categoryId, templateId, parameterId;
        await using (var db = Context(connection))
        {
            Assert.False(db.Database.HasPendingModelChanges());
            await db.Database.MigrateAsync(ct);
            Assert.Equal(Latest, (await db.Database.GetAppliedMigrationsAsync(ct)).Last());
            var category = new CatalogCategory { Name = "Parameters" };
            var template = new CatalogParameterTemplate { Name = "Length", Units = "mm" };
            db.AddRange(category, template);
            await db.SaveChangesAsync(ct);
            Assert.Equal("length", template.NormalizedName);
            categoryId = category.Id; templateId = template.Id;
            var part = new CatalogPart { Name = "Part", CategoryId = categoryId };
            db.Add(part);
            await db.SaveChangesAsync(ct);
            partId = part.Id;
            var parameter = new CatalogPartParameter { PartId = partId, TemplateId = templateId,
                Data = "10 MM", DataNumeric = 10m, UpdatedAtUtc = DateTimeOffset.UtcNow };
            db.AddRange(parameter, new CatalogCategoryParameterTemplate { CategoryId = categoryId, TemplateId = templateId });
            await db.SaveChangesAsync(ct);
            parameterId = parameter.Id;
            Assert.Equal("10 mm", parameter.NormalizedData);
        }
        await Reject(connection, new CatalogParameterTemplate { Name = "LENGTH" },
            PostgresErrorCodes.UniqueViolation, "ux_catalog_parameter_templates_normalized_name", ct);
        await Reject(connection, new CatalogParameterTemplate { Name = "Bad unique", UniqueMode = 3 },
            PostgresErrorCodes.CheckViolation, "ck_catalog_parameter_templates_unique_mode", ct);
        await Reject(connection, new CatalogParameterTemplate { Name = "Bad checkbox", Checkbox = true, Units = "mm" },
            PostgresErrorCodes.CheckViolation, "ck_catalog_parameter_templates_checkbox", ct);
        await Reject(connection, new CatalogCategoryParameterTemplate { CategoryId = categoryId, TemplateId = templateId },
            PostgresErrorCodes.UniqueViolation, "ux_catalog_category_parameters_pair", ct);
        await Reject(connection, new CatalogCategoryParameterTemplate { CategoryId = 987654321L, TemplateId = templateId },
            PostgresErrorCodes.ForeignKeyViolation, "fk_catalog_category_parameters_category", ct);
        await Reject(connection, new CatalogCategoryParameterTemplate { CategoryId = categoryId, TemplateId = 987654321L },
            PostgresErrorCodes.ForeignKeyViolation, "fk_catalog_category_parameters_template", ct);
        CatalogPartParameter Value(long part, long template) => new()
            { PartId = part, TemplateId = template, Data = "other", UpdatedAtUtc = DateTimeOffset.UtcNow };
        await Reject(connection, Value(partId, templateId),
            PostgresErrorCodes.UniqueViolation, "ux_catalog_part_parameters_pair", ct);
        await Reject(connection, Value(987654321L, templateId),
            PostgresErrorCodes.ForeignKeyViolation, "fk_catalog_part_parameters_part", ct);
        await Reject(connection, Value(partId, 987654321L),
            PostgresErrorCodes.ForeignKeyViolation, "fk_catalog_part_parameters_template", ct);

        await using var verify = Context(connection);
        // Real SQL, not EF's client-side relationship fixup.
        var deletion = await Assert.ThrowsAsync<PostgresException>(() =>
            verify.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM catalog_parameter_templates WHERE id = {templateId}", ct));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, deletion.SqlState);
        deletion = await Assert.ThrowsAsync<PostgresException>(() =>
            verify.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM catalog_parts WHERE id = {partId}", ct));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, deletion.SqlState);
        var numeric = await Assert.ThrowsAsync<PostgresException>(() =>
            verify.Database.ExecuteSqlInterpolatedAsync($"UPDATE catalog_part_parameters SET data_numeric = 'NaN'::numeric WHERE id = {parameterId}", ct));
        Assert.Equal(PostgresErrorCodes.CheckViolation, numeric.SqlState);
        Assert.Equal("ck_catalog_part_parameters_numeric", numeric.ConstraintName);
        Assert.Single(await verify.CatalogParameterTemplates.ToListAsync(ct));
        Assert.Single(await verify.CatalogCategoryParameterTemplates.ToListAsync(ct));
        Assert.Equal(10m, (await verify.CatalogPartParameters.SingleAsync(ct)).DataNumeric);
    }

    [Fact]
    public async Task PopulatedUpgrade_PreservesCatalogAndGrantsAndIsRepeatable()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = Container();
        await pg.StartAsync(ct);
        var connection = pg.GetConnectionString();
        await using (var db = Context(connection))
        {
            await db.GetService<IMigrator>().MigrateAsync(Prior, ct);
            db.CatalogCategories.Add(new CatalogCategory { Id = 500, Name = "Existing category" });
            db.AuthUsers.Add(new AuthUser { Id = 51, Username = "p2", NormalizedUsername = "P2",
                DisplayName = "P2", Email = "p2@example.invalid", PasswordHash = "synthetic" });
            await db.SaveChangesAsync(ct);
            db.CatalogParts.Add(new CatalogPart { Id = 701, Name = "Existing part", CategoryId = 500 });
            db.AuthPermissionGrants.Add(new AuthPermissionGrant { AccountId = 51, Resource = "part", Action = "view", ResourceId = "701" });
            await db.SaveChangesAsync(ct);
        }
        await using (var db = Context(connection))
        {
            await db.Database.MigrateAsync(ct);
            await db.Database.MigrateAsync(ct);
            Assert.Empty(await db.Database.GetPendingMigrationsAsync(ct));
            Assert.False(db.Database.HasPendingModelChanges());
            Assert.Equal(500L, (await db.CatalogParts.SingleAsync(ct)).CategoryId);
            Assert.Equal("Existing category", (await db.CatalogCategories.SingleAsync(ct)).Name);
            Assert.Equal("701", (await db.AuthPermissionGrants.SingleAsync(ct)).ResourceId);
            Assert.Empty(await db.CatalogParameterTemplates.ToListAsync(ct));
            // Downgrade on empty new tables only; do not pretend parameter data
            // could survive removal of those tables.
            await db.GetService<IMigrator>().MigrateAsync(Prior, ct);
            await db.Database.MigrateAsync(ct);
            Assert.Equal("Existing part", (await db.CatalogParts.SingleAsync(ct)).Name);
            Assert.Equal("701", (await db.AuthPermissionGrants.SingleAsync(ct)).ResourceId);
        }
    }

    [Fact]
    public async Task Downgrade_RejectsLiveRowsAndStaleGrantOrAuditHistory()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = Container();
        await pg.StartAsync(ct);
        var connection = pg.GetConnectionString();
        long templateId;
        await using (var db = Context(connection))
        {
            await db.Database.MigrateAsync(ct);
            var template = new CatalogParameterTemplate { Name = "Preserve on downgrade" };
            db.Add(template);
            db.AuthUsers.Add(new AuthUser { Id = 51, Username = "p2", NormalizedUsername = "P2",
                DisplayName = "P2", Email = "p2@example.invalid", PasswordHash = "synthetic" });
            await db.SaveChangesAsync(ct);
            templateId = template.Id;
        }
        async Task Refuse()
        {
            await using var db = Context(connection);
            var error = await Assert.ThrowsAsync<PostgresException>(() => db.GetService<IMigrator>().MigrateAsync(Prior, ct));
            Assert.Equal("P0001", error.SqlState);
            Assert.StartsWith("Parameter downgrade requires unused tables", error.MessageText);
            await using var verify = Context(connection);
            Assert.Equal(Current, (await verify.Database.GetAppliedMigrationsAsync(ct)).Last());
        }
        await Refuse();
        var resourceId = templateId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        await using (var db = Context(connection))
        {
            Assert.Equal(templateId, (await db.CatalogParameterTemplates.SingleAsync(ct)).Id);
            db.CatalogParameterTemplates.Remove(await db.CatalogParameterTemplates.SingleAsync(ct));
            db.AuthPermissionGrants.Add(new AuthPermissionGrant { AccountId = 51, Resource = "parametertemplate",
                Action = "view", ResourceId = resourceId });
            await db.SaveChangesAsync(ct);
        }
        await Refuse();
        await using (var db = Context(connection))
        {
            Assert.Equal(resourceId, (await db.AuthPermissionGrants.SingleAsync(ct)).ResourceId);
            db.AuthPermissionGrants.Remove(await db.AuthPermissionGrants.SingleAsync(ct));
            db.CatalogAuditEvents.Add(new CatalogAuditEvent { ActorId = 51, Resource = "parametertemplate",
                ResourceId = resourceId, Operation = "delete", CreatedAtUtc = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(ct);
        }
        await Refuse();
        await using var retained = Context(connection);
        Assert.Equal(resourceId, (await retained.CatalogAuditEvents.SingleAsync(ct)).ResourceId);
    }
}
