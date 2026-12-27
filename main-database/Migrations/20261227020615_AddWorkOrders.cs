using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fleet_work_order",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    CompanyAssetId = table.Column<int>(type: "integer", nullable: false),
                    AssigneeUserId = table.Column<int>(type: "integer", nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    PriorityId = table.Column<short>(type: "smallint", nullable: false),
                    SourceId = table.Column<short>(type: "smallint", nullable: true),
                    CategoryId = table.Column<short>(type: "smallint", nullable: true),
                    RepairTypeId = table.Column<short>(type: "smallint", nullable: false),
                    ServiceLocationId = table.Column<short>(type: "smallint", nullable: false),
                    Vendor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PoNumber = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ScheduledDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ScheduledTime = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    IsOutOfService = table.Column<bool>(type: "boolean", nullable: false),
                    EstimatedHours = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    ActualHours = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    EstimatedParts = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    EstimatedLabor = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    ActualParts = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    ActualLabor = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    Description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    SymptomIds = table.Column<short[]>(type: "smallint[]", nullable: false),
                    DtcCodes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CompletionNotes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    MeterMeters = table.Column<double>(type: "double precision", nullable: true),
                    MeterEngineSeconds = table.Column<double>(type: "double precision", nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CompletedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_work_order", x => x.Id);
                    table.CheckConstraint("CK_fleet_work_order_category", "\"CategoryId\" BETWEEN 1 AND 12");
                    table.CheckConstraint("CK_fleet_work_order_location", "\"ServiceLocationId\" BETWEEN 1 AND 5");
                    table.CheckConstraint("CK_fleet_work_order_priority", "\"PriorityId\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_fleet_work_order_repair_type", "\"RepairTypeId\" BETWEEN 1 AND 7");
                    table.CheckConstraint("CK_fleet_work_order_source", "\"SourceId\" BETWEEN 1 AND 10");
                    table.CheckConstraint("CK_fleet_work_order_status", "\"StatusId\" BETWEEN 1 AND 6");
                    table.ForeignKey(
                        name: "FK_fleet_work_order_asset_company_asset_CompanyAssetId",
                        column: x => x.CompanyAssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_work_order_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_work_order_user_AssigneeUserId",
                        column: x => x.AssigneeUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_work_order_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_work_order_counter",
                columns: table => new
                {
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    LastNumber = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_work_order_counter", x => x.CompanyId);
                    table.ForeignKey(
                        name: "FK_fleet_work_order_counter_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_work_order_out_of_service",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WorkOrderId = table.Column<int>(type: "integer", nullable: false),
                    StartDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StartedByUserId = table.Column<int>(type: "integer", nullable: false),
                    EndDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndedByUserId = table.Column<int>(type: "integer", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_work_order_out_of_service", x => x.Id);
                    table.ForeignKey(
                        name: "FK_fleet_work_order_out_of_service_fleet_work_order_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "fleet_work_order",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_fleet_work_order_out_of_service_user_EndedByUserId",
                        column: x => x.EndedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_work_order_out_of_service_user_StartedByUserId",
                        column: x => x.StartedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_work_order_photo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WorkOrderId = table.Column<int>(type: "integer", nullable: false),
                    FileName = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    OriginalName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Width = table.Column<int>(type: "integer", nullable: false),
                    Height = table.Column<int>(type: "integer", nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    UploadedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_work_order_photo", x => x.Id);
                    table.ForeignKey(
                        name: "FK_fleet_work_order_photo_fleet_work_order_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "fleet_work_order",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_fleet_work_order_photo_user_UploadedByUserId",
                        column: x => x.UploadedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_work_order_status_change",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WorkOrderId = table.Column<int>(type: "integer", nullable: false),
                    FromStatusId = table.Column<short>(type: "smallint", nullable: true),
                    ToStatusId = table.Column<short>(type: "smallint", nullable: false),
                    AssigneeUserId = table.Column<int>(type: "integer", nullable: true),
                    ChangedByUserId = table.Column<int>(type: "integer", nullable: false),
                    ChangedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_work_order_status_change", x => x.Id);
                    table.ForeignKey(
                        name: "FK_fleet_work_order_status_change_fleet_work_order_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "fleet_work_order",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_fleet_work_order_status_change_user_AssigneeUserId",
                        column: x => x.AssigneeUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_work_order_status_change_user_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_fleet_work_order_AssigneeUserId",
                table: "fleet_work_order",
                column: "AssigneeUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_work_order_CompanyAssetId",
                table: "fleet_work_order",
                column: "CompanyAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_work_order_CompanyId_Number",
                table: "fleet_work_order",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fleet_work_order_CompanyId_StatusId",
                table: "fleet_work_order",
                columns: new[] { "CompanyId", "StatusId" });

            migrationBuilder.CreateIndex(
                name: "IX_fleet_work_order_CreatedByUserId",
                table: "fleet_work_order",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_work_order_out_of_service_EndedByUserId",
                table: "fleet_work_order_out_of_service",
                column: "EndedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_work_order_out_of_service_StartedByUserId",
                table: "fleet_work_order_out_of_service",
                column: "StartedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_work_order_out_of_service_WorkOrderId",
                table: "fleet_work_order_out_of_service",
                column: "WorkOrderId");

            migrationBuilder.CreateIndex(
                name: "UX_fleet_work_order_out_of_service_open",
                table: "fleet_work_order_out_of_service",
                column: "WorkOrderId",
                unique: true,
                filter: "\"EndDate\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_work_order_photo_FileName",
                table: "fleet_work_order_photo",
                column: "FileName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fleet_work_order_photo_UploadedByUserId",
                table: "fleet_work_order_photo",
                column: "UploadedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_work_order_photo_WorkOrderId",
                table: "fleet_work_order_photo",
                column: "WorkOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_work_order_status_change_AssigneeUserId",
                table: "fleet_work_order_status_change",
                column: "AssigneeUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_work_order_status_change_ChangedByUserId",
                table: "fleet_work_order_status_change",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_work_order_status_change_WorkOrderId_ChangedDate",
                table: "fleet_work_order_status_change",
                columns: new[] { "WorkOrderId", "ChangedDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
