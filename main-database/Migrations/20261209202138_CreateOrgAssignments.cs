using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    // Step 6, area OrgStructure: org_role (ref, seeded) and org_user2org_unit (user, unit, role; all FKs Restrict, see the entity). New tables only, nothing existing is changed.
    /// <inheritdoc />
    public partial class CreateOrgAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "org_role",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_org_role", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "org_user2org_unit",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    OrgUnitId = table.Column<int>(type: "integer", nullable: false),
                    OrgRoleId = table.Column<short>(type: "smallint", nullable: false),
                    IsAppliedBelow = table.Column<bool>(type: "boolean", nullable: false),
                    IsMain = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_org_user2org_unit", x => x.Id);
                    table.ForeignKey(
                        name: "FK_org_user2org_unit_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_org_user2org_unit_org_role_OrgRoleId",
                        column: x => x.OrgRoleId,
                        principalTable: "org_role",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_org_user2org_unit_org_unit_OrgUnitId",
                        column: x => x.OrgUnitId,
                        principalTable: "org_unit",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_org_user2org_unit_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "org_role",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "System Admin" },
                    { (short)2, "Division Admin" },
                    { (short)3, "Region Admin" },
                    { (short)4, "Branch Admin" },
                    { (short)5, "Dispatcher" },
                    { (short)6, "Fleet Manager" },
                    { (short)7, "Technician" },
                    { (short)8, "Driver" },
                    { (short)9, "Billing" },
                    { (short)10, "Viewer" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_org_user2org_unit_CompanyId",
                table: "org_user2org_unit",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_org_user2org_unit_OrgRoleId",
                table: "org_user2org_unit",
                column: "OrgRoleId");

            migrationBuilder.CreateIndex(
                name: "IX_org_user2org_unit_OrgUnitId",
                table: "org_user2org_unit",
                column: "OrgUnitId");

            migrationBuilder.CreateIndex(
                name: "UX_org_user2org_unit_assignment",
                table: "org_user2org_unit",
                columns: new[] { "UserId", "OrgUnitId", "OrgRoleId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_org_user2org_unit_main",
                table: "org_user2org_unit",
                columns: new[] { "CompanyId", "UserId" },
                unique: true,
                filter: "\"IsMain\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The model differ filters out drops, so they are written here. Indexes, FKs and the LatestUpdate trigger go with the tables.
            migrationBuilder.DropTable(name: "org_user2org_unit");

            migrationBuilder.DropTable(name: "org_role");
        }
    }
}
