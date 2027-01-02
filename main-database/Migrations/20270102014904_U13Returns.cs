using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class U13Returns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ReturnId",
                table: "bill_payment",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReturnedUnits",
                table: "bill_order_line_progress",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ReturnId",
                table: "bill_account_credit",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "bill_payment_issue_mark",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SellerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    InvoiceId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    ResolvedByUserId = table.Column<int>(type: "integer", nullable: false),
                    ResolvedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReopenedByUserId = table.Column<int>(type: "integer", nullable: true),
                    ReopenedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_payment_issue_mark", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_payment_issue_mark_bill_document_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_payment_issue_mark_company_SellerCompanyId",
                        column: x => x.SellerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_payment_issue_mark_user_ReopenedByUserId",
                        column: x => x.ReopenedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_payment_issue_mark_user_ResolvedByUserId",
                        column: x => x.ResolvedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_quote_reminder",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SellerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    QuoteId = table.Column<int>(type: "integer", nullable: false),
                    SentByUserId = table.Column<int>(type: "integer", nullable: false),
                    SentAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SentTo = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_quote_reminder", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_quote_reminder_bill_document_QuoteId",
                        column: x => x.QuoteId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_bill_quote_reminder_company_SellerCompanyId",
                        column: x => x.SellerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_quote_reminder_user_SentByUserId",
                        column: x => x.SentByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_return",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SellerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    BuyerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    OrderId = table.Column<int>(type: "integer", nullable: false),
                    LineId = table.Column<int>(type: "integer", nullable: false),
                    ShipmentItemId = table.Column<int>(type: "integer", nullable: true),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    ResolutionId = table.Column<short>(type: "smallint", nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    DeliveredDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Serials = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ExceptionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RequestedByUserId = table.Column<int>(type: "integer", nullable: false),
                    RequestedByStaff = table.Column<bool>(type: "boolean", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FeePercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    FeeAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    FinalFeeAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    FeeReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    FeeChangedByUserId = table.Column<int>(type: "integer", nullable: true),
                    FeeChangedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SendTo = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    SendBy = table.Column<DateOnly>(type: "date", nullable: true),
                    ReplacementFirst = table.Column<bool>(type: "boolean", nullable: false),
                    SellerPaysShipping = table.Column<bool>(type: "boolean", nullable: false),
                    Carrier = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    TrackingNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ReceivedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ConditionId = table.Column<short>(type: "smallint", nullable: true),
                    ReceiveNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CloseNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReplacementShippedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ReplacementCarrier = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ReplacementTracking = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ReplacementSerials = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    InvoiceId = table.Column<int>(type: "integer", nullable: true),
                    ValueAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    TakenOffAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    CreditedAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    RefundAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    StockItemId = table.Column<int>(type: "integer", nullable: true),
                    PlanNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_return", x => x.Id);
                    table.CheckConstraint("CK_bill_return_quantity", "\"Quantity\" > 0");
                    table.ForeignKey(
                        name: "FK_bill_return_bill_document_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_return_bill_document_OrderId",
                        column: x => x.OrderId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_return_bill_document_line_LineId",
                        column: x => x.LineId,
                        principalTable: "bill_document_line",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_return_bill_shipment_item_ShipmentItemId",
                        column: x => x.ShipmentItemId,
                        principalTable: "bill_shipment_item",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_return_company_BuyerCompanyId",
                        column: x => x.BuyerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_return_company_SellerCompanyId",
                        column: x => x.SellerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_return_stock_item_StockItemId",
                        column: x => x.StockItemId,
                        principalTable: "stock_item",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_return_user_FeeChangedByUserId",
                        column: x => x.FeeChangedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_return_user_RequestedByUserId",
                        column: x => x.RequestedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_return_event",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReturnId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    InternalNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_return_event", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_return_event_bill_return_ReturnId",
                        column: x => x.ReturnId,
                        principalTable: "bill_return",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_return_event_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "bill_document_event_type",
                columns: new[] { "Id", "Name" },
                values: new object[] { (short)9, "Refund recorded" });

            migrationBuilder.InsertData(
                table: "bill_payment_method",
                columns: new[] { "Id", "Name" },
                values: new object[] { (short)8, "Return" });

            migrationBuilder.CreateIndex(
                name: "UX_bill_payment_ReturnId",
                table: "bill_payment",
                column: "ReturnId",
                unique: true,
                filter: "\"ReturnId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_bill_account_credit_ReturnId",
                table: "bill_account_credit",
                column: "ReturnId",
                unique: true,
                filter: "\"ReturnId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_bill_payment_issue_mark_ReopenedByUserId",
                table: "bill_payment_issue_mark",
                column: "ReopenedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_payment_issue_mark_ResolvedByUserId",
                table: "bill_payment_issue_mark",
                column: "ResolvedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_payment_issue_mark_SellerCompanyId",
                table: "bill_payment_issue_mark",
                column: "SellerCompanyId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_payment_issue_mark_open",
                table: "bill_payment_issue_mark",
                columns: new[] { "InvoiceId", "KindId" },
                unique: true,
                filter: "\"ReopenedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_bill_quote_reminder_quote",
                table: "bill_quote_reminder",
                columns: new[] { "QuoteId", "SentAt" });

            migrationBuilder.CreateIndex(
                name: "IX_bill_quote_reminder_SellerCompanyId",
                table: "bill_quote_reminder",
                column: "SellerCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_quote_reminder_SentByUserId",
                table: "bill_quote_reminder",
                column: "SentByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_return_BuyerCompanyId",
                table: "bill_return",
                column: "BuyerCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_return_FeeChangedByUserId",
                table: "bill_return",
                column: "FeeChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_return_InvoiceId",
                table: "bill_return",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_return_LineId",
                table: "bill_return",
                column: "LineId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_return_OrderId",
                table: "bill_return",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_return_RequestedByUserId",
                table: "bill_return",
                column: "RequestedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_return_ShipmentItemId",
                table: "bill_return",
                column: "ShipmentItemId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_return_status",
                table: "bill_return",
                columns: new[] { "SellerCompanyId", "StatusId" });

            migrationBuilder.CreateIndex(
                name: "IX_bill_return_StockItemId",
                table: "bill_return",
                column: "StockItemId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_return_number",
                table: "bill_return",
                columns: new[] { "SellerCompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_return_event_ReturnId",
                table: "bill_return_event",
                column: "ReturnId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_return_event_UserId",
                table: "bill_return_event",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_bill_account_credit_bill_return_ReturnId",
                table: "bill_account_credit",
                column: "ReturnId",
                principalTable: "bill_return",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_bill_payment_bill_return_ReturnId",
                table: "bill_payment",
                column: "ReturnId",
                principalTable: "bill_return",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_bill_account_credit_bill_return_ReturnId",
                table: "bill_account_credit");

            migrationBuilder.DropForeignKey(
                name: "FK_bill_payment_bill_return_ReturnId",
                table: "bill_payment");

            migrationBuilder.DropIndex(
                name: "UX_bill_payment_ReturnId",
                table: "bill_payment");

            migrationBuilder.DropIndex(
                name: "UX_bill_account_credit_ReturnId",
                table: "bill_account_credit");

            migrationBuilder.DeleteData(
                table: "bill_document_event_type",
                keyColumn: "Id",
                keyValue: (short)9);

            migrationBuilder.DeleteData(
                table: "bill_payment_method",
                keyColumn: "Id",
                keyValue: (short)8);
        }
    }
}
