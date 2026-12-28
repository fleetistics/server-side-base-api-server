using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddRecurringBilling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bill_recurring_first_days",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ChargeId = table.Column<int>(type: "integer", nullable: false),
                    InvoiceId = table.Column<int>(type: "integer", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_recurring_first_days", x => x.Id);
                    table.CheckConstraint("CK_bill_recurring_first_days_range", "\"ToDate\" >= \"FromDate\" AND \"Amount\" >= 0");
                    table.ForeignKey(
                        name: "FK_bill_recurring_first_days_bill_document_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_recurring_first_days_bill_recurring_charge_ChargeId",
                        column: x => x.ChargeId,
                        principalTable: "bill_recurring_charge",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_recurring_pause",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ChargeId = table.Column<int>(type: "integer", nullable: false),
                    FromMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    ToMonth = table.Column<DateOnly>(type: "date", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_recurring_pause", x => x.Id);
                    table.CheckConstraint("CK_bill_recurring_pause_months", "EXTRACT(DAY FROM \"FromMonth\") = 1 AND (\"ToMonth\" IS NULL OR (EXTRACT(DAY FROM \"ToMonth\") = 1 AND \"ToMonth\" > \"FromMonth\"))");
                    table.ForeignKey(
                        name: "FK_bill_recurring_pause_bill_recurring_charge_ChargeId",
                        column: x => x.ChargeId,
                        principalTable: "bill_recurring_charge",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_remit_to",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SellerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    Payee = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    UpdatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_remit_to", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_remit_to_company_SellerCompanyId",
                        column: x => x.SellerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_remit_to_user_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_bill_recurring_first_days_invoice",
                table: "bill_recurring_first_days",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_recurring_first_days_charge",
                table: "bill_recurring_first_days",
                column: "ChargeId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_recurring_pause_charge",
                table: "bill_recurring_pause",
                column: "ChargeId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_recurring_pause_open",
                table: "bill_recurring_pause",
                column: "ChargeId",
                unique: true,
                filter: "\"ToMonth\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_bill_remit_to_UpdatedByUserId",
                table: "bill_remit_to",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_remit_to_seller",
                table: "bill_remit_to",
                column: "SellerCompanyId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
