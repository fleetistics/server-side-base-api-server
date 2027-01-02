using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class U15SettingsNoticesDemo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_company_notice_event",
                table: "company_notice");

            migrationBuilder.AddColumn<int>(
                name: "ProspectCompanyId",
                table: "demo_account",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProspectContactId",
                table: "demo_account",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Sector",
                table: "demo_account",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SectorOther",
                table: "demo_account",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "checklist_template",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    AppliesId = table.Column<short>(type: "smallint", nullable: false),
                    Items = table.Column<List<string>>(type: "text[]", nullable: false),
                    IsArchived = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_checklist_template", x => x.Id);
                    table.CheckConstraint("CK_checklist_template_Applies", "\"AppliesId\" IN (1, 2)");
                    table.ForeignKey(
                        name: "FK_checklist_template_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_checklist_template_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_document_logo",
                columns: table => new
                {
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    FileName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Width = table.Column<int>(type: "integer", nullable: false),
                    Height = table.Column<int>(type: "integer", nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    UploadedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_document_logo", x => x.CompanyId);
                    table.ForeignKey(
                        name: "FK_company_document_logo_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_document_logo_user_UploadedByUserId",
                        column: x => x.UploadedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_email_template",
                columns: table => new
                {
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    Subject = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_email_template", x => new { x.CompanyId, x.KindId });
                    table.CheckConstraint("CK_company_email_template_kind", "\"KindId\" BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_company_email_template_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_email_template_user_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "job_checklist",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    JobId = table.Column<int>(type: "integer", nullable: false),
                    TemplateId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_checklist", x => x.Id);
                    table.ForeignKey(
                        name: "FK_job_checklist_checklist_template_TemplateId",
                        column: x => x.TemplateId,
                        principalTable: "checklist_template",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_checklist_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_checklist_job_JobId",
                        column: x => x.JobId,
                        principalTable: "job",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_checklist_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "job_checklist_item",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    JobChecklistId = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TickedByUserId = table.Column<int>(type: "integer", nullable: true),
                    TickedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_checklist_item", x => x.Id);
                    table.ForeignKey(
                        name: "FK_job_checklist_item_job_checklist_JobChecklistId",
                        column: x => x.JobChecklistId,
                        principalTable: "job_checklist",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_job_checklist_item_user_TickedByUserId",
                        column: x => x.TickedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_company_notice_event",
                table: "company_notice",
                sql: "\"EventId\" BETWEEN 1 AND 11");

            migrationBuilder.CreateIndex(
                name: "IX_checklist_template_CompanyId_IsArchived",
                table: "checklist_template",
                columns: new[] { "CompanyId", "IsArchived" });

            migrationBuilder.CreateIndex(
                name: "IX_checklist_template_CreatedByUserId",
                table: "checklist_template",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_company_document_logo_UploadedByUserId",
                table: "company_document_logo",
                column: "UploadedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_company_email_template_UpdatedByUserId",
                table: "company_email_template",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_job_checklist_CompanyId",
                table: "job_checklist",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_job_checklist_CreatedByUserId",
                table: "job_checklist",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_job_checklist_JobId_TemplateId",
                table: "job_checklist",
                columns: new[] { "JobId", "TemplateId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_job_checklist_TemplateId",
                table: "job_checklist",
                column: "TemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_job_checklist_item_JobChecklistId",
                table: "job_checklist_item",
                column: "JobChecklistId");

            migrationBuilder.CreateIndex(
                name: "IX_job_checklist_item_TickedByUserId",
                table: "job_checklist_item",
                column: "TickedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_company_notice_event",
                table: "company_notice");

            migrationBuilder.AddCheckConstraint(
                name: "CK_company_notice_event",
                table: "company_notice",
                sql: "\"EventId\" BETWEEN 1 AND 6");
        }
    }
}
