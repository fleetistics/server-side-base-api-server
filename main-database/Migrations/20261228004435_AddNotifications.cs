using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_user_notification_kind",
                table: "user_notification");

            migrationBuilder.CreateTable(
                name: "company_notice",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    EventId = table.Column<short>(type: "smallint", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Body = table.Column<string>(type: "text", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_notice", x => x.Id);
                    table.CheckConstraint("CK_company_notice_event", "\"EventId\" BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "FK_company_notice_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notification_rule",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    EventId = table.Column<short>(type: "smallint", nullable: false),
                    BellOn = table.Column<bool>(type: "boolean", nullable: false),
                    EmailOn = table.Column<bool>(type: "boolean", nullable: false),
                    NextCheckDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastGeofenceEventId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification_rule", x => x.Id);
                    table.CheckConstraint("CK_notification_rule_event", "\"EventId\" BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "FK_notification_rule_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notification_rule_person",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    EventId = table.Column<short>(type: "smallint", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification_rule_person", x => x.Id);
                    table.CheckConstraint("CK_notification_rule_person_event", "\"EventId\" BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "FK_notification_rule_person_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_notification_rule_person_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notification_settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    PortalUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ChangedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ChangedByUserId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification_settings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_notification_settings_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_notification_settings_user_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notification_state",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    EventId = table.Column<short>(type: "smallint", nullable: false),
                    SubjectId = table.Column<int>(type: "integer", nullable: false),
                    StateId = table.Column<short>(type: "smallint", nullable: false),
                    Cycle = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification_state", x => x.Id);
                    table.CheckConstraint("CK_notification_state_event", "\"EventId\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_notification_state_state", "\"StateId\" BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_notification_state_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reminder_template",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                    CategoryId = table.Column<short>(type: "smallint", nullable: false),
                    Subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reminder_template", x => x.Id);
                    table.CheckConstraint("CK_reminder_template_category", "\"CategoryId\" BETWEEN 1 AND 7");
                    table.ForeignKey(
                        name: "FK_reminder_template_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_reminder_template_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "support_case_reminder",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CaseId = table.Column<int>(type: "integer", nullable: false),
                    IsOn = table.Column<bool>(type: "boolean", nullable: false),
                    EveryDays = table.Column<short>(type: "smallint", nullable: false),
                    Subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    PortalUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LastReminderDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ChangedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ChangedByUserId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_support_case_reminder", x => x.Id);
                    table.CheckConstraint("CK_support_case_reminder_days", "\"EveryDays\" BETWEEN 1 AND 90");
                    table.ForeignKey(
                        name: "FK_support_case_reminder_support_case_CaseId",
                        column: x => x.CaseId,
                        principalTable: "support_case",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_support_case_reminder_user_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notification_email",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    NoticeId = table.Column<int>(type: "integer", nullable: true),
                    ReminderId = table.Column<int>(type: "integer", nullable: true),
                    UserId = table.Column<int>(type: "integer", nullable: true),
                    EmailStatusId = table.Column<short>(type: "smallint", nullable: false),
                    EmailRef = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    EmailDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Attempts = table.Column<short>(type: "smallint", nullable: false),
                    NextAttempt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Problem = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification_email", x => x.Id);
                    table.CheckConstraint("CK_notification_email_person", "\"NoticeId\" IS NULL OR \"UserId\" IS NOT NULL");
                    table.CheckConstraint("CK_notification_email_source", "(\"NoticeId\" IS NULL) <> (\"ReminderId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_notification_email_company_notice_NoticeId",
                        column: x => x.NoticeId,
                        principalTable: "company_notice",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_notification_email_support_case_reminder_ReminderId",
                        column: x => x.ReminderId,
                        principalTable: "support_case_reminder",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_notification_email_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_user_notification_kind",
                table: "user_notification",
                sql: "\"KindId\" BETWEEN 1 AND 2");

            migrationBuilder.CreateIndex(
                name: "IX_company_notice_CompanyId_CreationDate",
                table: "company_notice",
                columns: new[] { "CompanyId", "CreationDate" });

            migrationBuilder.CreateIndex(
                name: "IX_notification_email_EmailStatusId_Id",
                table: "notification_email",
                columns: new[] { "EmailStatusId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_notification_email_NoticeId_UserId",
                table: "notification_email",
                columns: new[] { "NoticeId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_notification_email_ReminderId_Id",
                table: "notification_email",
                columns: new[] { "ReminderId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_notification_email_UserId",
                table: "notification_email",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_notification_rule_CompanyId_EventId",
                table: "notification_rule",
                columns: new[] { "CompanyId", "EventId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_notification_rule_NextCheckDate",
                table: "notification_rule",
                column: "NextCheckDate",
                filter: "\"BellOn\" OR \"EmailOn\"");

            migrationBuilder.CreateIndex(
                name: "IX_notification_rule_person_CompanyId_EventId_UserId",
                table: "notification_rule_person",
                columns: new[] { "CompanyId", "EventId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_notification_rule_person_UserId",
                table: "notification_rule_person",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_notification_settings_ChangedByUserId",
                table: "notification_settings",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_notification_settings_CompanyId",
                table: "notification_settings",
                column: "CompanyId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_notification_state_CompanyId_EventId_SubjectId",
                table: "notification_state",
                columns: new[] { "CompanyId", "EventId", "SubjectId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reminder_template_CompanyId_Name",
                table: "reminder_template",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reminder_template_CreatedByUserId",
                table: "reminder_template",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_support_case_reminder_CaseId",
                table: "support_case_reminder",
                column: "CaseId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_support_case_reminder_ChangedByUserId",
                table: "support_case_reminder",
                column: "ChangedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_user_notification_kind",
                table: "user_notification");

            migrationBuilder.AddCheckConstraint(
                name: "CK_user_notification_kind",
                table: "user_notification",
                sql: "\"KindId\" BETWEEN 1 AND 1");
        }
    }
}
