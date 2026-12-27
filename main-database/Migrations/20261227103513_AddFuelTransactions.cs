using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddFuelTransactions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fleet_fuel_transaction",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    PurchaseDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DriverName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CardLast4 = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false, collation: "C"),
                    CompanyAssetId = table.Column<int>(type: "integer", nullable: true),
                    AssetText = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Station = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    FuelLitres = table.Column<decimal>(type: "numeric(10,3)", precision: 10, scale: 3, nullable: true),
                    PricePerLitre = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: true),
                    FuelAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    DefLitres = table.Column<decimal>(type: "numeric(10,3)", precision: 10, scale: 3, nullable: true),
                    DefAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    NonFuelAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    StartPercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    EndPercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    ProviderNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DispositionId = table.Column<short>(type: "smallint", nullable: false),
                    ImportedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_fuel_transaction", x => x.Id);
                    table.CheckConstraint("CK_fleet_fuel_transaction_card", "\"CardLast4\" ~ '^[0-9]{4}$'");
                    table.CheckConstraint("CK_fleet_fuel_transaction_disposition", "\"DispositionId\" BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "FK_fleet_fuel_transaction_asset_company_asset_CompanyAssetId",
                        column: x => x.CompanyAssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_fuel_transaction_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_fuel_transaction_user_ImportedByUserId",
                        column: x => x.ImportedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_fuel_transaction_counter",
                columns: table => new
                {
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    LastNumber = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_fuel_transaction_counter", x => x.CompanyId);
                    table.ForeignKey(
                        name: "FK_fleet_fuel_transaction_counter_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_fuel_transaction_change",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TransactionId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    FromDispositionId = table.Column<short>(type: "smallint", nullable: true),
                    ToDispositionId = table.Column<short>(type: "smallint", nullable: true),
                    FromAssetId = table.Column<int>(type: "integer", nullable: true),
                    ToAssetId = table.Column<int>(type: "integer", nullable: true),
                    ChangedByUserId = table.Column<int>(type: "integer", nullable: false),
                    ChangedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_fuel_transaction_change", x => x.Id);
                    table.CheckConstraint("CK_fleet_fuel_transaction_change_kind", "\"KindId\" BETWEEN 1 AND 2");
                    table.ForeignKey(
                        name: "FK_fleet_fuel_transaction_change_fleet_fuel_transaction_Transa~",
                        column: x => x.TransactionId,
                        principalTable: "fleet_fuel_transaction",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_fuel_transaction_change_user_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_fleet_fuel_transaction_CompanyAssetId_PurchaseDate",
                table: "fleet_fuel_transaction",
                columns: new[] { "CompanyAssetId", "PurchaseDate" });

            migrationBuilder.CreateIndex(
                name: "IX_fleet_fuel_transaction_CompanyId_Number",
                table: "fleet_fuel_transaction",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fleet_fuel_transaction_CompanyId_ProviderNumber",
                table: "fleet_fuel_transaction",
                columns: new[] { "CompanyId", "ProviderNumber" },
                unique: true,
                filter: "\"ProviderNumber\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_fuel_transaction_CompanyId_PurchaseDate",
                table: "fleet_fuel_transaction",
                columns: new[] { "CompanyId", "PurchaseDate" });

            migrationBuilder.CreateIndex(
                name: "IX_fleet_fuel_transaction_ImportedByUserId",
                table: "fleet_fuel_transaction",
                column: "ImportedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_fuel_transaction_change_ChangedByUserId",
                table: "fleet_fuel_transaction_change",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_fuel_transaction_change_TransactionId",
                table: "fleet_fuel_transaction_change",
                column: "TransactionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
