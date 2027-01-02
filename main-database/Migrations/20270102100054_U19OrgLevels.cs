using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class U19OrgLevels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "org_settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    LimitToLevel = table.Column<bool>(type: "boolean", nullable: false),
                    ChangedByUserId = table.Column<int>(type: "integer", nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_org_settings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_org_settings_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_org_settings_user_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "audit_action_type",
                columns: new[] { "Id", "CategoryId", "Name" },
                values: new object[] { (short)60, (short)2, "Organization limit changed" });

            migrationBuilder.InsertData(
                table: "org_unit_level",
                columns: new[] { "Id", "Name" },
                values: new object[] { (short)5, "Department" });

            migrationBuilder.CreateIndex(
                name: "IX_org_settings_ChangedByUserId",
                table: "org_settings",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_org_settings_company",
                table: "org_settings",
                column: "CompanyId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "audit_action_type",
                keyColumn: "Id",
                keyValue: (short)60);

            migrationBuilder.DeleteData(
                table: "org_unit_level",
                keyColumn: "Id",
                keyValue: (short)5);
        }
    }
}
