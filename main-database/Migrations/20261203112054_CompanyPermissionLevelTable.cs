using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class CompanyPermissionLevelTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // company.PermissionLevelId and application_page.CompanyPermissionLevelId come from the migration before this one.

            migrationBuilder.CreateTable(
                name: "company_permission_level",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_permission_level", x => x.Id);
                });

            // The levels, most privileged first: a page marked with a level is open to companies at that level or above (lower number).
            migrationBuilder.Sql("INSERT INTO company_permission_level (\"Id\", \"Name\") VALUES (1, 'Site owner'), (2, 'Dealer'), (3, 'Account') ON CONFLICT (\"Id\") DO NOTHING;");
            // A company without a level is an ordinary account. Company 1 (the owner of the dev database) is the site owner, so the
            // pages limited to site owners stay reachable for it.
            migrationBuilder.Sql("UPDATE company SET \"PermissionLevelId\" = 3 WHERE \"PermissionLevelId\" IS NULL;");
            migrationBuilder.Sql("UPDATE company SET \"PermissionLevelId\" = 1 WHERE \"Id\" = 1;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "company_permission_level");
        }
    }
}
