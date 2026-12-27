using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "job_counter",
                columns: table => new
                {
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<short>(type: "smallint", nullable: false),
                    LastNumber = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_counter", x => new { x.CompanyId, x.Kind });
                    table.CheckConstraint("CK_job_counter_Kind", "\"Kind\" IN (1, 2)");
                    table.ForeignKey(
                        name: "FK_job_counter_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "job_request",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContactUserId = table.Column<int>(type: "integer", nullable: false),
                    ContactName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContactCompanyId = table.Column<int>(type: "integer", nullable: true),
                    CompanyName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SiteLabel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Street = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    City = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    State = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Zip = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Item = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    SourceId = table.Column<short>(type: "smallint", nullable: false),
                    ReceivedDate = table.Column<DateOnly>(type: "date", nullable: false),
                    AssessmentDate = table.Column<DateOnly>(type: "date", nullable: true),
                    AssessmentTime = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    AssessmentUserId = table.Column<int>(type: "integer", nullable: true),
                    AssessmentDone = table.Column<bool>(type: "boolean", nullable: false),
                    AssessmentDoneDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Findings = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    IsArchived = table.Column<bool>(type: "boolean", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_request", x => x.Id);
                    table.CheckConstraint("CK_job_request_Assessment", "(\"AssessmentDate\" IS NULL) = (\"AssessmentTime\" IS NULL)");
                    table.CheckConstraint("CK_job_request_Source", "\"SourceId\" IN (1)");
                    table.ForeignKey(
                        name: "FK_job_request_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_request_company_ContactCompanyId",
                        column: x => x.ContactCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_request_user_AssessmentUserId",
                        column: x => x.AssessmentUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_request_user_ContactUserId",
                        column: x => x.ContactUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_request_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "job",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    StepId = table.Column<short>(type: "smallint", nullable: false),
                    HeldFromStepId = table.Column<short>(type: "smallint", nullable: true),
                    HoldReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContactUserId = table.Column<int>(type: "integer", nullable: false),
                    ContactName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContactCompanyId = table.Column<int>(type: "integer", nullable: true),
                    CompanyName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SiteLabel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Street = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    City = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    State = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Zip = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Item = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AssetId = table.Column<int>(type: "integer", nullable: true),
                    Scope = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                    AssigneeUserId = table.Column<int>(type: "integer", nullable: true),
                    PlannedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    PlannedTime = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    DurationMinutes = table.Column<int>(type: "integer", nullable: false),
                    Total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    RequestId = table.Column<int>(type: "integer", nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job", x => x.Id);
                    table.CheckConstraint("CK_job_Amounts", "\"DurationMinutes\" BETWEEN 1 AND 60000 AND \"Total\" >= 0");
                    table.CheckConstraint("CK_job_Ids", "\"KindId\" IN (1, 2) AND \"StepId\" BETWEEN 1 AND 14 AND (\"HeldFromStepId\" IS NULL OR \"HeldFromStepId\" BETWEEN 1 AND 14)");
                    table.ForeignKey(
                        name: "FK_job_asset_company_asset_AssetId",
                        column: x => x.AssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_job_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_company_ContactCompanyId",
                        column: x => x.ContactCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_job_request_RequestId",
                        column: x => x.RequestId,
                        principalTable: "job_request",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_user_AssigneeUserId",
                        column: x => x.AssigneeUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_user_ContactUserId",
                        column: x => x.ContactUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "job_request_event",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RequestId = table.Column<int>(type: "integer", nullable: false),
                    TypeId = table.Column<short>(type: "smallint", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_request_event", x => x.Id);
                    table.CheckConstraint("CK_job_request_event_TypeId", "\"TypeId\" BETWEEN 1 AND 9");
                    table.ForeignKey(
                        name: "FK_job_request_event_job_request_RequestId",
                        column: x => x.RequestId,
                        principalTable: "job_request",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_request_event_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "job_event",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    JobId = table.Column<int>(type: "integer", nullable: false),
                    TypeId = table.Column<short>(type: "smallint", nullable: false),
                    FromStepId = table.Column<short>(type: "smallint", nullable: true),
                    ToStepId = table.Column<short>(type: "smallint", nullable: true),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_event", x => x.Id);
                    table.CheckConstraint("CK_job_event_Ids", "\"TypeId\" IN (1, 2, 3) AND (\"FromStepId\" IS NULL OR \"FromStepId\" BETWEEN 1 AND 14) AND (\"ToStepId\" IS NULL OR \"ToStepId\" BETWEEN 1 AND 14)");
                    table.ForeignKey(
                        name: "FK_job_event_job_JobId",
                        column: x => x.JobId,
                        principalTable: "job",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_event_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "job_line",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    JobId = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_line", x => x.Id);
                    table.CheckConstraint("CK_job_line_Amounts", "\"Quantity\" > 0 AND \"Rate\" >= 0 AND \"Amount\" >= 0");
                    table.ForeignKey(
                        name: "FK_job_line_job_JobId",
                        column: x => x.JobId,
                        principalTable: "job",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_job_AssetId",
                table: "job",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_job_AssigneeUserId",
                table: "job",
                column: "AssigneeUserId");

            migrationBuilder.CreateIndex(
                name: "IX_job_CompanyId_Number",
                table: "job",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_job_CompanyId_StepId",
                table: "job",
                columns: new[] { "CompanyId", "StepId" });

            migrationBuilder.CreateIndex(
                name: "IX_job_ContactCompanyId",
                table: "job",
                column: "ContactCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_job_ContactUserId",
                table: "job",
                column: "ContactUserId");

            migrationBuilder.CreateIndex(
                name: "IX_job_CreatedByUserId",
                table: "job",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_job_RequestId",
                table: "job",
                column: "RequestId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_job_event_JobId",
                table: "job_event",
                column: "JobId");

            migrationBuilder.CreateIndex(
                name: "IX_job_event_UserId",
                table: "job_event",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_job_line_JobId",
                table: "job_line",
                column: "JobId");

            migrationBuilder.CreateIndex(
                name: "IX_job_request_AssessmentUserId",
                table: "job_request",
                column: "AssessmentUserId");

            migrationBuilder.CreateIndex(
                name: "IX_job_request_CompanyId_Number",
                table: "job_request",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_job_request_CompanyId_ReceivedDate",
                table: "job_request",
                columns: new[] { "CompanyId", "ReceivedDate" });

            migrationBuilder.CreateIndex(
                name: "IX_job_request_ContactCompanyId",
                table: "job_request",
                column: "ContactCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_job_request_ContactUserId",
                table: "job_request",
                column: "ContactUserId");

            migrationBuilder.CreateIndex(
                name: "IX_job_request_CreatedByUserId",
                table: "job_request",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_job_request_event_RequestId",
                table: "job_request_event",
                column: "RequestId");

            migrationBuilder.CreateIndex(
                name: "IX_job_request_event_UserId",
                table: "job_request_event",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
