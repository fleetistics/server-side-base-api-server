using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class CreateBillingManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bill_pricing_unit",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_pricing_unit", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "bill_product_category",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    IsRecurring = table.Column<bool>(type: "boolean", nullable: false),
                    IsPhysical = table.Column<bool>(type: "boolean", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_product_category", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "bill_service_level",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_service_level", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "bill_product",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SellerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    Sku = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false, collation: "case_insensitive"),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CategoryId = table.Column<short>(type: "smallint", nullable: false),
                    Price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    ServiceLevelId = table.Column<short>(type: "smallint", nullable: false),
                    MaxLicenses = table.Column<int>(type: "integer", nullable: false),
                    VendorCompanyId = table.Column<int>(type: "integer", nullable: true),
                    VendorContact = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    VendorPhone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_product", x => x.Id);
                    table.CheckConstraint("CK_bill_product_licenses", "\"MaxLicenses\" BETWEEN 1 AND 10000 AND (\"ServiceLevelId\" <> 1 OR \"MaxLicenses\" = 1)");
                    table.CheckConstraint("CK_bill_product_name_not_blank", "char_length(btrim(\"Name\")) > 0");
                    table.CheckConstraint("CK_bill_product_price_range", "\"Price\" >= 0 AND \"Price\" <= 1000000.00");
                    table.CheckConstraint("CK_bill_product_sku", "\"Sku\" COLLATE \"C\" ~ '^[A-Za-z0-9._-]+$'");
                    table.ForeignKey(
                        name: "FK_bill_product_bill_product_category_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "bill_product_category",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_product_bill_service_level_ServiceLevelId",
                        column: x => x.ServiceLevelId,
                        principalTable: "bill_service_level",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_product_company_SellerCompanyId",
                        column: x => x.SellerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_product_company_VendorCompanyId",
                        column: x => x.VendorCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_price_tier",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProductId = table.Column<int>(type: "integer", nullable: false),
                    PricingUnitId = table.Column<short>(type: "smallint", nullable: false),
                    FromQty = table.Column<int>(type: "integer", nullable: false),
                    ToQty = table.Column<int>(type: "integer", nullable: true),
                    WholesalePrice = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    RetailPrice = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_price_tier", x => x.Id);
                    table.CheckConstraint("CK_bill_price_tier_price", "\"WholesalePrice\" BETWEEN 0 AND 1000000.00 AND \"RetailPrice\" BETWEEN 0 AND 1000000.00");
                    table.CheckConstraint("CK_bill_price_tier_qty", "\"FromQty\" BETWEEN 0 AND 1000000 AND (\"ToQty\" IS NULL OR (\"ToQty\" >= \"FromQty\" AND \"ToQty\" <= 1000000))");
                    table.ForeignKey(
                        name: "FK_bill_price_tier_bill_pricing_unit_PricingUnitId",
                        column: x => x.PricingUnitId,
                        principalTable: "bill_pricing_unit",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_price_tier_bill_product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "bill_product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "bill_pricing_unit",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Users" },
                    { (short)2, "Assets" },
                    { (short)3, "Items" },
                    { (short)4, "Other" }
                });

            migrationBuilder.InsertData(
                table: "bill_product_category",
                columns: new[] { "Id", "IsPhysical", "IsRecurring", "Name" },
                values: new object[,]
                {
                    { (short)1, false, true, "Subscription" },
                    { (short)2, true, false, "Hardware" },
                    { (short)3, false, false, "Service" },
                    { (short)4, false, true, "Support" }
                });

            migrationBuilder.InsertData(
                table: "bill_service_level",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Account" },
                    { (short)2, "Per user" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_bill_price_tier_PricingUnitId",
                table: "bill_price_tier",
                column: "PricingUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_price_tier_ProductId",
                table: "bill_price_tier",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_product_CategoryId",
                table: "bill_product",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_product_ServiceLevelId",
                table: "bill_product",
                column: "ServiceLevelId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_product_VendorCompanyId",
                table: "bill_product",
                column: "VendorCompanyId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_product_sku",
                table: "bill_product",
                columns: new[] { "SellerCompanyId", "Sku" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The model differ filters out drops, so it is written here: children first. Indexes, checks, FKs, the seeded ref rows and the LatestUpdate triggers go with the tables.
            migrationBuilder.DropTable(name: "bill_price_tier");
            migrationBuilder.DropTable(name: "bill_product");
            migrationBuilder.DropTable(name: "bill_pricing_unit");
            migrationBuilder.DropTable(name: "bill_product_category");
            migrationBuilder.DropTable(name: "bill_service_level");
        }
    }
}
