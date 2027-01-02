using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class U16PaymentsAccessFee : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<short>>(
                name: "PaymentMethods",
                table: "bill_sales_quote",
                type: "smallint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<short>(
                name: "PaymentMethodId",
                table: "bill_quote_signature",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PurchaseOrderDate",
                table: "bill_quote_signature",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PurchaseOrderExpiry",
                table: "bill_quote_signature",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PurchaseOrderLimit",
                table: "bill_quote_signature",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PurchaseOrderNumber",
                table: "bill_quote_signature",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PurchaseOrderNumber",
                table: "bill_document",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "FeeEnabled",
                table: "account_company_account",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FeeRate",
                table: "account_company_account",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0.90m);

            migrationBuilder.AddColumn<DateOnly>(
                name: "FeeStartMonth",
                table: "account_company_account",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "FeeStartsWithQuote",
                table: "account_company_account",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "PurchaseOrdersAllowed",
                table: "account_company_account",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "account_payment_log",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OwnerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    OldValue = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    NewValue = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_account_payment_log", x => x.Id);
                    table.ForeignKey(
                        name: "FK_account_payment_log_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_account_payment_log_company_OwnerCompanyId",
                        column: x => x.OwnerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_account_payment_log_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "audit_action_type",
                columns: new[] { "Id", "CategoryId", "Name" },
                values: new object[,]
                {
                    { (short)54, (short)2, "Account payment settings changed" },
                    { (short)55, (short)2, "Access fee started" },
                    { (short)56, (short)2, "Account reactivated" }
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_account_company_account_fee_rate",
                table: "account_company_account",
                sql: "\"FeeRate\" >= 0 AND \"FeeRate\" < 100");

            migrationBuilder.AddCheckConstraint(
                name: "CK_account_company_account_fee_start",
                table: "account_company_account",
                sql: "\"FeeStartMonth\" IS NULL OR EXTRACT(DAY FROM \"FeeStartMonth\") = 1");

            migrationBuilder.CreateIndex(
                name: "IX_account_payment_log_CompanyId",
                table: "account_payment_log",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_account_payment_log_OwnerCompanyId_CompanyId_Id",
                table: "account_payment_log",
                columns: new[] { "OwnerCompanyId", "CompanyId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_account_payment_log_UserId",
                table: "account_payment_log",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_account_company_account_fee_rate",
                table: "account_company_account");

            migrationBuilder.DropCheckConstraint(
                name: "CK_account_company_account_fee_start",
                table: "account_company_account");

            migrationBuilder.DeleteData(
                table: "audit_action_type",
                keyColumn: "Id",
                keyValue: (short)54);

            migrationBuilder.DeleteData(
                table: "audit_action_type",
                keyColumn: "Id",
                keyValue: (short)55);

            migrationBuilder.DeleteData(
                table: "audit_action_type",
                keyColumn: "Id",
                keyValue: (short)56);
        }
    }
}
