using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class CreateAssetWarranties : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "asset_warranty_type",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_warranty_type", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "asset_warranty",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyAssetId = table.Column<int>(type: "integer", nullable: false),
                    WarrantyTypeId = table.Column<short>(type: "smallint", nullable: false),
                    Provider = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PolicyNumber = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpiryMeters = table.Column<double>(type: "double precision", nullable: true),
                    ExpiryEngineSeconds = table.Column<double>(type: "double precision", nullable: true),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_warranty", x => x.Id);
                    table.CheckConstraint("CK_asset_warranty_dates", "\"StartDate\" IS NULL OR \"ExpiryDate\" IS NULL OR \"StartDate\" <= \"ExpiryDate\"");
                    table.CheckConstraint("CK_asset_warranty_expiry_engine_seconds", "\"ExpiryEngineSeconds\" IS NULL OR \"ExpiryEngineSeconds\" > 0");
                    table.CheckConstraint("CK_asset_warranty_expiry_meters", "\"ExpiryMeters\" IS NULL OR \"ExpiryMeters\" > 0");
                    table.ForeignKey(
                        name: "FK_asset_warranty_asset_company_asset_CompanyAssetId",
                        column: x => x.CompanyAssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_asset_warranty_asset_warranty_type_WarrantyTypeId",
                        column: x => x.WarrantyTypeId,
                        principalTable: "asset_warranty_type",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "asset_warranty_type",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Bumper to Bumper" },
                    { (short)2, "Powertrain" },
                    { (short)3, "Standard Warranty" },
                    { (short)4, "Extended Warranty" },
                    { (short)5, "Emissions" },
                    { (short)6, "Corrosion / Rust" },
                    { (short)7, "Hybrid / EV Battery" },
                    { (short)8, "Engine" },
                    { (short)9, "Component / Parts" },
                    { (short)10, "Service Contract" },
                    { (short)11, "Other" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_asset_warranty_CompanyAssetId",
                table: "asset_warranty",
                column: "CompanyAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_asset_warranty_WarrantyTypeId",
                table: "asset_warranty",
                column: "WarrantyTypeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The model differ filters out drops, so they are written here. The indexes, FKs, checks and the LatestUpdate trigger go with the tables; the child first, the ref last.
            migrationBuilder.DropTable(name: "asset_warranty");
            migrationBuilder.DropTable(name: "asset_warranty_type");
        }
    }
}
