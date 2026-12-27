using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddCitizenCases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "citizen_case",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Year = table.Column<short>(type: "smallint", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    CategoryCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    SubCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    Location = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Point = table.Column<Point>(type: "geometry (Point, 4326)", nullable: true),
                    IsAnonymous = table.Column<bool>(type: "boolean", nullable: false),
                    ReporterName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ReporterEmail = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    ReporterPhone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    PriorityId = table.Column<short>(type: "smallint", nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    DepartmentCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    SourceId = table.Column<short>(type: "smallint", nullable: false),
                    JobId = table.Column<int>(type: "integer", nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_citizen_case", x => x.Id);
                    table.CheckConstraint("CK_citizen_case_Anonymous", "NOT \"IsAnonymous\" OR (\"ReporterName\" IS NULL AND \"ReporterEmail\" IS NULL AND \"ReporterPhone\" IS NULL)");
                    table.CheckConstraint("CK_citizen_case_Priority", "\"PriorityId\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_citizen_case_Source", "\"SourceId\" BETWEEN 1 AND 2");
                    table.CheckConstraint("CK_citizen_case_Staff", "\"SourceId\" <> 2 OR \"CreatedByUserId\" IS NOT NULL");
                    table.CheckConstraint("CK_citizen_case_Status", "\"StatusId\" BETWEEN 1 AND 6");
                    table.ForeignKey(
                        name: "FK_citizen_case_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_citizen_case_job_JobId",
                        column: x => x.JobId,
                        principalTable: "job",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_citizen_case_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "citizen_case_event",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CaseId = table.Column<int>(type: "integer", nullable: false),
                    TypeId = table.Column<short>(type: "smallint", nullable: false),
                    OldCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    NewCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    UserId = table.Column<int>(type: "integer", nullable: true),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_citizen_case_event", x => x.Id);
                    table.CheckConstraint("CK_citizen_case_event_Type", "\"TypeId\" BETWEEN 1 AND 7");
                    table.ForeignKey(
                        name: "FK_citizen_case_event_citizen_case_CaseId",
                        column: x => x.CaseId,
                        principalTable: "citizen_case",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_citizen_case_event_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "citizen_case_file",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CaseId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    FileName = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    OriginalName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    UploadedByUserId = table.Column<int>(type: "integer", nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_citizen_case_file", x => x.Id);
                    table.CheckConstraint("CK_citizen_case_file_kind", "\"KindId\" BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_citizen_case_file_citizen_case_CaseId",
                        column: x => x.CaseId,
                        principalTable: "citizen_case",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_citizen_case_file_user_UploadedByUserId",
                        column: x => x.UploadedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_citizen_case_CompanyId_CreationDate",
                table: "citizen_case",
                columns: new[] { "CompanyId", "CreationDate" });

            migrationBuilder.CreateIndex(
                name: "IX_citizen_case_CompanyId_StatusId",
                table: "citizen_case",
                columns: new[] { "CompanyId", "StatusId" });

            migrationBuilder.CreateIndex(
                name: "IX_citizen_case_CompanyId_Year_Number",
                table: "citizen_case",
                columns: new[] { "CompanyId", "Year", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_citizen_case_CreatedByUserId",
                table: "citizen_case",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_citizen_case_JobId",
                table: "citizen_case",
                column: "JobId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_citizen_case_event_CaseId",
                table: "citizen_case_event",
                column: "CaseId");

            migrationBuilder.CreateIndex(
                name: "IX_citizen_case_event_UserId",
                table: "citizen_case_event",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_citizen_case_file_CaseId",
                table: "citizen_case_file",
                column: "CaseId");

            migrationBuilder.CreateIndex(
                name: "IX_citizen_case_file_FileName",
                table: "citizen_case_file",
                column: "FileName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_citizen_case_file_UploadedByUserId",
                table: "citizen_case_file",
                column: "UploadedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
