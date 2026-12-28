using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddCheckoutReminders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_company_notice_event",
                table: "company_notice");

            migrationBuilder.CreateTable(
                name: "stock_checkout_notice",
                columns: table => new
                {
                    NoticeId = table.Column<int>(type: "integer", nullable: false),
                    CheckoutId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_checkout_notice", x => new { x.NoticeId, x.CheckoutId });
                    table.ForeignKey(
                        name: "FK_stock_checkout_notice_company_notice_NoticeId",
                        column: x => x.NoticeId,
                        principalTable: "company_notice",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_checkout_notice_stock_checkout_CheckoutId",
                        column: x => x.CheckoutId,
                        principalTable: "stock_checkout",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_checkout_reminder",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CheckoutId = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    IsOn = table.Column<bool>(type: "boolean", nullable: false),
                    DaysBefore = table.Column<short>(type: "smallint", nullable: false),
                    LastDay = table.Column<DateOnly>(type: "date", nullable: true),
                    PortalUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ChangedByUserId = table.Column<int>(type: "integer", nullable: false),
                    ChangedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_checkout_reminder", x => x.Id);
                    table.CheckConstraint("CK_stock_checkout_reminder_Days", "\"DaysBefore\" IN (1, 2, 3, 7)");
                    table.ForeignKey(
                        name: "FK_stock_checkout_reminder_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_checkout_reminder_stock_checkout_CheckoutId",
                        column: x => x.CheckoutId,
                        principalTable: "stock_checkout",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_checkout_reminder_user_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_company_notice_event",
                table: "company_notice",
                sql: "\"EventId\" BETWEEN 1 AND 5");

            migrationBuilder.CreateIndex(
                name: "IX_stock_checkout_notice_CheckoutId",
                table: "stock_checkout_notice",
                column: "CheckoutId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_checkout_reminder_ChangedByUserId",
                table: "stock_checkout_reminder",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_checkout_reminder_CheckoutId",
                table: "stock_checkout_reminder",
                column: "CheckoutId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_checkout_reminder_CompanyId",
                table: "stock_checkout_reminder",
                column: "CompanyId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_company_notice_event",
                table: "company_notice");

            migrationBuilder.AddCheckConstraint(
                name: "CK_company_notice_event",
                table: "company_notice",
                sql: "\"EventId\" BETWEEN 1 AND 4");
        }
    }
}
