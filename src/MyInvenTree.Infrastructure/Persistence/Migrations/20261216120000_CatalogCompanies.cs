using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyInvenTree.Infrastructure.Persistence.Migrations;

[DbContext(typeof(MyInvenTreeDbContext))]
[Migration("20261216120000_CatalogCompanies")]
public partial class CatalogCompanies : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "catalog_companies",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "C"),
                description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                website = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true, collation: "C"),
                contact = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                link = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                active = table.Column<bool>(type: "boolean", nullable: false),
                is_supplier = table.Column<bool>(type: "boolean", nullable: false),
                is_manufacturer = table.Column<bool>(type: "boolean", nullable: false),
                is_customer = table.Column<bool>(type: "boolean", nullable: false),
                is_internal = table.Column<bool>(type: "boolean", nullable: false),
                currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                tax_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_catalog_companies", x => x.id);
                table.CheckConstraint("ck_catalog_companies_id", "id BETWEEN 1 AND 9007199254740991");
                table.CheckConstraint("ck_catalog_companies_name", "length(btrim(name)) > 0");
                table.CheckConstraint("ck_catalog_companies_currency", "currency IN ('AUD','CAD','CNY','EUR','GBP','JPY','NZD','USD')");
            });
        migrationBuilder.CreateIndex("ux_catalog_companies_name_email", "catalog_companies",
            new[] { "name", "email" }, unique: true);
        migrationBuilder.CreateIndex("ix_catalog_companies_active_name", "catalog_companies",
            new[] { "active", "name" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            SELECT pg_advisory_xact_lock(1296651264, 14);
            DO $guard$
            BEGIN
                IF EXISTS (SELECT 1 FROM catalog_companies)
                   OR EXISTS (SELECT 1 FROM auth_permission_grants WHERE resource = 'company')
                   OR EXISTS (SELECT 1 FROM catalog_audit_events WHERE resource = 'company')
                THEN
                    RAISE EXCEPTION 'Company downgrade requires unused rows, no exact grants and no audit history; restore a verified backup instead.'
                        USING ERRCODE = 'P0001';
                END IF;
            END
            $guard$;
            """);
        migrationBuilder.DropTable("catalog_companies");
    }
}
