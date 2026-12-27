using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddGeofences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fleet_geofence",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    TypeId = table.Column<short>(type: "smallint", nullable: false),
                    ShapeId = table.Column<short>(type: "smallint", nullable: false),
                    Center = table.Column<Point>(type: "geometry (Point, 4326)", nullable: true),
                    RadiusMeters = table.Column<double>(type: "double precision", nullable: true),
                    Area = table.Column<Polygon>(type: "geometry (Polygon, 4326)", nullable: true),
                    AlertOnId = table.Column<short>(type: "smallint", nullable: false),
                    AppliesToId = table.Column<short>(type: "smallint", nullable: false),
                    FleetGroupId = table.Column<int>(type: "integer", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_geofence", x => x.Id);
                    table.CheckConstraint("CK_fleet_geofence_alert_on", "\"AlertOnId\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_fleet_geofence_applies_to", "\"AppliesToId\" BETWEEN 1 AND 3");
                    table.CheckConstraint("CK_fleet_geofence_shape", "(\"ShapeId\" = 1 AND \"Center\" IS NOT NULL AND \"RadiusMeters\" IS NOT NULL AND \"Area\" IS NULL) OR (\"ShapeId\" = 2 AND \"Area\" IS NOT NULL AND \"Center\" IS NULL AND \"RadiusMeters\" IS NULL)");
                    table.CheckConstraint("CK_fleet_geofence_type", "\"TypeId\" BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_fleet_geofence_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_geofence_fleet_group_FleetGroupId",
                        column: x => x.FleetGroupId,
                        principalTable: "fleet_group",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "fleet_geofence_asset_position",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyAssetId = table.Column<int>(type: "integer", nullable: false),
                    GpsDeviceId = table.Column<int>(type: "integer", nullable: false),
                    PositionDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_geofence_asset_position", x => x.Id);
                    table.ForeignKey(
                        name: "FK_fleet_geofence_asset_position_asset_company_asset_CompanyAs~",
                        column: x => x.CompanyAssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_fleet_geofence_asset_position_gps_device_GpsDeviceId",
                        column: x => x.GpsDeviceId,
                        principalTable: "gps_device",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "fleet_geofence_event",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    GeofenceId = table.Column<int>(type: "integer", nullable: true),
                    CompanyAssetId = table.Column<int>(type: "integer", nullable: false),
                    DriverUserId = table.Column<int>(type: "integer", nullable: true),
                    DirectionId = table.Column<short>(type: "smallint", nullable: false),
                    IsAlert = table.Column<bool>(type: "boolean", nullable: false),
                    EventDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GeofenceName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    AssetCode = table.Column<string>(type: "text", nullable: false),
                    DriverName = table.Column<string>(type: "text", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_geofence_event", x => x.Id);
                    table.CheckConstraint("CK_fleet_geofence_event_direction", "\"DirectionId\" IN (1, 2)");
                    table.ForeignKey(
                        name: "FK_fleet_geofence_event_asset_company_asset_CompanyAssetId",
                        column: x => x.CompanyAssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_geofence_event_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_geofence_event_fleet_geofence_GeofenceId",
                        column: x => x.GeofenceId,
                        principalTable: "fleet_geofence",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_fleet_geofence_event_user_DriverUserId",
                        column: x => x.DriverUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_geofence_state",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    GeofenceId = table.Column<int>(type: "integer", nullable: false),
                    CompanyAssetId = table.Column<int>(type: "integer", nullable: false),
                    GpsDeviceId = table.Column<int>(type: "integer", nullable: false),
                    IsInside = table.Column<bool>(type: "boolean", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_geofence_state", x => x.Id);
                    table.ForeignKey(
                        name: "FK_fleet_geofence_state_asset_company_asset_CompanyAssetId",
                        column: x => x.CompanyAssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_fleet_geofence_state_fleet_geofence_GeofenceId",
                        column: x => x.GeofenceId,
                        principalTable: "fleet_geofence",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_fleet_geofence_state_gps_device_GpsDeviceId",
                        column: x => x.GpsDeviceId,
                        principalTable: "gps_device",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "fleet_geofence2company_asset",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    GeofenceId = table.Column<int>(type: "integer", nullable: false),
                    CompanyAssetId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_geofence2company_asset", x => x.Id);
                    table.ForeignKey(
                        name: "FK_fleet_geofence2company_asset_asset_company_asset_CompanyAss~",
                        column: x => x.CompanyAssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_fleet_geofence2company_asset_fleet_geofence_GeofenceId",
                        column: x => x.GeofenceId,
                        principalTable: "fleet_geofence",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_fleet_geofence_CompanyId",
                table: "fleet_geofence",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_geofence_FleetGroupId",
                table: "fleet_geofence",
                column: "FleetGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_geofence_asset_position_CompanyAssetId",
                table: "fleet_geofence_asset_position",
                column: "CompanyAssetId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fleet_geofence_asset_position_GpsDeviceId",
                table: "fleet_geofence_asset_position",
                column: "GpsDeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_geofence_event_CompanyAssetId",
                table: "fleet_geofence_event",
                column: "CompanyAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_geofence_event_CompanyId_EventDate",
                table: "fleet_geofence_event",
                columns: new[] { "CompanyId", "EventDate" });

            migrationBuilder.CreateIndex(
                name: "IX_fleet_geofence_event_DriverUserId",
                table: "fleet_geofence_event",
                column: "DriverUserId");

            migrationBuilder.CreateIndex(
                name: "UX_fleet_geofence_event_crossing",
                table: "fleet_geofence_event",
                columns: new[] { "GeofenceId", "CompanyAssetId", "EventDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fleet_geofence_state_CompanyAssetId",
                table: "fleet_geofence_state",
                column: "CompanyAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_geofence_state_GeofenceId_CompanyAssetId",
                table: "fleet_geofence_state",
                columns: new[] { "GeofenceId", "CompanyAssetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fleet_geofence_state_GpsDeviceId",
                table: "fleet_geofence_state",
                column: "GpsDeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_geofence2company_asset_CompanyAssetId",
                table: "fleet_geofence2company_asset",
                column: "CompanyAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_geofence2company_asset_GeofenceId_CompanyAssetId",
                table: "fleet_geofence2company_asset",
                columns: new[] { "GeofenceId", "CompanyAssetId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
