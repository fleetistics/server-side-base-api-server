using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class CreateBillingOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_bill_document_totals",
                table: "bill_document");

            migrationBuilder.AddColumn<bool>(
                name: "IsRecurring",
                table: "bill_document_line",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "bill_document",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ClosedAt",
                table: "bill_document",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ClosedByUserId",
                table: "bill_document",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountAmount",
                table: "bill_document",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountPercent",
                table: "bill_document",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCustomerRequest",
                table: "bill_document",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<short>(
                name: "PaymentTermId",
                table: "bill_document",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RecurringMonthly",
                table: "bill_document",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "ShipToAddress",
                table: "bill_document",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ShippingCost",
                table: "bill_document",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "ShippingMethodId",
                table: "bill_document",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SourceQuoteId",
                table: "bill_document",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountPercent",
                table: "account_company_account",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<short>(
                name: "PaymentTermId",
                table: "account_company_account",
                type: "smallint",
                nullable: false,
                defaultValue: (short)3);

            migrationBuilder.AddColumn<bool>(
                name: "TaxExempt",
                table: "account_company_account",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "bill_payment_term",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_payment_term", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "bill_shipping_method",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_shipping_method", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "bill_document_status",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)5, "Open" },
                    { (short)6, "Completed" },
                    { (short)7, "Cancelled" }
                });

            migrationBuilder.InsertData(
                table: "bill_payment_term",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Due on receipt" },
                    { (short)2, "Net 15" },
                    { (short)3, "Net 30" },
                    { (short)4, "Net 45" },
                    { (short)5, "Net 60" }
                });

            migrationBuilder.InsertData(
                table: "bill_shipping_method",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Ground" },
                    { (short)2, "2-Day" },
                    { (short)3, "Overnight" },
                    { (short)4, "Pickup" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_ClosedByUserId",
                table: "bill_document",
                column: "ClosedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_PaymentTermId",
                table: "bill_document",
                column: "PaymentTermId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_ShippingMethodId",
                table: "bill_document",
                column: "ShippingMethodId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_document_source_quote",
                table: "bill_document",
                column: "SourceQuoteId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_bill_document_customer_request",
                table: "bill_document",
                sql: "NOT \"IsCustomerRequest\" OR \"DocumentTypeId\" = 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_bill_document_order_close",
                table: "bill_document",
                sql: "\"DocumentTypeId\" <> 2 OR (\"StatusId\" = 5 AND \"ClosedAt\" IS NULL AND \"ClosedByUserId\" IS NULL AND \"CancelReason\" IS NULL) OR (\"StatusId\" = 6 AND \"ClosedAt\" IS NOT NULL AND \"ClosedByUserId\" IS NOT NULL AND \"CancelReason\" IS NULL) OR (\"StatusId\" = 7 AND \"ClosedAt\" IS NOT NULL AND \"ClosedByUserId\" IS NOT NULL AND \"CancelReason\" IS NOT NULL AND char_length(btrim(\"CancelReason\")) > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_bill_document_order_fields",
                table: "bill_document",
                sql: "(\"DocumentTypeId\" = 2 AND \"SourceQuoteId\" IS NOT NULL AND \"DiscountPercent\" IS NOT NULL AND \"DiscountPercent\" BETWEEN 0 AND 100 AND \"DiscountAmount\" IS NOT NULL AND \"DiscountAmount\" >= 0 AND \"ShippingCost\" IS NOT NULL AND \"ShippingCost\" >= 0 AND \"PaymentTermId\" IS NOT NULL) OR (\"DocumentTypeId\" <> 2 AND \"SourceQuoteId\" IS NULL AND \"DiscountPercent\" IS NULL AND \"DiscountAmount\" IS NULL AND \"ShippingMethodId\" IS NULL AND \"ShippingCost\" IS NULL AND \"ShipToAddress\" IS NULL AND \"PaymentTermId\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_bill_document_recurring",
                table: "bill_document",
                sql: "\"RecurringMonthly\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_bill_document_status_by_type",
                table: "bill_document",
                sql: "(\"DocumentTypeId\" = 1 AND \"StatusId\" BETWEEN 1 AND 4) OR (\"DocumentTypeId\" = 2 AND \"StatusId\" BETWEEN 5 AND 7) OR \"DocumentTypeId\" > 2");

            migrationBuilder.AddCheckConstraint(
                name: "CK_bill_document_totals",
                table: "bill_document",
                sql: "\"Subtotal\" >= 0 AND \"TaxAmount\" >= 0 AND \"Total\" = \"Subtotal\" - COALESCE(\"DiscountAmount\", 0) + COALESCE(\"ShippingCost\", 0) + \"TaxAmount\"");

            migrationBuilder.CreateIndex(
                name: "IX_account_company_account_PaymentTermId",
                table: "account_company_account",
                column: "PaymentTermId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_account_company_account_discount",
                table: "account_company_account",
                sql: "\"DiscountPercent\" BETWEEN 0 AND 100");

            migrationBuilder.AddForeignKey(
                name: "FK_account_company_account_bill_payment_term_PaymentTermId",
                table: "account_company_account",
                column: "PaymentTermId",
                principalTable: "bill_payment_term",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_bill_document_bill_document_SourceQuoteId",
                table: "bill_document",
                column: "SourceQuoteId",
                principalTable: "bill_document",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_bill_document_bill_payment_term_PaymentTermId",
                table: "bill_document",
                column: "PaymentTermId",
                principalTable: "bill_payment_term",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_bill_document_bill_shipping_method_ShippingMethodId",
                table: "bill_document",
                column: "ShippingMethodId",
                principalTable: "bill_shipping_method",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_bill_document_user_ClosedByUserId",
                table: "bill_document",
                column: "ClosedByUserId",
                principalTable: "user",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        // Down is written by hand (the differ filters generated drops of columns and tables). It DELETES EVERY ORDER first (their lines go by cascade); the quotes they came from stay Accepted.
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM bill_document WHERE \"DocumentTypeId\" = 2;");

            migrationBuilder.DropForeignKey(
                name: "FK_account_company_account_bill_payment_term_PaymentTermId",
                table: "account_company_account");

            migrationBuilder.DropForeignKey(
                name: "FK_bill_document_bill_document_SourceQuoteId",
                table: "bill_document");

            migrationBuilder.DropForeignKey(
                name: "FK_bill_document_bill_payment_term_PaymentTermId",
                table: "bill_document");

            migrationBuilder.DropForeignKey(
                name: "FK_bill_document_bill_shipping_method_ShippingMethodId",
                table: "bill_document");

            migrationBuilder.DropForeignKey(
                name: "FK_bill_document_user_ClosedByUserId",
                table: "bill_document");

            migrationBuilder.DropIndex(
                name: "IX_bill_document_ClosedByUserId",
                table: "bill_document");

            migrationBuilder.DropIndex(
                name: "IX_bill_document_PaymentTermId",
                table: "bill_document");

            migrationBuilder.DropIndex(
                name: "IX_bill_document_ShippingMethodId",
                table: "bill_document");

            migrationBuilder.DropIndex(
                name: "UX_bill_document_source_quote",
                table: "bill_document");

            migrationBuilder.DropCheckConstraint(
                name: "CK_bill_document_customer_request",
                table: "bill_document");

            migrationBuilder.DropCheckConstraint(
                name: "CK_bill_document_order_close",
                table: "bill_document");

            migrationBuilder.DropCheckConstraint(
                name: "CK_bill_document_order_fields",
                table: "bill_document");

            migrationBuilder.DropCheckConstraint(
                name: "CK_bill_document_recurring",
                table: "bill_document");

            migrationBuilder.DropCheckConstraint(
                name: "CK_bill_document_status_by_type",
                table: "bill_document");

            migrationBuilder.DropCheckConstraint(
                name: "CK_bill_document_totals",
                table: "bill_document");

            migrationBuilder.DropIndex(
                name: "IX_account_company_account_PaymentTermId",
                table: "account_company_account");

            migrationBuilder.DropCheckConstraint(
                name: "CK_account_company_account_discount",
                table: "account_company_account");

            migrationBuilder.DeleteData(
                table: "bill_document_status",
                keyColumn: "Id",
                keyValue: (short)5);

            migrationBuilder.DeleteData(
                table: "bill_document_status",
                keyColumn: "Id",
                keyValue: (short)6);

            migrationBuilder.DeleteData(
                table: "bill_document_status",
                keyColumn: "Id",
                keyValue: (short)7);

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "bill_document");

            migrationBuilder.DropColumn(
                name: "ClosedAt",
                table: "bill_document");

            migrationBuilder.DropColumn(
                name: "ClosedByUserId",
                table: "bill_document");

            migrationBuilder.DropColumn(
                name: "DiscountAmount",
                table: "bill_document");

            migrationBuilder.DropColumn(
                name: "DiscountPercent",
                table: "bill_document");

            migrationBuilder.DropColumn(
                name: "IsCustomerRequest",
                table: "bill_document");

            migrationBuilder.DropColumn(
                name: "PaymentTermId",
                table: "bill_document");

            migrationBuilder.DropColumn(
                name: "RecurringMonthly",
                table: "bill_document");

            migrationBuilder.DropColumn(
                name: "ShipToAddress",
                table: "bill_document");

            migrationBuilder.DropColumn(
                name: "ShippingCost",
                table: "bill_document");

            migrationBuilder.DropColumn(
                name: "ShippingMethodId",
                table: "bill_document");

            migrationBuilder.DropColumn(
                name: "SourceQuoteId",
                table: "bill_document");

            migrationBuilder.DropColumn(
                name: "IsRecurring",
                table: "bill_document_line");

            migrationBuilder.DropColumn(
                name: "DiscountPercent",
                table: "account_company_account");

            migrationBuilder.DropColumn(
                name: "PaymentTermId",
                table: "account_company_account");

            migrationBuilder.DropColumn(
                name: "TaxExempt",
                table: "account_company_account");

            migrationBuilder.DropTable(
                name: "bill_payment_term");

            migrationBuilder.DropTable(
                name: "bill_shipping_method");

            migrationBuilder.AddCheckConstraint(
                name: "CK_bill_document_totals",
                table: "bill_document",
                sql: "\"Subtotal\" >= 0 AND \"TaxAmount\" >= 0 AND \"Total\" = \"Subtotal\" + \"TaxAmount\"");
        }
    }
}
