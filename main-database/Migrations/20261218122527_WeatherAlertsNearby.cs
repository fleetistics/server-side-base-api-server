using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class WeatherAlertsNearby : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DistanceM",
                table: "weather_alert_device",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "InsideEnteredDate",
                table: "weather_alert_device",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsApproaching",
                table: "weather_alert_device",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<short>(
                name: "ProximityId",
                table: "weather_alert_device",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.AddColumn<int>(
                name: "RefDistanceM",
                table: "weather_alert_device",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RefPositionDate",
                table: "weather_alert_device",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "NearbyDistanceM",
                table: "weather_alert",
                type: "integer",
                nullable: true);

            // A stay that exists today began inside (there was no nearby zone before), so the time of the first inside position is the entered time.
            migrationBuilder.Sql("UPDATE weather_alert_device SET \"InsideEnteredDate\" = \"EnteredDate\" WHERE \"InsideEnteredDate\" IS NULL;");

            migrationBuilder.CreateTable(
                name: "weather_alert_nearby_part",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WeatherAlertId = table.Column<int>(type: "integer", nullable: false),
                    Part = table.Column<Geometry>(type: "geometry (Geometry, 4326)", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_nearby_part", x => x.Id);
                    table.ForeignKey(
                        name: "FK_weather_alert_nearby_part_weather_alert_WeatherAlertId",
                        column: x => x.WeatherAlertId,
                        principalTable: "weather_alert",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_nearby_rule",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EventKindId = table.Column<short>(type: "smallint", nullable: false),
                    LevelId = table.Column<short>(type: "smallint", nullable: true),
                    DistanceM = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_nearby_rule", x => x.Id);
                    table.ForeignKey(
                        name: "FK_weather_alert_nearby_rule_weather_alert_event_kind_EventKin~",
                        column: x => x.EventKindId,
                        principalTable: "weather_alert_event_kind",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_nearby_rule_weather_alert_level_LevelId",
                        column: x => x.LevelId,
                        principalTable: "weather_alert_level",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_proximity",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_proximity", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "weather_alert_nearby_rule",
                columns: new[] { "Id", "DistanceM", "EventKindId", "LevelId" },
                values: new object[,]
                {
                    { 1, 40000, (short)1, (short)1 },
                    { 2, 40000, (short)1, (short)2 },
                    { 3, 40000, (short)2, (short)2 },
                    { 4, 40000, (short)15, (short)1 },
                    { 5, 40000, (short)15, (short)2 },
                    { 6, 30000, (short)6, (short)2 },
                    { 7, 25000, (short)10, (short)2 },
                    { 8, 25000, (short)12, (short)2 }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_proximity",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Inside" },
                    { (short)2, "Nearby" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_device_ProximityId",
                table: "weather_alert_device",
                column: "ProximityId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_nearby_part_Part",
                table: "weather_alert_nearby_part",
                column: "Part")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_nearby_part_WeatherAlertId",
                table: "weather_alert_nearby_part",
                column: "WeatherAlertId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_nearby_rule_LevelId",
                table: "weather_alert_nearby_rule",
                column: "LevelId");

            migrationBuilder.CreateIndex(
                name: "UX_weather_alert_nearby_rule_anylevel",
                table: "weather_alert_nearby_rule",
                column: "EventKindId",
                unique: true,
                filter: "\"LevelId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_weather_alert_nearby_rule_level",
                table: "weather_alert_nearby_rule",
                columns: new[] { "EventKindId", "LevelId" },
                unique: true,
                filter: "\"LevelId\" IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_weather_alert_device_weather_alert_proximity_ProximityId",
                table: "weather_alert_device",
                column: "ProximityId",
                principalTable: "weather_alert_proximity",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_weather_alert_device_weather_alert_proximity_ProximityId",
                table: "weather_alert_device");

            migrationBuilder.DropIndex(
                name: "IX_weather_alert_device_ProximityId",
                table: "weather_alert_device");
        }
    }
}
