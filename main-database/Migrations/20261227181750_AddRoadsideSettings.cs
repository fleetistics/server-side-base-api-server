using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddRoadsideSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "roadside_notice",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EventId = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    DueDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roadside_notice", x => x.Id);
                    table.CheckConstraint("CK_roadside_notice_kind", "\"KindId\" BETWEEN 1 AND 2");
                    table.CheckConstraint("CK_roadside_notice_status", "\"StatusId\" BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_roadside_notice_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_roadside_notice_roadside_event_EventId",
                        column: x => x.EventId,
                        principalTable: "roadside_event",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "roadside_provider",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                    Phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roadside_provider", x => x.Id);
                    table.CheckConstraint("CK_roadside_provider_default", "NOT \"IsDefault\" OR \"IsActive\"");
                    table.ForeignKey(
                        name: "FK_roadside_provider_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "roadside_settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    NotifyOn = table.Column<bool>(type: "boolean", nullable: false),
                    RemindOn = table.Column<bool>(type: "boolean", nullable: false),
                    RemindMinutes = table.Column<short>(type: "smallint", nullable: false),
                    CreateWorkOrder = table.Column<bool>(type: "boolean", nullable: false),
                    PortalUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ChangedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ChangedByUserId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roadside_settings", x => x.Id);
                    table.CheckConstraint("CK_roadside_settings_minutes", "\"RemindMinutes\" BETWEEN 1 AND 240");
                    table.ForeignKey(
                        name: "FK_roadside_settings_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_roadside_settings_user_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "roadside_settings_person",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roadside_settings_person", x => x.Id);
                    table.CheckConstraint("CK_roadside_settings_person_kind", "\"KindId\" BETWEEN 1 AND 2");
                    table.ForeignKey(
                        name: "FK_roadside_settings_person_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_roadside_settings_person_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "roadside_notice_email",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    NoticeId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    EmailStatusId = table.Column<short>(type: "smallint", nullable: false),
                    EmailRef = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    EmailDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Attempts = table.Column<short>(type: "smallint", nullable: false),
                    NextAttempt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Problem = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roadside_notice_email", x => x.Id);
                    table.CheckConstraint("CK_roadside_notice_email_status", "\"EmailStatusId\" BETWEEN 1 AND 6");
                    table.ForeignKey(
                        name: "FK_roadside_notice_email_roadside_notice_NoticeId",
                        column: x => x.NoticeId,
                        principalTable: "roadside_notice",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_roadside_notice_email_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_roadside_notice_CompanyId",
                table: "roadside_notice",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_roadside_notice_DueDate",
                table: "roadside_notice",
                column: "DueDate",
                filter: "\"StatusId\" = 1");

            migrationBuilder.CreateIndex(
                name: "IX_roadside_notice_EventId_KindId",
                table: "roadside_notice",
                columns: new[] { "EventId", "KindId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_roadside_notice_email_EmailStatusId_Id",
                table: "roadside_notice_email",
                columns: new[] { "EmailStatusId", "Id" },
                filter: "\"EmailStatusId\" IN (1, 2, 3)");

            migrationBuilder.CreateIndex(
                name: "IX_roadside_notice_email_NoticeId_UserId",
                table: "roadside_notice_email",
                columns: new[] { "NoticeId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_roadside_notice_email_UserId",
                table: "roadside_notice_email",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_roadside_provider_CompanyId_Name",
                table: "roadside_provider",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_roadside_provider_Default",
                table: "roadside_provider",
                column: "CompanyId",
                unique: true,
                filter: "\"IsDefault\"");

            migrationBuilder.CreateIndex(
                name: "IX_roadside_settings_ChangedByUserId",
                table: "roadside_settings",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_roadside_settings_CompanyId",
                table: "roadside_settings",
                column: "CompanyId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_roadside_settings_person_CompanyId_UserId_KindId",
                table: "roadside_settings_person",
                columns: new[] { "CompanyId", "UserId", "KindId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_roadside_settings_person_UserId",
                table: "roadside_settings_person",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
