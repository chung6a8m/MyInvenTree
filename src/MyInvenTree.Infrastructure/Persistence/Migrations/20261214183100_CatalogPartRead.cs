using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MyInvenTree.Infrastructure.Persistence.Migrations
{
    public partial class CatalogPartRead : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "catalog_parts",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    internal_part_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    revision = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    units = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    keywords = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    link = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    assembly = table.Column<bool>(type: "boolean", nullable: false),
                    component = table.Column<bool>(type: "boolean", nullable: false),
                    purchaseable = table.Column<bool>(type: "boolean", nullable: false),
                    salable = table.Column<bool>(type: "boolean", nullable: false),
                    testable = table.Column<bool>(type: "boolean", nullable: false),
                    trackable = table.Column<bool>(type: "boolean", nullable: false),
                    @virtual = table.Column<bool>(type: "boolean", nullable: false),
                    consumable = table.Column<bool>(type: "boolean", nullable: false),
                    is_template = table.Column<bool>(type: "boolean", nullable: false),
                    locked = table.Column<bool>(type: "boolean", nullable: false),
                    default_expiry = table.Column<long>(type: "bigint", nullable: false),
                    minimum_stock = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    maximum_stock = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    creation_date = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table => table.PrimaryKey("pk_catalog_parts", x => x.id));
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "catalog_parts");
        }
    }
}
