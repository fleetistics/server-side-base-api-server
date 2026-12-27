using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bill_catalog_section",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SellerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_catalog_section", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_catalog_section_company_SellerCompanyId",
                        column: x => x.SellerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_product_price_change",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProductId = table.Column<int>(type: "integer", nullable: false),
                    PricingUnitId = table.Column<short>(type: "smallint", nullable: true),
                    FromQty = table.Column<int>(type: "integer", nullable: true),
                    OldPrice = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    NewPrice = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_product_price_change", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_product_price_change_bill_pricing_unit_PricingUnitId",
                        column: x => x.PricingUnitId,
                        principalTable: "bill_pricing_unit",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_product_price_change_bill_product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "bill_product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_product_price_change_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_product_detail",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProductId = table.Column<int>(type: "integer", nullable: false),
                    SectionId = table.Column<int>(type: "integer", nullable: true),
                    Group = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    PartNumber = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Cost = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    PriceNotSet = table.Column<bool>(type: "boolean", nullable: false),
                    Taxable = table.Column<bool>(type: "boolean", nullable: false),
                    DeliveryId = table.Column<short>(type: "smallint", nullable: true),
                    SupplierPartNumber = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    RequiredProductId = table.Column<int>(type: "integer", nullable: true),
                    StartDays = table.Column<int>(type: "integer", nullable: false),
                    AgreementMonths = table.Column<int>(type: "integer", nullable: true),
                    CheckNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_product_detail", x => x.Id);
                    table.CheckConstraint("CK_bill_product_detail_cost", "\"Cost\" IS NULL OR (\"Cost\" >= 0 AND \"Cost\" <= 1000000.00)");
                    table.CheckConstraint("CK_bill_product_detail_delivery", "\"DeliveryId\" IS NULL OR \"DeliveryId\" IN (1, 2)");
                    table.CheckConstraint("CK_bill_product_detail_months", "\"AgreementMonths\" IS NULL OR \"AgreementMonths\" BETWEEN 1 AND 120");
                    table.CheckConstraint("CK_bill_product_detail_start_days", "\"StartDays\" BETWEEN 0 AND 90");
                    table.ForeignKey(
                        name: "FK_bill_product_detail_bill_catalog_section_SectionId",
                        column: x => x.SectionId,
                        principalTable: "bill_catalog_section",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_product_detail_bill_product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "bill_product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_product_detail_bill_product_RequiredProductId",
                        column: x => x.RequiredProductId,
                        principalTable: "bill_product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "bill_product_category",
                columns: new[] { "Id", "IsPhysical", "IsRecurring", "Name" },
                values: new object[] { (short)5, false, false, "Fee" });

            migrationBuilder.CreateIndex(
                name: "IX_bill_catalog_section_SellerCompanyId",
                table: "bill_catalog_section",
                column: "SellerCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_product_detail_RequiredProductId",
                table: "bill_product_detail",
                column: "RequiredProductId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_product_detail_SectionId",
                table: "bill_product_detail",
                column: "SectionId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_product_detail_ProductId",
                table: "bill_product_detail",
                column: "ProductId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_product_price_change_PricingUnitId",
                table: "bill_product_price_change",
                column: "PricingUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_product_price_change_ProductId_Date",
                table: "bill_product_price_change",
                columns: new[] { "ProductId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_bill_product_price_change_UserId",
                table: "bill_product_price_change",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "bill_product_category",
                keyColumn: "Id",
                keyValue: (short)5);
        }
    }
}
