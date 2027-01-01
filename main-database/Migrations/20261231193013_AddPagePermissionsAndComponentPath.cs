using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddPagePermissionsAndComponentPath : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "CodeClassName",
                table: "application_page",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text");

            // Hand-written instead of AddColumn: base-dev-db already has the column (nullable, filled from the page files). Where a page has no
            // value yet it gets the plain file of its path; "Sync pages" replaces that with the real one (files under pages/migration).
            migrationBuilder.Sql("""
                ALTER TABLE application_page ADD COLUMN IF NOT EXISTS "CodeComponentPath" text;
                UPDATE application_page SET "CodeComponentPath" = '../pages/' || "Path" || '.tsx' WHERE "CodeComponentPath" IS NULL;
                ALTER TABLE application_page ALTER COLUMN "CodeComponentPath" SET NOT NULL;
                """);

            migrationBuilder.CreateTable(
                name: "permission_role2application_page",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PermissionRoleId = table.Column<int>(type: "integer", nullable: false),
                    ApplicationPageId = table.Column<int>(type: "integer", nullable: false),
                    CanView = table.Column<bool>(type: "boolean", nullable: true),
                    CanEdit = table.Column<bool>(type: "boolean", nullable: true),
                    CanDelete = table.Column<bool>(type: "boolean", nullable: true),
                    CanCreate = table.Column<bool>(type: "boolean", nullable: true),
                    CompanyId = table.Column<int>(type: "integer", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_permission_role2application_page", x => x.Id);
                    table.ForeignKey(
                        name: "FK_permission_role2application_page_application_page_Applicati~",
                        column: x => x.ApplicationPageId,
                        principalTable: "application_page",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_permission_role2application_page_permission_role_Permission~",
                        column: x => x.PermissionRoleId,
                        principalTable: "permission_role",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_permission_role2application_page_ApplicationPageId",
                table: "permission_role2application_page",
                column: "ApplicationPageId");

            migrationBuilder.CreateIndex(
                name: "UX_permission_role2application_page_company",
                table: "permission_role2application_page",
                columns: new[] { "PermissionRoleId", "ApplicationPageId", "CompanyId" },
                unique: true,
                filter: "\"CompanyId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_permission_role2application_page_default",
                table: "permission_role2application_page",
                columns: new[] { "PermissionRoleId", "ApplicationPageId" },
                unique: true,
                filter: "\"CompanyId\" IS NULL");

            // The rights on menu items with a page move to the page, in the same step as the table: the API reads only the new table for
            // them, so without these rows no role would see any page. Items that share a page are combined; rows of roles that no longer
            // exist are left out. The old role2menu_item rows stay, unused. The same statement is in custom-sql/insert-page-permissions.sql.
            migrationBuilder.Sql("""
                INSERT INTO permission_role2application_page ("PermissionRoleId", "ApplicationPageId", "CompanyId", "CanView", "CanEdit", "CanDelete", "CanCreate")
                SELECT r."PermissionRoleId", i."ApplicationPageId", r."CompanyId",
                       bool_or(COALESCE(r."CanView", false)), bool_or(COALESCE(r."CanEdit", false)),
                       bool_or(COALESCE(r."CanDelete", false)), bool_or(COALESCE(r."CanCreate", false))
                FROM role2menu_item r
                JOIN application_menu_item i ON i."Id" = r."ApplicationMenuItemId"
                JOIN application_page p ON p."Id" = i."ApplicationPageId"
                JOIN permission_role pr ON pr."Id" = r."PermissionRoleId"
                GROUP BY r."PermissionRoleId", i."ApplicationPageId", r."CompanyId"
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "CodeClassName",
                table: "application_page",
                type: "text",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);
        }
    }
}
