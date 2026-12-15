using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MyInvenTree.Infrastructure.Persistence.Migrations
{
    public partial class CatalogCategoryHierarchy : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "catalog_categories",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "C"),
                    description = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    parent_id = table.Column<long>(type: "bigint", nullable: true),
                    structural = table.Column<bool>(type: "boolean", nullable: false),
                    default_keywords = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    icon = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_catalog_categories", x => x.id);
                    table.CheckConstraint("ck_catalog_categories_id", "id BETWEEN 1 AND 9007199254740991");
                    table.CheckConstraint("ck_catalog_categories_name", "length(btrim(name)) > 0");
                    table.CheckConstraint("ck_catalog_categories_not_self", "parent_id IS NULL OR parent_id <> id");
                    table.ForeignKey("fk_catalog_categories_parent", x => x.parent_id,
                        principalTable: "catalog_categories", principalColumn: "id", onDelete: ReferentialAction.Restrict);
                });
            migrationBuilder.CreateIndex("ux_catalog_categories_root_name", "catalog_categories", "name",
                unique: true, filter: "parent_id IS NULL");
            migrationBuilder.CreateIndex("ux_catalog_categories_parent_name", "catalog_categories",
                new[] { "parent_id", "name" }, unique: true, filter: "parent_id IS NOT NULL");
            migrationBuilder.CreateIndex("ix_catalog_categories_parent", "catalog_categories", "parent_id");
            migrationBuilder.AddColumn<long>(name: "category_id", table: "catalog_parts", type: "bigint", nullable: true);
            migrationBuilder.AddCheckConstraint("ck_catalog_parts_id", "catalog_parts", "id BETWEEN 1 AND 9007199254740991");
            migrationBuilder.CreateIndex("ix_catalog_parts_category", "catalog_parts", "category_id");
            migrationBuilder.AddForeignKey("fk_catalog_parts_category", "catalog_parts", "category_id",
                "catalog_categories", principalColumn: "id", onDelete: ReferentialAction.Restrict);

            migrationBuilder.CreateTable(
                name: "catalog_audit_events",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    actor_id = table.Column<long>(type: "bigint", nullable: false),
                    recipient_id = table.Column<long>(type: "bigint", nullable: true),
                    resource = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    resource_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    operation = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    detail = table.Column<string>(type: "jsonb", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table => table.PrimaryKey("pk_catalog_audit_events", x => x.id));
            migrationBuilder.CreateIndex("ix_catalog_audit_resource", "catalog_audit_events",
                new[] { "resource", "resource_id", "created_at_utc" });

            // A populated P1 installation may contain explicit IDs. Never reset a
            // sequence below the previous high-water mark (including deleted rows).
            migrationBuilder.Sql("""
                SELECT setval(pg_get_serial_sequence('catalog_parts','id'),
                    GREATEST(COALESCE((SELECT max(id) FROM catalog_parts), 1), (SELECT last_value FROM catalog_parts_id_seq)),
                    EXISTS (SELECT 1 FROM catalog_parts) OR (SELECT is_called FROM catalog_parts_id_seq));
                SELECT setval(pg_get_serial_sequence('auth_users','id'),
                    GREATEST(COALESCE((SELECT max(id) FROM auth_users), 1), (SELECT last_value FROM auth_users_id_seq)),
                    EXISTS (SELECT 1 FROM auth_users) OR (SELECT is_called FROM auth_users_id_seq));
                ALTER SEQUENCE catalog_categories_id_seq MAXVALUE 9007199254740991 NO CYCLE;
                ALTER SEQUENCE catalog_parts_id_seq MAXVALUE 9007199254740991 NO CYCLE;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey("fk_catalog_parts_category", "catalog_parts");
            migrationBuilder.DropIndex("ix_catalog_parts_category", "catalog_parts");
            migrationBuilder.DropColumn("category_id", "catalog_parts");
            migrationBuilder.DropCheckConstraint("ck_catalog_parts_id", "catalog_parts");
            migrationBuilder.Sql("ALTER SEQUENCE catalog_parts_id_seq MAXVALUE 9223372036854775807 NO CYCLE;");
            migrationBuilder.DropTable("catalog_audit_events");
            migrationBuilder.DropTable("catalog_categories");
        }
    }
}
