using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddServiceSchedules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fleet_service_schedule",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    CompanyAssetId = table.Column<int>(type: "integer", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    Task = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CategoryId = table.Column<short>(type: "smallint", nullable: true),
                    PriorityId = table.Column<short>(type: "smallint", nullable: false),
                    EstimatedHours = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    TimeValue = table.Column<int>(type: "integer", nullable: true),
                    TimeUnitId = table.Column<short>(type: "smallint", nullable: true),
                    DistanceIntervalMeters = table.Column<double>(type: "double precision", nullable: true),
                    EngineIntervalSeconds = table.Column<double>(type: "double precision", nullable: true),
                    LastServiceDate = table.Column<DateOnly>(type: "date", nullable: true),
                    LastServiceMeters = table.Column<double>(type: "double precision", nullable: true),
                    LastServiceEngineSeconds = table.Column<double>(type: "double precision", nullable: true),
                    OdometerKept = table.Column<bool>(type: "boolean", nullable: false),
                    EngineKept = table.Column<bool>(type: "boolean", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_service_schedule", x => x.Id);
                    table.CheckConstraint("CK_fleet_service_schedule_category", "\"CategoryId\" BETWEEN 1 AND 12");
                    table.CheckConstraint("CK_fleet_service_schedule_distance", "\"DistanceIntervalMeters\" IS NULL OR (\"DistanceIntervalMeters\" > 0 AND \"LastServiceMeters\" IS NOT NULL)");
                    table.CheckConstraint("CK_fleet_service_schedule_engine", "\"EngineIntervalSeconds\" IS NULL OR (\"EngineIntervalSeconds\" > 0 AND \"LastServiceEngineSeconds\" IS NOT NULL)");
                    table.CheckConstraint("CK_fleet_service_schedule_interval", "\"TimeValue\" IS NOT NULL OR \"DistanceIntervalMeters\" IS NOT NULL OR \"EngineIntervalSeconds\" IS NOT NULL");
                    table.CheckConstraint("CK_fleet_service_schedule_priority", "\"PriorityId\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_fleet_service_schedule_time", "(\"TimeValue\" IS NULL AND \"TimeUnitId\" IS NULL) OR (\"TimeValue\" > 0 AND \"TimeUnitId\" IS NOT NULL AND \"TimeUnitId\" BETWEEN 1 AND 2 AND \"LastServiceDate\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_fleet_service_schedule_asset_company_asset_CompanyAssetId",
                        column: x => x.CompanyAssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_service_schedule_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_service_schedule_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_service_schedule_counter",
                columns: table => new
                {
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    LastNumber = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_service_schedule_counter", x => x.CompanyId);
                    table.ForeignKey(
                        name: "FK_fleet_service_schedule_counter_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_work_order_service",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WorkOrderId = table.Column<int>(type: "integer", nullable: false),
                    ScheduleId = table.Column<int>(type: "integer", nullable: false),
                    IsOpen = table.Column<bool>(type: "boolean", nullable: false),
                    AppliedRevision = table.Column<int>(type: "integer", nullable: true),
                    DateBefore = table.Column<DateOnly>(type: "date", nullable: true),
                    MetersBefore = table.Column<double>(type: "double precision", nullable: true),
                    EngineSecondsBefore = table.Column<double>(type: "double precision", nullable: true),
                    OdometerKeptBefore = table.Column<bool>(type: "boolean", nullable: false),
                    EngineKeptBefore = table.Column<bool>(type: "boolean", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_work_order_service", x => x.Id);
                    table.ForeignKey(
                        name: "FK_fleet_work_order_service_fleet_service_schedule_ScheduleId",
                        column: x => x.ScheduleId,
                        principalTable: "fleet_service_schedule",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_work_order_service_fleet_work_order_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "fleet_work_order",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_fleet_service_schedule_CompanyAssetId",
                table: "fleet_service_schedule",
                column: "CompanyAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_service_schedule_CompanyId_CompanyAssetId",
                table: "fleet_service_schedule",
                columns: new[] { "CompanyId", "CompanyAssetId" });

            migrationBuilder.CreateIndex(
                name: "IX_fleet_service_schedule_CompanyId_Number",
                table: "fleet_service_schedule",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fleet_service_schedule_CreatedByUserId",
                table: "fleet_service_schedule",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_work_order_service_WorkOrderId_ScheduleId",
                table: "fleet_work_order_service",
                columns: new[] { "WorkOrderId", "ScheduleId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_fleet_work_order_service_open",
                table: "fleet_work_order_service",
                column: "ScheduleId",
                unique: true,
                filter: "\"IsOpen\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
