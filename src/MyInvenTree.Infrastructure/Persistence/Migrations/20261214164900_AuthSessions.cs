using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MyInvenTree.Infrastructure.Persistence.Migrations
{
    public partial class AuthSessions : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "auth_users",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    username = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    normalized_username = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    display_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    password_hash = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    is_staff = table.Column<bool>(type: "boolean", nullable: false),
                    is_superuser = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table => table.PrimaryKey("pk_auth_users", x => x.id));
            migrationBuilder.CreateIndex(name: "ux_auth_users_normalized_username", table: "auth_users",
                column: "normalized_username", unique: true);

            migrationBuilder.CreateTable(
                name: "auth_sessions",
                columns: table => new
                {
                    session_key_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    csrf_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    account_id = table.Column<long>(type: "bigint", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    authenticated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_auth_sessions", x => x.session_key_hash);
                    table.ForeignKey(name: "fk_auth_sessions_auth_users", column: x => x.account_id,
                        principalTable: "auth_users", principalColumn: "id", onDelete: ReferentialAction.Cascade);
                });
            migrationBuilder.CreateIndex(name: "ix_auth_sessions_account_id", table: "auth_sessions", column: "account_id");
            migrationBuilder.CreateIndex(name: "ix_auth_sessions_expires_at_utc", table: "auth_sessions", column: "expires_at_utc");

            migrationBuilder.CreateTable(
                name: "auth_permission_grants",
                columns: table => new
                {
                    account_id = table.Column<long>(type: "bigint", nullable: false),
                    resource = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    resource_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_auth_permission_grants", x => new { x.account_id, x.resource, x.action, x.resource_id });
                    table.ForeignKey(name: "fk_auth_permission_grants_auth_users", column: x => x.account_id,
                        principalTable: "auth_users", principalColumn: "id", onDelete: ReferentialAction.Cascade);
                });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "auth_permission_grants");
            migrationBuilder.DropTable(name: "auth_sessions");
            migrationBuilder.DropTable(name: "auth_users");
        }
    }
}
