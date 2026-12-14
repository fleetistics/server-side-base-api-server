using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class CreateAssets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "asset_accessory_catalog_item",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false, collation: "case_insensitive"),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_accessory_catalog_item", x => x.Id);
                    table.ForeignKey(
                        name: "FK_asset_accessory_catalog_item_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "asset_accessory_catalog_state",
                columns: table => new
                {
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    CustomizedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_accessory_catalog_state", x => x.CompanyId);
                    table.ForeignKey(
                        name: "FK_asset_accessory_catalog_state_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "asset_meter_kind",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_meter_kind", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "asset_ownership",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_ownership", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "asset_status",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_status", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "asset_turnover_kind",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_turnover_kind", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "asset_type",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_type", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "asset_company_asset",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    AssetCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                    AssetTypeId = table.Column<short>(type: "smallint", nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    OwnershipId = table.Column<short>(type: "smallint", nullable: false),
                    OrgUnitId = table.Column<int>(type: "integer", nullable: true),
                    GpsDeviceId = table.Column<int>(type: "integer", nullable: true),
                    DriverUserId = table.Column<int>(type: "integer", nullable: true),
                    AcquisitionDate = table.Column<DateOnly>(type: "date", nullable: true),
                    AcquisitionCost = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    InServiceDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Year = table.Column<short>(type: "smallint", nullable: true),
                    Make = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Model = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Trim = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    BodyType = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Color = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Vin = table.Column<string>(type: "character varying(17)", maxLength: 17, nullable: true),
                    VehicleClass = table.Column<short>(type: "smallint", nullable: true),
                    Plate = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    PlateState = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    RegistrationExpires = table.Column<DateOnly>(type: "date", nullable: true),
                    Vendor = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PurchasePrice = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    EngineMake = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    EngineModel = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    EngineSerial = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    DisplacementLitres = table.Column<double>(type: "double precision", nullable: true),
                    Cylinders = table.Column<short>(type: "smallint", nullable: true),
                    Horsepower = table.Column<int>(type: "integer", nullable: true),
                    Transmission = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Drivetrain = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    FuelType = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    StartingMeters = table.Column<double>(type: "double precision", nullable: true),
                    StartingEngineSeconds = table.Column<double>(type: "double precision", nullable: true),
                    FuelCapacityLitres = table.Column<double>(type: "double precision", nullable: true),
                    DefCapacityLitres = table.Column<double>(type: "double precision", nullable: true),
                    BatteryKwh = table.Column<double>(type: "double precision", nullable: true),
                    CurbWeightKg = table.Column<double>(type: "double precision", nullable: true),
                    GvwrKg = table.Column<double>(type: "double precision", nullable: true),
                    PayloadKg = table.Column<double>(type: "double precision", nullable: true),
                    TowingCapacityKg = table.Column<double>(type: "double precision", nullable: true),
                    WheelbaseMm = table.Column<double>(type: "double precision", nullable: true),
                    CargoVolumeLitres = table.Column<double>(type: "double precision", nullable: true),
                    LengthMm = table.Column<double>(type: "double precision", nullable: true),
                    WidthMm = table.Column<double>(type: "double precision", nullable: true),
                    HeightMm = table.Column<double>(type: "double precision", nullable: true),
                    TireFront = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    TireRear = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    WheelSizeInches = table.Column<double>(type: "double precision", nullable: true),
                    TirePressureFrontKpa = table.Column<double>(type: "double precision", nullable: true),
                    TirePressureRearKpa = table.Column<double>(type: "double precision", nullable: true),
                    Spare = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    TrackSize = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    TireManufacturer = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    TireMake = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    TireModel = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    TireStartMeters = table.Column<double>(type: "double precision", nullable: true),
                    TireEndMeters = table.Column<double>(type: "double precision", nullable: true),
                    TireStartEngineSeconds = table.Column<double>(type: "double precision", nullable: true),
                    TireEndEngineSeconds = table.Column<double>(type: "double precision", nullable: true),
                    ManualOdometerMeters = table.Column<double>(type: "double precision", nullable: true),
                    ManualEngineSeconds = table.Column<double>(type: "double precision", nullable: true),
                    MeterReadingDate = table.Column<DateOnly>(type: "date", nullable: true),
                    LastServiceOdometerMeters = table.Column<double>(type: "double precision", nullable: true),
                    PrimaryMeterKindId = table.Column<short>(type: "smallint", nullable: true),
                    TurnoverKindId = table.Column<short>(type: "smallint", nullable: true),
                    TurnoverMeters = table.Column<double>(type: "double precision", nullable: true),
                    TurnoverDate = table.Column<DateOnly>(type: "date", nullable: true),
                    TurnoverEngineSeconds = table.Column<double>(type: "double precision", nullable: true),
                    TurnoverNotifyDays = table.Column<int>(type: "integer", nullable: true),
                    Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_company_asset", x => x.Id);
                    table.CheckConstraint("CK_asset_company_asset_vehicle_class", "\"VehicleClass\" IS NULL OR \"VehicleClass\" BETWEEN 1 AND 8");
                    table.CheckConstraint("CK_asset_company_asset_year", "\"Year\" IS NULL OR \"Year\" BETWEEN 1950 AND 2099");
                    table.ForeignKey(
                        name: "FK_asset_company_asset_asset_meter_kind_PrimaryMeterKindId",
                        column: x => x.PrimaryMeterKindId,
                        principalTable: "asset_meter_kind",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_asset_company_asset_asset_ownership_OwnershipId",
                        column: x => x.OwnershipId,
                        principalTable: "asset_ownership",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_asset_company_asset_asset_status_StatusId",
                        column: x => x.StatusId,
                        principalTable: "asset_status",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_asset_company_asset_asset_turnover_kind_TurnoverKindId",
                        column: x => x.TurnoverKindId,
                        principalTable: "asset_turnover_kind",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_asset_company_asset_asset_type_AssetTypeId",
                        column: x => x.AssetTypeId,
                        principalTable: "asset_type",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_asset_company_asset_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_asset_company_asset_gps_device_GpsDeviceId",
                        column: x => x.GpsDeviceId,
                        principalTable: "gps_device",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_asset_company_asset_org_unit_OrgUnitId",
                        column: x => x.OrgUnitId,
                        principalTable: "org_unit",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_asset_company_asset_user_DriverUserId",
                        column: x => x.DriverUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "asset_company_asset_accessory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AssetId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false, collation: "case_insensitive"),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_company_asset_accessory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_asset_company_asset_accessory_asset_company_asset_AssetId",
                        column: x => x.AssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "asset_meter_kind",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Odometer" },
                    { (short)2, "Engine Hours" },
                    { (short)3, "Energy (kWh)" }
                });

            migrationBuilder.InsertData(
                table: "asset_ownership",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Owned" },
                    { (short)2, "Leased" },
                    { (short)3, "Rented" },
                    { (short)4, "Loaner" },
                    { (short)5, "Sub-contracted" }
                });

            migrationBuilder.InsertData(
                table: "asset_status",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Active" },
                    { (short)2, "In Shop" },
                    { (short)3, "Out of Service" },
                    { (short)4, "Sold" },
                    { (short)5, "In Storage" }
                });

            migrationBuilder.InsertData(
                table: "asset_turnover_kind",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Distance" },
                    { (short)2, "Date" },
                    { (short)3, "Engine Hours" }
                });

            migrationBuilder.InsertData(
                table: "asset_type",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Vehicle" },
                    { (short)2, "Trailer" },
                    { (short)3, "Equipment" },
                    { (short)4, "Mobile App" },
                    { (short)5, "3rd Party" },
                    { (short)6, "Asset (non-powered)" }
                });

            migrationBuilder.CreateIndex(
                name: "UX_asset_accessory_catalog_item_name",
                table: "asset_accessory_catalog_item",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_asset_company_asset_AssetTypeId",
                table: "asset_company_asset",
                column: "AssetTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_asset_company_asset_DriverUserId",
                table: "asset_company_asset",
                column: "DriverUserId");

            migrationBuilder.CreateIndex(
                name: "IX_asset_company_asset_OrgUnitId",
                table: "asset_company_asset",
                column: "OrgUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_asset_company_asset_OwnershipId",
                table: "asset_company_asset",
                column: "OwnershipId");

            migrationBuilder.CreateIndex(
                name: "IX_asset_company_asset_PrimaryMeterKindId",
                table: "asset_company_asset",
                column: "PrimaryMeterKindId");

            migrationBuilder.CreateIndex(
                name: "IX_asset_company_asset_StatusId",
                table: "asset_company_asset",
                column: "StatusId");

            migrationBuilder.CreateIndex(
                name: "IX_asset_company_asset_TurnoverKindId",
                table: "asset_company_asset",
                column: "TurnoverKindId");

            migrationBuilder.CreateIndex(
                name: "UX_asset_company_asset_code",
                table: "asset_company_asset",
                columns: new[] { "CompanyId", "AssetCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_asset_company_asset_gps_device",
                table: "asset_company_asset",
                column: "GpsDeviceId",
                unique: true,
                filter: "\"GpsDeviceId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_asset_company_asset_accessory_name",
                table: "asset_company_asset_accessory",
                columns: new[] { "AssetId", "Name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The model differ filters out drops, so they are written here. Indexes, FKs, checks and the LatestUpdate triggers go with the tables; children first, refs last.
            migrationBuilder.DropTable(name: "asset_company_asset_accessory");
            migrationBuilder.DropTable(name: "asset_accessory_catalog_item");
            migrationBuilder.DropTable(name: "asset_accessory_catalog_state");
            migrationBuilder.DropTable(name: "asset_company_asset");
            migrationBuilder.DropTable(name: "asset_meter_kind");
            migrationBuilder.DropTable(name: "asset_ownership");
            migrationBuilder.DropTable(name: "asset_status");
            migrationBuilder.DropTable(name: "asset_turnover_kind");
            migrationBuilder.DropTable(name: "asset_type");
        }
    }
}
