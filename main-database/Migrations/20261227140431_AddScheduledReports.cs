using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddScheduledReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "report_schedule",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    ReportId = table.Column<short>(type: "smallint", nullable: false),
                    CadenceId = table.Column<short>(type: "smallint", nullable: false),
                    Weekday = table.Column<short>(type: "smallint", nullable: true),
                    MonthDay = table.Column<short>(type: "smallint", nullable: true),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: true),
                    LocalTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    PeriodId = table.Column<short>(type: "smallint", nullable: true),
                    NextRun = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ZoneId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    PauseReasonId = table.Column<short>(type: "smallint", nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    ResponsibleUserId = table.Column<int>(type: "integer", nullable: false),
                    PortalUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    DeletedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_report_schedule", x => x.Id);
                    table.CheckConstraint("CK_report_schedule_cadence", "\"CadenceId\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_report_schedule_month_day", "\"MonthDay\" BETWEEN 1 AND 28");
                    table.CheckConstraint("CK_report_schedule_pause_reason", "\"PauseReasonId\" BETWEEN 1 AND 3");
                    table.CheckConstraint("CK_report_schedule_period", "\"PeriodId\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_report_schedule_report", "\"ReportId\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_report_schedule_status", "\"StatusId\" BETWEEN 1 AND 3");
                    table.CheckConstraint("CK_report_schedule_weekday", "\"Weekday\" BETWEEN 0 AND 6");
                    table.ForeignKey(
                        name: "FK_report_schedule_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_report_schedule_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_report_schedule_user_ResponsibleUserId",
                        column: x => x.ResponsibleUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "report_run",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    ScheduleId = table.Column<int>(type: "integer", nullable: false),
                    ReportId = table.Column<short>(type: "smallint", nullable: false),
                    ReportName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Frequency = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    PlannedTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsManual = table.Column<bool>(type: "boolean", nullable: false),
                    RequestedByUserId = table.Column<int>(type: "integer", nullable: true),
                    PeriodId = table.Column<short>(type: "smallint", nullable: true),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ZoneId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    Attempts = table.Column<short>(type: "smallint", nullable: false),
                    NextAttempt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LeaseUntil = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FileName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: true),
                    RowCount = table.Column<int>(type: "integer", nullable: true),
                    Problem = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PortalUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FinishedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_report_run", x => x.Id);
                    table.CheckConstraint("CK_report_run_report", "\"ReportId\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_report_run_status", "\"StatusId\" BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_report_run_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_report_run_report_schedule_ScheduleId",
                        column: x => x.ScheduleId,
                        principalTable: "report_schedule",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_report_run_user_RequestedByUserId",
                        column: x => x.RequestedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "report_schedule_recipient",
                columns: table => new
                {
                    ScheduleId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_report_schedule_recipient", x => new { x.ScheduleId, x.UserId });
                    table.ForeignKey(
                        name: "FK_report_schedule_recipient_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_report_schedule_recipient_report_schedule_ScheduleId",
                        column: x => x.ScheduleId,
                        principalTable: "report_schedule",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_report_schedule_recipient_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "report_run_recipient",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RunId = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EmailStatusId = table.Column<short>(type: "smallint", nullable: false),
                    Attempts = table.Column<short>(type: "smallint", nullable: false),
                    NextAttempt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EmailRef = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    EmailDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Problem = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_report_run_recipient", x => x.Id);
                    table.CheckConstraint("CK_report_run_recipient_status", "\"EmailStatusId\" BETWEEN 1 AND 6");
                    table.ForeignKey(
                        name: "FK_report_run_recipient_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_report_run_recipient_report_run_RunId",
                        column: x => x.RunId,
                        principalTable: "report_run",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_report_run_recipient_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_report_run_CompanyId_Id",
                table: "report_run",
                columns: new[] { "CompanyId", "Id" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_report_run_CompanyId_ScheduleId_Id",
                table: "report_run",
                columns: new[] { "CompanyId", "ScheduleId", "Id" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_report_run_delivering",
                table: "report_run",
                column: "Id",
                filter: "\"StatusId\" = 2");

            migrationBuilder.CreateIndex(
                name: "IX_report_run_NextAttempt_Id",
                table: "report_run",
                columns: new[] { "NextAttempt", "Id" },
                filter: "\"StatusId\" = 1");

            migrationBuilder.CreateIndex(
                name: "IX_report_run_RequestedByUserId",
                table: "report_run",
                column: "RequestedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_report_run_ScheduleId_PlannedTime",
                table: "report_run",
                columns: new[] { "ScheduleId", "PlannedTime" },
                unique: true,
                filter: "NOT \"IsManual\"");

            migrationBuilder.CreateIndex(
                name: "IX_report_run_recipient_CompanyId",
                table: "report_run_recipient",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_report_run_recipient_EmailStatusId_Id",
                table: "report_run_recipient",
                columns: new[] { "EmailStatusId", "Id" },
                filter: "\"EmailStatusId\" IN (1, 2, 3)");

            migrationBuilder.CreateIndex(
                name: "IX_report_run_recipient_RunId_UserId",
                table: "report_run_recipient",
                columns: new[] { "RunId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_report_run_recipient_UserId",
                table: "report_run_recipient",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_report_schedule_CompanyId_Id",
                table: "report_schedule",
                columns: new[] { "CompanyId", "Id" },
                filter: "\"DeletedDate\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_report_schedule_CreatedByUserId",
                table: "report_schedule",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_report_schedule_NextRun",
                table: "report_schedule",
                column: "NextRun",
                filter: "\"StatusId\" = 1 AND \"DeletedDate\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_report_schedule_ResponsibleUserId",
                table: "report_schedule",
                column: "ResponsibleUserId");

            migrationBuilder.CreateIndex(
                name: "IX_report_schedule_recipient_CompanyId_UserId",
                table: "report_schedule_recipient",
                columns: new[] { "CompanyId", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_report_schedule_recipient_UserId",
                table: "report_schedule_recipient",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
