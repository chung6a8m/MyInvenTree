using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MyInvenTree.Infrastructure.Persistence.Migrations;

public partial class CatalogParameters : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "catalog_parameter_templates",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                normalized_name = table.Column<string>(type: "text", nullable: false, collation: "C", computedColumnSql: "lower(name)", stored: true),
                description = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                units = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                choices = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                checkbox = table.Column<bool>(type: "boolean", nullable: false),
                unique_mode = table.Column<int>(type: "integer", nullable: false),
                enabled = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_catalog_parameter_templates", x => x.id);
                table.CheckConstraint("ck_catalog_parameter_templates_id", "id BETWEEN 1 AND 9007199254740991");
                table.CheckConstraint("ck_catalog_parameter_templates_name", "length(btrim(name)) > 0");
                table.CheckConstraint("ck_catalog_parameter_templates_unique_mode", "unique_mode BETWEEN 0 AND 2");
                table.CheckConstraint("ck_catalog_parameter_templates_checkbox", "NOT checkbox OR (units = '' AND choices = '')");
            });
        migrationBuilder.CreateIndex("ux_catalog_parameter_templates_normalized_name", "catalog_parameter_templates", "normalized_name", unique: true);

        migrationBuilder.CreateTable(
            name: "catalog_category_parameter_templates",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                category_id = table.Column<long>(type: "bigint", nullable: false),
                template_id = table.Column<long>(type: "bigint", nullable: false),
                default_value = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_catalog_category_parameter_templates", x => x.id);
                table.CheckConstraint("ck_catalog_category_parameter_templates_id", "id BETWEEN 1 AND 9007199254740991");
                table.ForeignKey("fk_catalog_category_parameters_category", x => x.category_id, "catalog_categories", "id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("fk_catalog_category_parameters_template", x => x.template_id, "catalog_parameter_templates", "id", onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex("ux_catalog_category_parameters_pair", "catalog_category_parameter_templates", new[] { "category_id", "template_id" }, unique: true);
        migrationBuilder.CreateIndex("ix_catalog_category_parameters_template", "catalog_category_parameter_templates", "template_id");

        migrationBuilder.CreateTable(
            name: "catalog_part_parameters",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                part_id = table.Column<long>(type: "bigint", nullable: false),
                template_id = table.Column<long>(type: "bigint", nullable: false),
                data = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                normalized_data = table.Column<string>(type: "text", nullable: false, collation: "C", computedColumnSql: "lower(data)", stored: true),
                data_numeric = table.Column<decimal>(type: "numeric", nullable: true),
                note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_by_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_catalog_part_parameters", x => x.id);
                table.CheckConstraint("ck_catalog_part_parameters_id", "id BETWEEN 1 AND 9007199254740991");
                table.CheckConstraint("ck_catalog_part_parameters_numeric", "data_numeric IS NULL OR (data_numeric BETWEEN -79228162514264337593543950335 AND 79228162514264337593543950335 AND scale(data_numeric) <= 28 AND abs(data_numeric) * power(10::numeric, scale(data_numeric)) <= 79228162514264337593543950335)");
                table.ForeignKey("fk_catalog_part_parameters_part", x => x.part_id, "catalog_parts", "id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("fk_catalog_part_parameters_template", x => x.template_id, "catalog_parameter_templates", "id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("fk_catalog_part_parameters_updated_by", x => x.updated_by_id, "auth_users", "id", onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex("ux_catalog_part_parameters_pair", "catalog_part_parameters", new[] { "part_id", "template_id" }, unique: true);
        migrationBuilder.CreateIndex("ix_catalog_part_parameters_template_data", "catalog_part_parameters", new[] { "template_id", "normalized_data" });
        migrationBuilder.CreateIndex("ix_catalog_part_parameters_template_numeric", "catalog_part_parameters", new[] { "template_id", "data_numeric" });
        migrationBuilder.CreateIndex("ix_catalog_part_parameters_updated_by", "catalog_part_parameters", "updated_by_id");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Offline maintenance only. Never destroy live parameter data or recycle
        // IDs while exact grants/audit still refer to the previous schema.
        // The shared catalog lock also serializes this check with supported writers.
        migrationBuilder.Sql("""
            SELECT pg_advisory_xact_lock(1296651264, 11);
            DO $guard$
            BEGIN
                IF EXISTS (SELECT 1 FROM catalog_part_parameters)
                   OR EXISTS (SELECT 1 FROM catalog_category_parameter_templates)
                   OR EXISTS (SELECT 1 FROM catalog_parameter_templates)
                   OR EXISTS (SELECT 1 FROM auth_permission_grants
                       WHERE resource IN ('parametertemplate','partcategoryparametertemplate','parameter')
                         AND resource_id <> '')
                   OR EXISTS (SELECT 1 FROM catalog_audit_events
                       WHERE resource IN ('parametertemplate','partcategoryparametertemplate','parameter')
                         AND resource_id <> '')
                THEN
                    RAISE EXCEPTION 'Parameter downgrade requires unused tables and no exact grant or audit history; restore a verified backup instead.'
                        USING ERRCODE = 'P0001';
                END IF;
            END
            $guard$;
            """);
        migrationBuilder.DropTable("catalog_part_parameters");
        migrationBuilder.DropTable("catalog_category_parameter_templates");
        migrationBuilder.DropTable("catalog_parameter_templates");
    }
}
