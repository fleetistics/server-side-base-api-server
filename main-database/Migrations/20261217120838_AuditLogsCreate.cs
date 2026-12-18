using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AuditLogsCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "audit_action_type_category",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_action_type_category", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "audit_action_type",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    CategoryId = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_action_type", x => x.Id);
                    table.ForeignKey(
                        name: "FK_audit_action_type_audit_action_type_category_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "audit_action_type_category",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "audit_log",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    UserSessionId = table.Column<int>(type: "integer", nullable: true),
                    AuditActionTypeId = table.Column<short>(type: "smallint", nullable: false),
                    Summary = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Details = table.Column<string>(type: "jsonb", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_log", x => x.Id);
                    table.ForeignKey(
                        name: "FK_audit_log_audit_action_type_AuditActionTypeId",
                        column: x => x.AuditActionTypeId,
                        principalTable: "audit_action_type",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_audit_log_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_audit_log_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_audit_log_user_session_UserSessionId",
                        column: x => x.UserSessionId,
                        principalTable: "user_session",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "audit_action_type_category",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Authentication" },
                    { (short)2, "Settings" },
                    { (short)3, "User Mgmt" },
                    { (short)4, "Data & Export" },
                    { (short)5, "Records" },
                    { (short)6, "System" }
                });

            migrationBuilder.InsertData(
                table: "audit_action_type",
                columns: new[] { "Id", "CategoryId", "Name" },
                values: new object[,]
                {
                    { (short)1, (short)1, "User login" },
                    { (short)2, (short)1, "Failed login" },
                    { (short)3, (short)2, "MFA requirement enabled" },
                    { (short)4, (short)2, "IP allowlist updated" },
                    { (short)5, (short)2, "Billing payment method updated" },
                    { (short)6, (short)2, "SSO enforcement enabled" },
                    { (short)7, (short)2, "Session timeout changed" },
                    { (short)8, (short)2, "Integration token refreshed" },
                    { (short)9, (short)2, "Password policy updated" },
                    { (short)10, (short)2, "Notification rule added" },
                    { (short)11, (short)2, "Canned message added" },
                    { (short)12, (short)2, "Portal link created" },
                    { (short)13, (short)2, "Integration removed" },
                    { (short)14, (short)3, "User invited" },
                    { (short)15, (short)3, "User clearance changed" },
                    { (short)16, (short)3, "User suspended" },
                    { (short)17, (short)3, "User reactivated" },
                    { (short)18, (short)3, "New user created" },
                    { (short)19, (short)3, "Clearance created" },
                    { (short)20, (short)3, "MFA enrolled for user" },
                    { (short)21, (short)4, "Report exported" },
                    { (short)22, (short)4, "Statement exported" },
                    { (short)23, (short)4, "Driver records exported" },
                    { (short)24, (short)4, "Fleet report exported" },
                    { (short)25, (short)4, "Accounting export" },
                    { (short)26, (short)5, "Fleet asset updated" },
                    { (short)27, (short)5, "Work order created" },
                    { (short)28, (short)5, "Driver record updated" },
                    { (short)29, (short)5, "Invoice created" },
                    { (short)30, (short)5, "Fleet asset added" },
                    { (short)31, (short)5, "Work order closed" },
                    { (short)32, (short)5, "Geofence created" },
                    { (short)33, (short)5, "Payment recorded" },
                    { (short)34, (short)5, "Maintenance scheduled" },
                    { (short)35, (short)5, "Contact updated" },
                    { (short)36, (short)5, "Fleet group created" },
                    { (short)37, (short)5, "Quote created" },
                    { (short)38, (short)5, "Fleet asset retired" },
                    { (short)39, (short)5, "Driver added" },
                    { (short)40, (short)5, "Invoice voided" },
                    { (short)41, (short)5, "Work order updated" },
                    { (short)42, (short)5, "Driver training assigned" },
                    { (short)43, (short)6, "User auto-suspended" },
                    { (short)44, (short)6, "Scheduled backup completed" },
                    { (short)45, (short)6, "API token auto-revoked" },
                    { (short)46, (short)6, "Subscription auto-renewed" },
                    { (short)47, (short)6, "Account lockout triggered" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_audit_action_type_CategoryId",
                table: "audit_action_type",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_audit_log_AuditActionTypeId",
                table: "audit_log",
                column: "AuditActionTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_audit_log_CompanyId_Date",
                table: "audit_log",
                columns: new[] { "CompanyId", "Date" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_audit_log_UserId",
                table: "audit_log",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_audit_log_UserSessionId",
                table: "audit_log",
                column: "UserSessionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
