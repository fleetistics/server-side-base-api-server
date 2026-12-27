using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddRoadsideEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "roadside_event",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    CompanyAssetId = table.Column<int>(type: "integer", nullable: false),
                    DriverUserId = table.Column<int>(type: "integer", nullable: true),
                    DriverPhone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    TypeId = table.Column<short>(type: "smallint", nullable: false),
                    Location = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Point = table.Column<Point>(type: "geometry (Point, 4326)", nullable: true),
                    MileMarker = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    CustomerJob = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    WarningLights = table.Column<bool>(type: "boolean", nullable: false),
                    ObjectInRoad = table.Column<bool>(type: "boolean", nullable: false),
                    LaneBlocked = table.Column<bool>(type: "boolean", nullable: false),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    Provider = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ExpectedArrival = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    WorkOrderId = table.Column<int>(type: "integer", nullable: true),
                    Cost = table.Column<decimal>(type: "numeric(12,2)", nullable: true),
                    DowntimeMinutes = table.Column<int>(type: "integer", nullable: true),
                    Outcome = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    AcknowledgedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AcknowledgedByUserId = table.Column<int>(type: "integer", nullable: true),
                    DispatchedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DispatchedByUserId = table.Column<int>(type: "integer", nullable: true),
                    ResolvedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ResolvedByUserId = table.Column<int>(type: "integer", nullable: true),
                    CancelledDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancelledByUserId = table.Column<int>(type: "integer", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roadside_event", x => x.Id);
                    table.CheckConstraint("CK_roadside_event_Status", "\"StatusId\" BETWEEN 1 AND 5");
                    table.CheckConstraint("CK_roadside_event_Type", "\"TypeId\" BETWEEN 1 AND 14");
                    table.ForeignKey(
                        name: "FK_roadside_event_asset_company_asset_CompanyAssetId",
                        column: x => x.CompanyAssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_roadside_event_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_roadside_event_fleet_work_order_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "fleet_work_order",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_roadside_event_user_AcknowledgedByUserId",
                        column: x => x.AcknowledgedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_roadside_event_user_CancelledByUserId",
                        column: x => x.CancelledByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_roadside_event_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_roadside_event_user_DispatchedByUserId",
                        column: x => x.DispatchedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_roadside_event_user_DriverUserId",
                        column: x => x.DriverUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_roadside_event_user_ResolvedByUserId",
                        column: x => x.ResolvedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "roadside_event_file",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EventId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    FileName = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    OriginalName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    UploadedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roadside_event_file", x => x.Id);
                    table.CheckConstraint("CK_roadside_event_file_kind", "\"KindId\" BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_roadside_event_file_roadside_event_EventId",
                        column: x => x.EventId,
                        principalTable: "roadside_event",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_roadside_event_file_user_UploadedByUserId",
                        column: x => x.UploadedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_roadside_event_AcknowledgedByUserId",
                table: "roadside_event",
                column: "AcknowledgedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_roadside_event_CancelledByUserId",
                table: "roadside_event",
                column: "CancelledByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_roadside_event_CompanyAssetId",
                table: "roadside_event",
                column: "CompanyAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_roadside_event_CompanyId_CreationDate",
                table: "roadside_event",
                columns: new[] { "CompanyId", "CreationDate" });

            migrationBuilder.CreateIndex(
                name: "IX_roadside_event_CompanyId_Number",
                table: "roadside_event",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_roadside_event_CreatedByUserId",
                table: "roadside_event",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_roadside_event_DispatchedByUserId",
                table: "roadside_event",
                column: "DispatchedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_roadside_event_DriverUserId",
                table: "roadside_event",
                column: "DriverUserId");

            migrationBuilder.CreateIndex(
                name: "IX_roadside_event_OpenAsset",
                table: "roadside_event",
                column: "CompanyAssetId",
                unique: true,
                filter: "\"StatusId\" IN (1, 2, 3)");

            migrationBuilder.CreateIndex(
                name: "IX_roadside_event_ResolvedByUserId",
                table: "roadside_event",
                column: "ResolvedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_roadside_event_WorkOrderId",
                table: "roadside_event",
                column: "WorkOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_roadside_event_file_EventId",
                table: "roadside_event_file",
                column: "EventId");

            migrationBuilder.CreateIndex(
                name: "IX_roadside_event_file_FileName",
                table: "roadside_event_file",
                column: "FileName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_roadside_event_file_UploadedByUserId",
                table: "roadside_event_file",
                column: "UploadedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
