using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddSupportCases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "support_case",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    AssignedToUserId = table.Column<int>(type: "integer", nullable: true),
                    ContactName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    CcEmail = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    Phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    BestTimeId = table.Column<short>(type: "smallint", nullable: false),
                    TimeZone = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Remark = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: true),
                    CategoryId = table.Column<short>(type: "smallint", nullable: false),
                    PriorityId = table.Column<short>(type: "smallint", nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastActivityDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_support_case", x => x.Id);
                    table.CheckConstraint("CK_support_case_best_time", "\"BestTimeId\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_support_case_category", "\"CategoryId\" BETWEEN 1 AND 7");
                    table.CheckConstraint("CK_support_case_priority", "\"PriorityId\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_support_case_status", "\"StatusId\" BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_support_case_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_support_case_user_AssignedToUserId",
                        column: x => x.AssignedToUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_support_case_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "support_case_change",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CaseId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    FromId = table.Column<short>(type: "smallint", nullable: true),
                    ToId = table.Column<short>(type: "smallint", nullable: true),
                    FromUserId = table.Column<int>(type: "integer", nullable: true),
                    ToUserId = table.Column<int>(type: "integer", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ChangedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_support_case_change", x => x.Id);
                    table.CheckConstraint("CK_support_case_change_kind", "\"KindId\" BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "FK_support_case_change_support_case_CaseId",
                        column: x => x.CaseId,
                        principalTable: "support_case",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_support_case_change_user_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_support_case_change_user_FromUserId",
                        column: x => x.FromUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_support_case_change_user_ToUserId",
                        column: x => x.ToUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "support_case_file",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CaseId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    FileName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    OriginalName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    UploadedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_support_case_file", x => x.Id);
                    table.ForeignKey(
                        name: "FK_support_case_file_support_case_CaseId",
                        column: x => x.CaseId,
                        principalTable: "support_case",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_support_case_file_user_UploadedByUserId",
                        column: x => x.UploadedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "support_case_internal",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CaseId = table.Column<int>(type: "integer", nullable: false),
                    ManufacturerCase = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ShippingTicket = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Installer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Memo = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ColorTagId = table.Column<short>(type: "smallint", nullable: true),
                    NextStepId = table.Column<short>(type: "smallint", nullable: true),
                    UpdatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_support_case_internal", x => x.Id);
                    table.CheckConstraint("CK_support_case_internal_step", "\"NextStepId\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_support_case_internal_tag", "\"ColorTagId\" BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "FK_support_case_internal_support_case_CaseId",
                        column: x => x.CaseId,
                        principalTable: "support_case",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_support_case_internal_user_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "support_case_message",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CaseId = table.Column<int>(type: "integer", nullable: false),
                    Body = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                    IsFromSupport = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_support_case_message", x => x.Id);
                    table.ForeignKey(
                        name: "FK_support_case_message_support_case_CaseId",
                        column: x => x.CaseId,
                        principalTable: "support_case",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_support_case_message_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "support_case_note",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CaseId = table.Column<int>(type: "integer", nullable: false),
                    Body = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_support_case_note", x => x.Id);
                    table.ForeignKey(
                        name: "FK_support_case_note_support_case_CaseId",
                        column: x => x.CaseId,
                        principalTable: "support_case",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_support_case_note_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_support_case_AssignedToUserId",
                table: "support_case",
                column: "AssignedToUserId");

            migrationBuilder.CreateIndex(
                name: "IX_support_case_CompanyId_LastActivityDate",
                table: "support_case",
                columns: new[] { "CompanyId", "LastActivityDate" });

            migrationBuilder.CreateIndex(
                name: "IX_support_case_CompanyId_RequestKey",
                table: "support_case",
                columns: new[] { "CompanyId", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_support_case_CreatedByUserId",
                table: "support_case",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_support_case_Number",
                table: "support_case",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_support_case_change_CaseId",
                table: "support_case_change",
                column: "CaseId");

            migrationBuilder.CreateIndex(
                name: "IX_support_case_change_ChangedByUserId",
                table: "support_case_change",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_support_case_change_FromUserId",
                table: "support_case_change",
                column: "FromUserId");

            migrationBuilder.CreateIndex(
                name: "IX_support_case_change_ToUserId",
                table: "support_case_change",
                column: "ToUserId");

            migrationBuilder.CreateIndex(
                name: "IX_support_case_file_CaseId",
                table: "support_case_file",
                column: "CaseId");

            migrationBuilder.CreateIndex(
                name: "IX_support_case_file_UploadedByUserId",
                table: "support_case_file",
                column: "UploadedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_support_case_internal_CaseId",
                table: "support_case_internal",
                column: "CaseId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_support_case_internal_UpdatedByUserId",
                table: "support_case_internal",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_support_case_message_CaseId_RequestKey",
                table: "support_case_message",
                columns: new[] { "CaseId", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_support_case_message_CreatedByUserId",
                table: "support_case_message",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_support_case_note_CaseId",
                table: "support_case_note",
                column: "CaseId");

            migrationBuilder.CreateIndex(
                name: "IX_support_case_note_CreatedByUserId",
                table: "support_case_note",
                column: "CreatedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
