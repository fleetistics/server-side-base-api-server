using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    // New area OrgStructure (step 5): org_unit_level (ref, seeded) and org_unit. Nothing existing is changed.
    /// <inheritdoc />
    public partial class CreateOrgStructure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "org_unit_level",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_org_unit_level", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "org_unit",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    ParentId = table.Column<int>(type: "integer", nullable: true),
                    OrgUnitLevelId = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Location = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_org_unit", x => x.Id);
                    table.CheckConstraint("CK_org_unit_not_own_parent", "\"ParentId\" <> \"Id\"");
                    table.CheckConstraint("CK_org_unit_root_is_corporate", "(\"ParentId\" IS NULL) = (\"OrgUnitLevelId\" = 1)");
                    table.ForeignKey(
                        name: "FK_org_unit_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_org_unit_org_unit_ParentId",
                        column: x => x.ParentId,
                        principalTable: "org_unit",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_org_unit_org_unit_level_OrgUnitLevelId",
                        column: x => x.OrgUnitLevelId,
                        principalTable: "org_unit_level",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "org_unit_level",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Corporate" },
                    { (short)2, "Division" },
                    { (short)3, "Region" },
                    { (short)4, "Branch" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_org_unit_CompanyId",
                table: "org_unit",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_org_unit_OrgUnitLevelId",
                table: "org_unit",
                column: "OrgUnitLevelId");

            migrationBuilder.CreateIndex(
                name: "IX_org_unit_ParentId",
                table: "org_unit",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "UX_org_unit_code",
                table: "org_unit",
                columns: new[] { "CompanyId", "Code" },
                unique: true,
                filter: "\"Code\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_org_unit_root",
                table: "org_unit",
                column: "CompanyId",
                unique: true,
                filter: "\"ParentId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_org_unit_sibling_name",
                table: "org_unit",
                columns: new[] { "CompanyId", "ParentId", "Name" },
                unique: true,
                filter: "\"ParentId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The model differ filters out drops, so they are written here. The indexes, FKs, checks and the LatestUpdate triggers go with the tables.
            migrationBuilder.DropTable(name: "org_unit");

            migrationBuilder.DropTable(name: "org_unit_level");
        }
    }
}
