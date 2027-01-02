using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class U13OrderCare : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SignerTitle",
                table: "bill_quote_signature",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UserAgent",
                table: "bill_quote_signature",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "bill_delivery_location",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    BuyerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    Street = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    City = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    State = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    Zip = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    ContactName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    ContactPhone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    AccessNotes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_delivery_location", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_delivery_location_company_BuyerCompanyId",
                        column: x => x.BuyerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_delivery_location_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_order_site",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OrderId = table.Column<int>(type: "integer", nullable: false),
                    Street = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    City = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    State = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    Zip = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    ContactName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    ContactPhone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    InstallDate = table.Column<DateOnly>(type: "date", nullable: true),
                    AccessNotes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    UpdatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_order_site", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_order_site_bill_document_OrderId",
                        column: x => x.OrderId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_order_site_user_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_quote_request",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SellerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    BuyerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    RequestedByUserId = table.Column<int>(type: "integer", nullable: false),
                    Need = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Vehicles = table.Column<int>(type: "integer", nullable: true),
                    NeededBy = table.Column<DateOnly>(type: "date", nullable: true),
                    SourceOrderId = table.Column<int>(type: "integer", nullable: true),
                    QuoteId = table.Column<int>(type: "integer", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedByUserId = table.Column<int>(type: "integer", nullable: true),
                    CloseNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_quote_request", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_quote_request_bill_document_QuoteId",
                        column: x => x.QuoteId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_bill_quote_request_bill_document_SourceOrderId",
                        column: x => x.SourceOrderId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_quote_request_company_BuyerCompanyId",
                        column: x => x.BuyerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_quote_request_company_SellerCompanyId",
                        column: x => x.SellerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_quote_request_user_ClosedByUserId",
                        column: x => x.ClosedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_quote_request_user_RequestedByUserId",
                        column: x => x.RequestedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_shipment",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OrderId = table.Column<int>(type: "integer", nullable: false),
                    SellerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    ShippedDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CancelledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancelledByUserId = table.Column<int>(type: "integer", nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_shipment", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_shipment_bill_document_OrderId",
                        column: x => x.OrderId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_shipment_company_SellerCompanyId",
                        column: x => x.SellerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_shipment_user_CancelledByUserId",
                        column: x => x.CancelledByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_shipment_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_quote_request_item",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RequestId = table.Column<int>(type: "integer", nullable: false),
                    ProductId = table.Column<int>(type: "integer", nullable: false),
                    Sku = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_quote_request_item", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_quote_request_item_bill_quote_request_RequestId",
                        column: x => x.RequestId,
                        principalTable: "bill_quote_request",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "bill_shipment_item",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ShipmentId = table.Column<int>(type: "integer", nullable: false),
                    LineId = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    SourceId = table.Column<short>(type: "smallint", nullable: false),
                    Supplier = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SupplierPo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Carrier = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    TrackingNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ExpectedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    SerialNumbers = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Imeis = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    DeliveredDate = table.Column<DateOnly>(type: "date", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_shipment_item", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_shipment_item_bill_document_line_LineId",
                        column: x => x.LineId,
                        principalTable: "bill_document_line",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_shipment_item_bill_shipment_ShipmentId",
                        column: x => x.ShipmentId,
                        principalTable: "bill_shipment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_shipment_photo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ShipmentId = table.Column<int>(type: "integer", nullable: false),
                    FileName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Size = table.Column<long>(type: "bigint", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_shipment_photo", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_shipment_photo_bill_shipment_ShipmentId",
                        column: x => x.ShipmentId,
                        principalTable: "bill_shipment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_shipment_photo_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_bill_delivery_location_BuyerCompanyId",
                table: "bill_delivery_location",
                column: "BuyerCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_delivery_location_user",
                table: "bill_delivery_location",
                columns: new[] { "UserId", "BuyerCompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_bill_order_site_UpdatedByUserId",
                table: "bill_order_site",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_order_site_OrderId",
                table: "bill_order_site",
                column: "OrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_quote_request_buyer",
                table: "bill_quote_request",
                columns: new[] { "BuyerCompanyId", "SellerCompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_bill_quote_request_ClosedByUserId",
                table: "bill_quote_request",
                column: "ClosedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_quote_request_RequestedByUserId",
                table: "bill_quote_request",
                column: "RequestedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_quote_request_seller",
                table: "bill_quote_request",
                columns: new[] { "SellerCompanyId", "ClosedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_bill_quote_request_SourceOrderId",
                table: "bill_quote_request",
                column: "SourceOrderId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_quote_request_QuoteId",
                table: "bill_quote_request",
                column: "QuoteId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_quote_request_item_RequestId",
                table: "bill_quote_request_item",
                column: "RequestId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_shipment_CancelledByUserId",
                table: "bill_shipment",
                column: "CancelledByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_shipment_CreatedByUserId",
                table: "bill_shipment",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_shipment_SellerCompanyId",
                table: "bill_shipment",
                column: "SellerCompanyId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_shipment_number",
                table: "bill_shipment",
                columns: new[] { "OrderId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_shipment_item_LineId",
                table: "bill_shipment_item",
                column: "LineId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_shipment_item_line",
                table: "bill_shipment_item",
                columns: new[] { "ShipmentId", "LineId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_shipment_photo_CreatedByUserId",
                table: "bill_shipment_photo",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_shipment_photo_ShipmentId",
                table: "bill_shipment_photo",
                column: "ShipmentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
