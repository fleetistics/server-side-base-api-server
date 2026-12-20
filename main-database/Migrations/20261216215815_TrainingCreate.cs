using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <summary>
    /// In-app Training (Step 30). Up: creates <c>training_attempt</c>, <c>training_answer</c> and <c>training_feedback</c> (the <c>LatestUpdate</c> triggers come from the
    /// shared SQL generator for row-version columns), then in plain SQL (a) makes sure the page rows of the training screens exist, (b) links the menu items that have
    /// the route but no page yet. Both SQL steps insert or link only what is missing, so they are safe to run again.
    /// Down: drops only the three tables. The page rows and menu links stay (harmless; Up handles them again).
    /// </summary>
    public partial class TrainingCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "training_attempt",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    CourseId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CourseVersion = table.Column<int>(type: "integer", nullable: false),
                    Track = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RequestId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TotalQuestions = table.Column<int>(type: "integer", nullable: false),
                    CorrectCount = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    ScorePercent = table.Column<int>(type: "integer", nullable: true),
                    Passed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastActivityAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_training_attempt", x => x.Id);
                    table.ForeignKey(
                        name: "FK_training_attempt_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_training_attempt_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "training_feedback",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    CourseId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CourseVersion = table.Column<int>(type: "integer", nullable: false),
                    SlideId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "new"),
                    AdminNote = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    RequestId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_training_feedback", x => x.Id);
                    table.ForeignKey(
                        name: "FK_training_feedback_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_training_feedback_user_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_training_feedback_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "training_answer",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AttemptId = table.Column<int>(type: "integer", nullable: false),
                    SlideId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    QuestionId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ChoiceIndex = table.Column<int>(type: "integer", nullable: false),
                    Correct = table.Column<bool>(type: "boolean", nullable: false),
                    AnsweredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_training_answer", x => x.Id);
                    table.ForeignKey(
                        name: "FK_training_answer_training_attempt_AttemptId",
                        column: x => x.AttemptId,
                        principalTable: "training_attempt",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_training_answer_AttemptId_SlideId_QuestionId",
                table: "training_answer",
                columns: new[] { "AttemptId", "SlideId", "QuestionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_training_attempt_CompanyId_FinishedAt",
                table: "training_attempt",
                columns: new[] { "CompanyId", "FinishedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_training_attempt_CompanyId_UserId_CourseId",
                table: "training_attempt",
                columns: new[] { "CompanyId", "UserId", "CourseId" });

            migrationBuilder.CreateIndex(
                name: "IX_training_attempt_CompanyId_UserId_RequestId",
                table: "training_attempt",
                columns: new[] { "CompanyId", "UserId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_training_attempt_UserId",
                table: "training_attempt",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_training_feedback_CompanyId_UserId_RequestId",
                table: "training_feedback",
                columns: new[] { "CompanyId", "UserId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_training_feedback_Status_CreatedAt",
                table: "training_feedback",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_training_feedback_UpdatedByUserId",
                table: "training_feedback",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_training_feedback_UserId",
                table: "training_feedback",
                column: "UserId");

            // (a) The page rows of the training screens (person is reached from the dashboard and has no menu item, so it is not listed).
            // The Portal Admin pages are SiteOwner level. support-training/training already exists (page 116 locally); a conflict skips it.
            migrationBuilder.Sql("""
                INSERT INTO application_page ("Path","ClientApplicationId","CodeClassName","CodeSyncState","Title","CompanyPermissionLevelId")
                VALUES
                  ('support-training/training',1,'Training',1,'Training',NULL),
                  ('support-training/training/my-training',1,'TrainingMyTraining',1,'My training',NULL),
                  ('support-training/training/dashboard',1,'TrainingDashboard',1,'Training dashboard',NULL),
                  ('portal-admin/training',1,'PortalAdminTraining',1,'Training',1),
                  ('portal-admin/training/feedback',1,'PortalAdminTrainingFeedback',1,'Training feedback',1),
                  ('portal-admin/training/course-checks',1,'PortalAdminTrainingCourseChecks',1,'Course checks',1)
                ON CONFLICT ("ClientApplicationId","Path") DO NOTHING;
                """);

            // (b) Link the menu items (the template menu and company copies) that have the route and no page yet.
            migrationBuilder.Sql("""
                UPDATE application_menu_item i
                SET "ApplicationPageId" = p."Id"
                FROM (VALUES
                  ('/support-training/training/my-training','support-training/training/my-training'),
                  ('/support-training/training/dashboard','support-training/training/dashboard'),
                  ('/portal-admin/training','portal-admin/training'),
                  ('/portal-admin/training/feedback','portal-admin/training/feedback'),
                  ('/portal-admin/training/course-checks','portal-admin/training/course-checks')
                ) AS m(route, page_path)
                JOIN application_page p ON p."ClientApplicationId" = 1 AND p."Path" = m.page_path
                WHERE i."ApplicationPageId" IS NULL AND i."Path" = m.route;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "training_answer");

            migrationBuilder.DropTable(
                name: "training_attempt");

            migrationBuilder.DropTable(
                name: "training_feedback");
        }
    }
}
