using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "stock_location",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_location", x => x.Id);
                    table.ForeignKey(
                        name: "FK_stock_location_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_item",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    ProductId = table.Column<int>(type: "integer", nullable: true),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PartNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    TypeId = table.Column<short>(type: "smallint", nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: true),
                    LocationId = table.Column<int>(type: "integer", nullable: true),
                    OrgUnitId = table.Column<int>(type: "integer", nullable: true),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    StateId = table.Column<short>(type: "smallint", nullable: false),
                    VendorCompanyId = table.Column<int>(type: "integer", nullable: true),
                    ReorderPoint = table.Column<int>(type: "integer", nullable: true),
                    MinOrder = table.Column<int>(type: "integer", nullable: false),
                    BundleQuantity = table.Column<int>(type: "integer", nullable: false),
                    BundlePrice = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ArchivedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_item", x => x.Id);
                    table.CheckConstraint("CK_stock_item_Ids", "\"TypeId\" IN (1, 2, 3) AND \"StatusId\" IN (1, 2, 3, 4, 5) AND \"StateId\" IN (1, 2, 3, 4)");
                    table.CheckConstraint("CK_stock_item_Money", "\"UnitCost\" >= 0 AND (\"BundlePrice\" IS NULL OR \"BundlePrice\" >= 0)");
                    table.CheckConstraint("CK_stock_item_Quantity", "((\"TypeId\" = 2) = (\"Quantity\" IS NULL)) AND (\"Quantity\" IS NULL OR \"Quantity\" >= 0)");
                    table.CheckConstraint("CK_stock_item_Source", "(\"ProductId\" IS NOT NULL AND \"Name\" IS NULL AND \"PartNumber\" IS NULL AND \"Description\" IS NULL) OR (\"ProductId\" IS NULL AND \"Name\" IS NOT NULL AND \"PartNumber\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_stock_item_bill_product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "bill_product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_item_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_item_company_VendorCompanyId",
                        column: x => x.VendorCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_item_org_unit_OrgUnitId",
                        column: x => x.OrgUnitId,
                        principalTable: "org_unit",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_item_stock_location_LocationId",
                        column: x => x.LocationId,
                        principalTable: "stock_location",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_item_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_item_file",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    FileName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    OriginalName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    UploadedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_item_file", x => x.Id);
                    table.CheckConstraint("CK_stock_item_file_KindId", "\"KindId\" IN (1, 2)");
                    table.ForeignKey(
                        name: "FK_stock_item_file_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_item_file_stock_item_ItemId",
                        column: x => x.ItemId,
                        principalTable: "stock_item",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_item_file_user_UploadedByUserId",
                        column: x => x.UploadedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_movement",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Change = table.Column<int>(type: "integer", nullable: false),
                    Before = table.Column<int>(type: "integer", nullable: false),
                    After = table.Column<int>(type: "integer", nullable: false),
                    TypeId = table.Column<short>(type: "smallint", nullable: false),
                    Source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_movement", x => x.Id);
                    table.CheckConstraint("CK_stock_movement_Quantities", "\"Change\" <> 0 AND \"After\" = \"Before\" + \"Change\" AND \"After\" >= 0");
                    table.ForeignKey(
                        name: "FK_stock_movement_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_movement_stock_item_ItemId",
                        column: x => x.ItemId,
                        principalTable: "stock_item",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_movement_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_item_CompanyId_PartNumber",
                table: "stock_item",
                columns: new[] { "CompanyId", "PartNumber" },
                unique: true,
                filter: "\"PartNumber\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_stock_item_CompanyId_ProductId",
                table: "stock_item",
                columns: new[] { "CompanyId", "ProductId" },
                unique: true,
                filter: "\"ProductId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_stock_item_CreatedByUserId",
                table: "stock_item",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_item_LocationId",
                table: "stock_item",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_item_OrgUnitId",
                table: "stock_item",
                column: "OrgUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_item_ProductId",
                table: "stock_item",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_item_VendorCompanyId",
                table: "stock_item",
                column: "VendorCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_item_file_CompanyId",
                table: "stock_item_file",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_item_file_ItemId_KindId",
                table: "stock_item_file",
                columns: new[] { "ItemId", "KindId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_item_file_UploadedByUserId",
                table: "stock_item_file",
                column: "UploadedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_location_CompanyId",
                table: "stock_location",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_movement_CompanyId_Id",
                table: "stock_movement",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movement_ItemId_Id",
                table: "stock_movement",
                columns: new[] { "ItemId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movement_UserId",
                table: "stock_movement",
                column: "UserId");

            // Not in the model: location names are unique per company without regard to case, and movements are final.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX "UX_stock_location_CompanyId_Name" ON stock_location ("CompanyId", lower("Name"));
                CREATE FUNCTION stock_movement_is_final() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'stock_movement rows are final';
                END $$;
                CREATE TRIGGER stock_movement_no_change BEFORE UPDATE OR DELETE ON stock_movement FOR EACH ROW EXECUTE FUNCTION stock_movement_is_final();
                CREATE TRIGGER stock_movement_no_truncate BEFORE TRUNCATE ON stock_movement FOR EACH STATEMENT EXECUTE FUNCTION stock_movement_is_final();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {


            migrationBuilder.Sql("DROP FUNCTION IF EXISTS stock_movement_is_final();");
        }
    }
}
