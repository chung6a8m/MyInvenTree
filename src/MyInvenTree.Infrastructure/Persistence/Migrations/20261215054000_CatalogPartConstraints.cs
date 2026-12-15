using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyInvenTree.Infrastructure.Persistence.Migrations
{
    public partial class CatalogPartConstraints : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Do not repair, deduplicate or rewrite populated P1/P2 data.
            // A conflicting legacy tuple or invalid scalar value must fail the
            // transactional upgrade and be resolved explicitly by the owner.
            foreach (var column in new[] { "name", "internal_part_number", "revision" })
            {
                var nullable = column != "name";
                migrationBuilder.AlterColumn<string>(name: column, table: "catalog_parts",
                    type: "character varying(100)", maxLength: 100, nullable: nullable, collation: "C",
                    oldClrType: typeof(string), oldType: "character varying(100)", oldMaxLength: 100, oldNullable: nullable);
            }
            migrationBuilder.AddCheckConstraint("ck_catalog_parts_name", "catalog_parts", "length(btrim(name)) > 0");
            migrationBuilder.AddCheckConstraint("ck_catalog_parts_thresholds", "catalog_parts",
                "default_expiry >= 0 AND minimum_stock >= 0 AND maximum_stock >= 0");
            migrationBuilder.CreateIndex("ux_catalog_parts_name_ipn_revision", "catalog_parts",
                new[] { "name", "internal_part_number", "revision" }, unique: true);
            // Preserve the existing sequence high-water mark, including deleted IDs.
            migrationBuilder.Sql("""
                SELECT setval(pg_get_serial_sequence('catalog_parts','id'),
                    GREATEST(COALESCE((SELECT max(id) FROM catalog_parts), 1), (SELECT last_value FROM catalog_parts_id_seq)),
                    EXISTS (SELECT 1 FROM catalog_parts) OR (SELECT is_called FROM catalog_parts_id_seq));
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex("ux_catalog_parts_name_ipn_revision", "catalog_parts");
            migrationBuilder.DropCheckConstraint("ck_catalog_parts_thresholds", "catalog_parts");
            migrationBuilder.DropCheckConstraint("ck_catalog_parts_name", "catalog_parts");
            foreach (var column in new[] { "name", "internal_part_number", "revision" })
            {
                var nullable = column != "name";
                migrationBuilder.AlterColumn<string>(name: column, table: "catalog_parts",
                    type: "character varying(100)", maxLength: 100, nullable: nullable,
                    oldClrType: typeof(string), oldType: "character varying(100)", oldMaxLength: 100, oldNullable: nullable,
                    oldCollation: "C");
            }
            // Identity sequences must not be rewound on a schema downgrade.
        }
    }
}
