using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class CreateBillingInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_bill_document_order_fields",
                table: "bill_document");

            migrationBuilder.DropCheckConstraint(
                name: "CK_bill_document_status_by_type",
                table: "bill_document");

            migrationBuilder.AddColumn<DateOnly>(
                name: "BilledMonth",
                table: "bill_document",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BuyerAddress",
                table: "bill_document",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BuyerContactEmail",
                table: "bill_document",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BuyerContactName",
                table: "bill_document",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BuyerName",
                table: "bill_document",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "DueDate",
                table: "bill_document",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsArchived",
                table: "bill_document",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "IssuedAt",
                table: "bill_document",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "IssuedByUserId",
                table: "bill_document",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PaidAmount",
                table: "bill_document",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "SourceOrderId",
                table: "bill_document",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "WrittenOffAmount",
                table: "bill_document",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "bill_document_event_type",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_document_event_type", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "bill_payment_method",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_payment_method", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "bill_recurring_charge",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SellerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    BuyerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    BuyerContactUserId = table.Column<int>(type: "integer", nullable: true),
                    OrderId = table.Column<int>(type: "integer", nullable: false),
                    OrderLineId = table.Column<int>(type: "integer", nullable: false),
                    ProductId = table.Column<int>(type: "integer", nullable: true),
                    Sku = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    MonthlyAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    StartMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    StoppedFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_recurring_charge", x => x.Id);
                    table.CheckConstraint("CK_bill_recurring_charge_amount", "\"MonthlyAmount\" >= 0 AND \"Quantity\" > 0");
                    table.CheckConstraint("CK_bill_recurring_charge_months", "EXTRACT(DAY FROM \"StartMonth\") = 1 AND (\"StoppedFrom\" IS NULL OR (EXTRACT(DAY FROM \"StoppedFrom\") = 1 AND \"StoppedFrom\" >= \"StartMonth\"))");
                    table.ForeignKey(
                        name: "FK_bill_recurring_charge_bill_document_OrderId",
                        column: x => x.OrderId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_recurring_charge_bill_document_line_OrderLineId",
                        column: x => x.OrderLineId,
                        principalTable: "bill_document_line",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_recurring_charge_bill_product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "bill_product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_recurring_charge_company_BuyerCompanyId",
                        column: x => x.BuyerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_recurring_charge_company_SellerCompanyId",
                        column: x => x.SellerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_recurring_charge_user_BuyerContactUserId",
                        column: x => x.BuyerContactUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_payment",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SellerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    BuyerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    InvoiceId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    PaymentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    MethodId = table.Column<short>(type: "smallint", nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IsVoid = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    VoidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    VoidedByUserId = table.Column<int>(type: "integer", nullable: true),
                    VoidReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_payment", x => x.Id);
                    table.CheckConstraint("CK_bill_payment_amount", "\"Amount\" > 0");
                    table.CheckConstraint("CK_bill_payment_void", "(NOT \"IsVoid\" AND \"VoidedAt\" IS NULL AND \"VoidedByUserId\" IS NULL AND \"VoidReason\" IS NULL) OR (\"IsVoid\" AND \"VoidedAt\" IS NOT NULL AND \"VoidedByUserId\" IS NOT NULL AND \"VoidReason\" IS NOT NULL AND char_length(btrim(\"VoidReason\")) > 0)");
                    table.ForeignKey(
                        name: "FK_bill_payment_bill_document_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_payment_bill_payment_method_MethodId",
                        column: x => x.MethodId,
                        principalTable: "bill_payment_method",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_payment_company_BuyerCompanyId",
                        column: x => x.BuyerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_payment_company_SellerCompanyId",
                        column: x => x.SellerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_payment_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_payment_user_VoidedByUserId",
                        column: x => x.VoidedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_recurring_charge_month",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ChargeId = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    InvoiceId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_recurring_charge_month", x => x.Id);
                    table.CheckConstraint("CK_bill_recurring_charge_month_day", "EXTRACT(DAY FROM \"Month\") = 1");
                    table.ForeignKey(
                        name: "FK_bill_recurring_charge_month_bill_document_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_recurring_charge_month_bill_recurring_charge_ChargeId",
                        column: x => x.ChargeId,
                        principalTable: "bill_recurring_charge",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_document_event",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    EventTypeId = table.Column<short>(type: "smallint", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PaymentId = table.Column<int>(type: "integer", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_document_event", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_document_event_bill_document_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_bill_document_event_bill_document_event_type_EventTypeId",
                        column: x => x.EventTypeId,
                        principalTable: "bill_document_event_type",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_document_event_bill_payment_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "bill_payment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_document_event_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "bill_document_event_type",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Created" },
                    { (short)2, "Issued" },
                    { (short)3, "Payment recorded" },
                    { (short)4, "Payment voided" },
                    { (short)5, "Voided" },
                    { (short)6, "Closed" },
                    { (short)7, "Archived" },
                    { (short)8, "Unarchived" }
                });

            migrationBuilder.InsertData(
                table: "bill_document_status",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)8, "Issued" },
                    { (short)9, "Void" },
                    { (short)10, "Closed" }
                });

            migrationBuilder.InsertData(
                table: "bill_payment_method",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Check" },
                    { (short)2, "Cash" },
                    { (short)3, "ACH / Bank transfer" },
                    { (short)4, "Card (recorded by hand)" },
                    { (short)5, "Other" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_IssuedByUserId",
                table: "bill_document",
                column: "IssuedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_open_invoice",
                table: "bill_document",
                columns: new[] { "SellerCompanyId", "BuyerCompanyId", "DueDate" },
                filter: "\"DocumentTypeId\" = 3 AND \"StatusId\" = 8 AND \"PaidAmount\" + \"WrittenOffAmount\" < \"Total\"");

            migrationBuilder.CreateIndex(
                name: "UX_bill_document_source_order",
                table: "bill_document",
                column: "SourceOrderId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_bill_document_invoice_money",
                table: "bill_document",
                sql: "\"DocumentTypeId\" <> 3 OR (\"PaidAmount\" >= 0 AND \"WrittenOffAmount\" >= 0 AND \"PaidAmount\" + \"WrittenOffAmount\" <= \"Total\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_bill_document_invoice_only",
                table: "bill_document",
                sql: "\"DocumentTypeId\" = 3 OR (\"PaidAmount\" = 0 AND \"WrittenOffAmount\" = 0 AND NOT \"IsArchived\" AND \"DueDate\" IS NULL AND \"IssuedAt\" IS NULL AND \"IssuedByUserId\" IS NULL AND \"BilledMonth\" IS NULL AND \"BuyerName\" IS NULL AND \"BuyerAddress\" IS NULL AND \"BuyerContactName\" IS NULL AND \"BuyerContactEmail\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_bill_document_invoice_snapshot",
                table: "bill_document",
                sql: "(\"IssuedAt\" IS NULL AND \"BuyerName\" IS NULL AND \"BuyerAddress\" IS NULL AND \"BuyerContactName\" IS NULL AND \"BuyerContactEmail\" IS NULL) OR (\"IssuedAt\" IS NOT NULL AND \"BuyerName\" IS NOT NULL AND char_length(btrim(\"BuyerName\")) > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_bill_document_invoice_source",
                table: "bill_document",
                sql: "(\"SourceOrderId\" IS NULL OR \"BilledMonth\" IS NULL) AND (\"BilledMonth\" IS NULL OR EXTRACT(DAY FROM \"BilledMonth\") = 1)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_bill_document_invoice_state",
                table: "bill_document",
                sql: "\"DocumentTypeId\" <> 3 OR (\"StatusId\" = 1 AND \"IssuedAt\" IS NULL AND \"DueDate\" IS NULL AND \"IssuedByUserId\" IS NULL AND \"ClosedAt\" IS NULL AND \"ClosedByUserId\" IS NULL AND \"CancelReason\" IS NULL AND \"PaidAmount\" = 0 AND \"WrittenOffAmount\" = 0) OR (\"StatusId\" = 8 AND \"IssuedAt\" IS NOT NULL AND \"IssuedByUserId\" IS NOT NULL AND \"DueDate\" IS NOT NULL AND \"DueDate\" >= \"IssueDate\" AND \"ClosedAt\" IS NULL AND \"ClosedByUserId\" IS NULL AND \"CancelReason\" IS NULL AND \"WrittenOffAmount\" = 0 AND \"Total\" > 0) OR (\"StatusId\" = 9 AND \"ClosedAt\" IS NOT NULL AND \"ClosedByUserId\" IS NOT NULL AND \"CancelReason\" IS NOT NULL AND char_length(btrim(\"CancelReason\")) > 0 AND \"PaidAmount\" = 0 AND \"WrittenOffAmount\" = 0 AND (\"IssuedAt\" IS NULL OR \"DueDate\" IS NOT NULL)) OR (\"StatusId\" = 10 AND \"IssuedAt\" IS NOT NULL AND \"ClosedAt\" IS NOT NULL AND \"ClosedByUserId\" IS NOT NULL AND \"CancelReason\" IS NOT NULL AND char_length(btrim(\"CancelReason\")) > 0 AND \"WrittenOffAmount\" > 0 AND \"PaidAmount\" + \"WrittenOffAmount\" = \"Total\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_bill_document_sale_fields",
                table: "bill_document",
                sql: "(\"DocumentTypeId\" = 2 AND \"SourceQuoteId\" IS NOT NULL AND \"DiscountPercent\" IS NOT NULL AND \"DiscountPercent\" BETWEEN 0 AND 100 AND \"DiscountAmount\" IS NOT NULL AND \"DiscountAmount\" >= 0 AND \"ShippingCost\" IS NOT NULL AND \"ShippingCost\" >= 0 AND \"PaymentTermId\" IS NOT NULL AND \"SourceOrderId\" IS NULL) OR (\"DocumentTypeId\" = 3 AND \"SourceQuoteId\" IS NULL AND \"ExpiryDate\" IS NULL AND \"PaymentTermId\" IS NOT NULL AND \"DiscountPercent\" IS NOT NULL AND \"DiscountPercent\" BETWEEN 0 AND 100 AND \"DiscountAmount\" IS NOT NULL AND \"DiscountAmount\" >= 0 AND \"ShippingCost\" IS NOT NULL AND \"ShippingCost\" >= 0) OR (\"DocumentTypeId\" NOT IN (2, 3) AND \"SourceQuoteId\" IS NULL AND \"SourceOrderId\" IS NULL AND \"DiscountPercent\" IS NULL AND \"DiscountAmount\" IS NULL AND \"ShippingMethodId\" IS NULL AND \"ShippingCost\" IS NULL AND \"ShipToAddress\" IS NULL AND \"PaymentTermId\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_bill_document_status_by_type",
                table: "bill_document",
                sql: "(\"DocumentTypeId\" = 1 AND \"StatusId\" BETWEEN 1 AND 4) OR (\"DocumentTypeId\" = 2 AND \"StatusId\" BETWEEN 5 AND 7) OR (\"DocumentTypeId\" = 3 AND \"StatusId\" IN (1, 8, 9, 10)) OR \"DocumentTypeId\" > 3");

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_event_document",
                table: "bill_document_event",
                columns: new[] { "DocumentId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_event_EventTypeId",
                table: "bill_document_event",
                column: "EventTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_event_PaymentId",
                table: "bill_document_event",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_event_UserId",
                table: "bill_document_event",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_payment_buyer_date",
                table: "bill_payment",
                columns: new[] { "SellerCompanyId", "BuyerCompanyId", "PaymentDate" });

            migrationBuilder.CreateIndex(
                name: "IX_bill_payment_BuyerCompanyId",
                table: "bill_payment",
                column: "BuyerCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_payment_CreatedByUserId",
                table: "bill_payment",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_payment_invoice",
                table: "bill_payment",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_payment_MethodId",
                table: "bill_payment",
                column: "MethodId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_payment_seller_date",
                table: "bill_payment",
                columns: new[] { "SellerCompanyId", "PaymentDate" });

            migrationBuilder.CreateIndex(
                name: "IX_bill_payment_VoidedByUserId",
                table: "bill_payment",
                column: "VoidedByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_payment_number",
                table: "bill_payment",
                columns: new[] { "SellerCompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_recurring_charge_buyer",
                table: "bill_recurring_charge",
                columns: new[] { "SellerCompanyId", "BuyerCompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_bill_recurring_charge_BuyerCompanyId",
                table: "bill_recurring_charge",
                column: "BuyerCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_recurring_charge_BuyerContactUserId",
                table: "bill_recurring_charge",
                column: "BuyerContactUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_recurring_charge_order",
                table: "bill_recurring_charge",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_recurring_charge_ProductId",
                table: "bill_recurring_charge",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_recurring_charge_order_line",
                table: "bill_recurring_charge",
                column: "OrderLineId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_recurring_charge_month_invoice",
                table: "bill_recurring_charge_month",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_recurring_charge_month",
                table: "bill_recurring_charge_month",
                columns: new[] { "ChargeId", "Month" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_bill_document_bill_document_SourceOrderId",
                table: "bill_document",
                column: "SourceOrderId",
                principalTable: "bill_document",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_bill_document_user_IssuedByUserId",
                table: "bill_document",
                column: "IssuedByUserId",
                principalTable: "user",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Backfill (last, once the tables and their unique indexes exist): one recurring charge for every recurring line of an order completed before item 15,
            // billed from the UTC month of ClosedAt (a SQL migration cannot read the seller's time zone). The monthly amount is DocumentRules.MonthlyOf: a yearly unit divides by 12.
            migrationBuilder.Sql("""
                INSERT INTO bill_recurring_charge ("SellerCompanyId", "BuyerCompanyId", "BuyerContactUserId", "OrderId", "OrderLineId", "ProductId", "Sku", "Name", "Quantity", "Unit", "MonthlyAmount", "StartMonth", "CreationDate")
                SELECT d."SellerCompanyId", d."BuyerCompanyId", d."BuyerContactUserId", d."Id", l."Id", l."ProductId", l."Sku", l."Name", l."Quantity", l."Unit",
                       CASE WHEN lower(btrim(l."Unit")) LIKE '%/yr' THEN round(l."LineAmount" / 12, 2) ELSE l."LineAmount" END,
                       date_trunc('month', d."ClosedAt" AT TIME ZONE 'UTC')::date, d."ClosedAt"
                FROM bill_document d
                JOIN bill_document_line l ON l."DocumentId" = d."Id"
                WHERE d."DocumentTypeId" = 2 AND d."StatusId" = 6 AND l."IsRecurring"
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Down for scratch and development only: it DELETES every invoice, payment, recurring charge, claim and activity entry (their data is lost), and the PAY and INV number counters.
            migrationBuilder.DropTable(name: "bill_document_event");
            migrationBuilder.DropTable(name: "bill_recurring_charge_month");
            migrationBuilder.DropTable(name: "bill_payment");
            migrationBuilder.DropTable(name: "bill_recurring_charge");
            migrationBuilder.Sql("DELETE FROM bill_document_counter WHERE \"DocumentTypeId\" IN (3, 4);");
            migrationBuilder.Sql("DELETE FROM bill_document WHERE \"DocumentTypeId\" = 3;");

            migrationBuilder.DropForeignKey(
                name: "FK_bill_document_bill_document_SourceOrderId",
                table: "bill_document");

            migrationBuilder.DropForeignKey(
                name: "FK_bill_document_user_IssuedByUserId",
                table: "bill_document");

            migrationBuilder.DropIndex(
                name: "IX_bill_document_IssuedByUserId",
                table: "bill_document");

            migrationBuilder.DropIndex(
                name: "IX_bill_document_open_invoice",
                table: "bill_document");

            migrationBuilder.DropIndex(
                name: "UX_bill_document_source_order",
                table: "bill_document");

            migrationBuilder.DropCheckConstraint(
                name: "CK_bill_document_invoice_money",
                table: "bill_document");

            migrationBuilder.DropCheckConstraint(
                name: "CK_bill_document_invoice_only",
                table: "bill_document");

            migrationBuilder.DropCheckConstraint(
                name: "CK_bill_document_invoice_snapshot",
                table: "bill_document");

            migrationBuilder.DropCheckConstraint(
                name: "CK_bill_document_invoice_source",
                table: "bill_document");

            migrationBuilder.DropCheckConstraint(
                name: "CK_bill_document_invoice_state",
                table: "bill_document");

            migrationBuilder.DropCheckConstraint(
                name: "CK_bill_document_sale_fields",
                table: "bill_document");

            migrationBuilder.DropCheckConstraint(
                name: "CK_bill_document_status_by_type",
                table: "bill_document");

            migrationBuilder.DropColumn(name: "BilledMonth", table: "bill_document");
            migrationBuilder.DropColumn(name: "BuyerAddress", table: "bill_document");
            migrationBuilder.DropColumn(name: "BuyerContactEmail", table: "bill_document");
            migrationBuilder.DropColumn(name: "BuyerContactName", table: "bill_document");
            migrationBuilder.DropColumn(name: "BuyerName", table: "bill_document");
            migrationBuilder.DropColumn(name: "DueDate", table: "bill_document");
            migrationBuilder.DropColumn(name: "IsArchived", table: "bill_document");
            migrationBuilder.DropColumn(name: "IssuedAt", table: "bill_document");
            migrationBuilder.DropColumn(name: "IssuedByUserId", table: "bill_document");
            migrationBuilder.DropColumn(name: "PaidAmount", table: "bill_document");
            migrationBuilder.DropColumn(name: "SourceOrderId", table: "bill_document");
            migrationBuilder.DropColumn(name: "WrittenOffAmount", table: "bill_document");

            migrationBuilder.DropTable(name: "bill_payment_method");
            migrationBuilder.DropTable(name: "bill_document_event_type");

            migrationBuilder.DeleteData(
                table: "bill_document_status",
                keyColumn: "Id",
                keyValue: (short)8);

            migrationBuilder.DeleteData(
                table: "bill_document_status",
                keyColumn: "Id",
                keyValue: (short)9);

            migrationBuilder.DeleteData(
                table: "bill_document_status",
                keyColumn: "Id",
                keyValue: (short)10);

            migrationBuilder.AddCheckConstraint(
                name: "CK_bill_document_order_fields",
                table: "bill_document",
                sql: "(\"DocumentTypeId\" = 2 AND \"SourceQuoteId\" IS NOT NULL AND \"DiscountPercent\" IS NOT NULL AND \"DiscountPercent\" BETWEEN 0 AND 100 AND \"DiscountAmount\" IS NOT NULL AND \"DiscountAmount\" >= 0 AND \"ShippingCost\" IS NOT NULL AND \"ShippingCost\" >= 0 AND \"PaymentTermId\" IS NOT NULL) OR (\"DocumentTypeId\" <> 2 AND \"SourceQuoteId\" IS NULL AND \"DiscountPercent\" IS NULL AND \"DiscountAmount\" IS NULL AND \"ShippingMethodId\" IS NULL AND \"ShippingCost\" IS NULL AND \"ShipToAddress\" IS NULL AND \"PaymentTermId\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_bill_document_status_by_type",
                table: "bill_document",
                sql: "(\"DocumentTypeId\" = 1 AND \"StatusId\" BETWEEN 1 AND 4) OR (\"DocumentTypeId\" = 2 AND \"StatusId\" BETWEEN 5 AND 7) OR \"DocumentTypeId\" > 2");
        }
    }
}
