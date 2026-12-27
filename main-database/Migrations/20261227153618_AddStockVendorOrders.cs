using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddStockVendorOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "stock_vendor_order",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    VendorCompanyId = table.Column<int>(type: "integer", nullable: false),
                    VendorName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    OrderDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DeliveryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ShipTo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ShippingMethodId = table.Column<short>(type: "smallint", nullable: true),
                    PaymentTermId = table.Column<short>(type: "smallint", nullable: true),
                    RequestedByUserId = table.Column<int>(type: "integer", nullable: false),
                    RequestedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    OrgUnitId = table.Column<int>(type: "integer", nullable: true),
                    Subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ShippingCost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TaxAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    ClosedShort = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_vendor_order", x => x.Id);
                    table.CheckConstraint("CK_stock_vendor_order_ClosedShort", "NOT \"ClosedShort\" OR \"StatusId\" IN (3, 4)");
                    table.CheckConstraint("CK_stock_vendor_order_Dates", "\"DeliveryDate\" IS NULL OR \"DeliveryDate\" >= \"OrderDate\"");
                    table.CheckConstraint("CK_stock_vendor_order_Ids", "\"StatusId\" IN (1, 2, 3, 4, 5) AND (\"ShippingMethodId\" IS NULL OR \"ShippingMethodId\" IN (1, 2, 3, 4, 5)) AND (\"PaymentTermId\" IS NULL OR \"PaymentTermId\" IN (1, 2, 3, 4, 5))");
                    table.CheckConstraint("CK_stock_vendor_order_Money", "\"Subtotal\" >= 0 AND \"ShippingCost\" >= 0 AND \"TaxAmount\" >= 0 AND \"Total\" = \"Subtotal\" + \"ShippingCost\" + \"TaxAmount\"");
                    table.ForeignKey(
                        name: "FK_stock_vendor_order_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_vendor_order_company_VendorCompanyId",
                        column: x => x.VendorCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_vendor_order_org_unit_OrgUnitId",
                        column: x => x.OrgUnitId,
                        principalTable: "org_unit",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_stock_vendor_order_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_vendor_order_user_RequestedByUserId",
                        column: x => x.RequestedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_vendor_order_line",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OrderId = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PartNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    BundlePrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    BundleQuantity = table.Column<int>(type: "integer", nullable: false),
                    MinOrder = table.Column<int>(type: "integer", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Received = table.Column<int>(type: "integer", nullable: false),
                    Broken = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_vendor_order_line", x => x.Id);
                    table.CheckConstraint("CK_stock_vendor_order_line_Quantities", "\"Quantity\" >= 1 AND \"Broken\" >= 0 AND \"Broken\" <= \"Received\" AND \"Received\" <= \"Quantity\"");
                    table.ForeignKey(
                        name: "FK_stock_vendor_order_line_stock_item_ItemId",
                        column: x => x.ItemId,
                        principalTable: "stock_item",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_vendor_order_line_stock_vendor_order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "stock_vendor_order",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "stock_vendor_order_receipt",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OrderId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_vendor_order_receipt", x => x.Id);
                    table.ForeignKey(
                        name: "FK_stock_vendor_order_receipt_stock_vendor_order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "stock_vendor_order",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_vendor_order_receipt_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_vendor_order_event",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OrderId = table.Column<int>(type: "integer", nullable: false),
                    TypeId = table.Column<short>(type: "smallint", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReceiptId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_vendor_order_event", x => x.Id);
                    table.CheckConstraint("CK_stock_vendor_order_event_TypeId", "\"TypeId\" IN (1, 2, 3, 4, 5, 6, 7)");
                    table.ForeignKey(
                        name: "FK_stock_vendor_order_event_stock_vendor_order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "stock_vendor_order",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_vendor_order_event_stock_vendor_order_receipt_Receipt~",
                        column: x => x.ReceiptId,
                        principalTable: "stock_vendor_order_receipt",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_vendor_order_event_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_vendor_order_receipt_line",
                columns: table => new
                {
                    ReceiptId = table.Column<int>(type: "integer", nullable: false),
                    LineId = table.Column<int>(type: "integer", nullable: false),
                    Received = table.Column<int>(type: "integer", nullable: false),
                    Broken = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_vendor_order_receipt_line", x => new { x.ReceiptId, x.LineId });
                    table.CheckConstraint("CK_stock_vendor_order_receipt_line_Quantities", "\"Received\" >= 1 AND \"Broken\" >= 0 AND \"Broken\" <= \"Received\"");
                    table.ForeignKey(
                        name: "FK_stock_vendor_order_receipt_line_stock_vendor_order_line_Lin~",
                        column: x => x.LineId,
                        principalTable: "stock_vendor_order_line",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_vendor_order_receipt_line_stock_vendor_order_receipt_~",
                        column: x => x.ReceiptId,
                        principalTable: "stock_vendor_order_receipt",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "bill_document_type",
                columns: new[] { "Id", "Name", "Prefix" },
                values: new object[] { (short)5, "Purchase order", "PO" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_vendor_order_CompanyId_Number",
                table: "stock_vendor_order",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_vendor_order_CompanyId_StatusId_OrderDate",
                table: "stock_vendor_order",
                columns: new[] { "CompanyId", "StatusId", "OrderDate" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_vendor_order_CreatedByUserId",
                table: "stock_vendor_order",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_vendor_order_OrgUnitId",
                table: "stock_vendor_order",
                column: "OrgUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_vendor_order_RequestedByUserId",
                table: "stock_vendor_order",
                column: "RequestedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_vendor_order_VendorCompanyId",
                table: "stock_vendor_order",
                column: "VendorCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_vendor_order_event_OrderId",
                table: "stock_vendor_order_event",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_vendor_order_event_ReceiptId",
                table: "stock_vendor_order_event",
                column: "ReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_vendor_order_event_UserId",
                table: "stock_vendor_order_event",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_vendor_order_line_ItemId",
                table: "stock_vendor_order_line",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_vendor_order_line_OrderId_ItemId",
                table: "stock_vendor_order_line",
                columns: new[] { "OrderId", "ItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_vendor_order_receipt_OrderId",
                table: "stock_vendor_order_receipt",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_vendor_order_receipt_UserId",
                table: "stock_vendor_order_receipt",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_vendor_order_receipt_line_LineId",
                table: "stock_vendor_order_receipt_line",
                column: "LineId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
