using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyInvenTree.Infrastructure.Persistence.Migrations;

[DbContext(typeof(MyInvenTreeDbContext))]
[Migration("20261216180000_CatalogSourcing")]
public partial class CatalogSourcing : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "catalog_manufacturer_parts",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                part_id = table.Column<long>(type: "bigint", nullable: false),
                manufacturer_id = table.Column<long>(type: "bigint", nullable: true),
                mpn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "C"),
                description = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                link = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_catalog_manufacturer_parts", x => x.id);
                table.CheckConstraint("ck_catalog_manufacturer_parts_id", "id BETWEEN 1 AND 9007199254740991");
                table.ForeignKey("fk_catalog_manufacturer_parts_part", x => x.part_id, "catalog_parts", "id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("fk_catalog_manufacturer_parts_manufacturer", x => x.manufacturer_id, "catalog_companies", "id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "catalog_supplier_parts",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                part_id = table.Column<long>(type: "bigint", nullable: false),
                supplier_id = table.Column<long>(type: "bigint", nullable: false),
                manufacturer_part_id = table.Column<long>(type: "bigint", nullable: true),
                sku = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "C"),
                active = table.Column<bool>(type: "boolean", nullable: false),
                is_primary = table.Column<bool>(type: "boolean", nullable: false),
                description = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                link = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                packaging = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                pack_quantity = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                pack_quantity_native = table.Column<decimal>(type: "numeric(20,10)", precision: 20, scale: 10, nullable: false, defaultValue: 1m)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_catalog_supplier_parts", x => x.id);
                table.CheckConstraint("ck_catalog_supplier_parts_id", "id BETWEEN 1 AND 9007199254740991");
                table.CheckConstraint("ck_catalog_supplier_parts_pack_quantity_native", "pack_quantity_native > 0");
                table.ForeignKey("fk_catalog_supplier_parts_part", x => x.part_id, "catalog_parts", "id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("fk_catalog_supplier_parts_supplier", x => x.supplier_id, "catalog_companies", "id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("fk_catalog_supplier_parts_manufacturer_part", x => x.manufacturer_part_id, "catalog_manufacturer_parts", "id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex("ux_catalog_manufacturer_parts_identity", "catalog_manufacturer_parts",
            new[] { "part_id", "manufacturer_id", "mpn" }, unique: true);
        migrationBuilder.CreateIndex("ix_catalog_manufacturer_parts_manufacturer", "catalog_manufacturer_parts", "manufacturer_id");
        migrationBuilder.CreateIndex("ux_catalog_supplier_parts_identity", "catalog_supplier_parts",
            new[] { "part_id", "supplier_id", "sku" }, unique: true);
        migrationBuilder.CreateIndex("ux_catalog_supplier_parts_primary", "catalog_supplier_parts", "part_id",
            unique: true, filter: "is_primary = TRUE");
        migrationBuilder.CreateIndex("ix_catalog_supplier_parts_supplier", "catalog_supplier_parts", "supplier_id");
        migrationBuilder.CreateIndex("ix_catalog_supplier_parts_manufacturer_part", "catalog_supplier_parts", "manufacturer_part_id");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            SELECT pg_advisory_xact_lock(1296651264, 15);
            DO $guard$
            BEGIN
                IF EXISTS (SELECT 1 FROM catalog_supplier_parts)
                   OR EXISTS (SELECT 1 FROM catalog_manufacturer_parts)
                   OR EXISTS (SELECT 1 FROM auth_permission_grants WHERE resource IN ('manufacturerpart', 'supplierpart'))
                   OR EXISTS (SELECT 1 FROM catalog_audit_events WHERE resource IN ('manufacturerpart', 'supplierpart'))
                THEN
                    RAISE EXCEPTION 'Sourcing downgrade requires unused rows, no exact grants and no audit history; restore a verified backup instead.'
                        USING ERRCODE = 'P0001';
                END IF;
            END
            $guard$;
            """);
        migrationBuilder.DropTable("catalog_supplier_parts");
        migrationBuilder.DropTable("catalog_manufacturer_parts");
    }
}
