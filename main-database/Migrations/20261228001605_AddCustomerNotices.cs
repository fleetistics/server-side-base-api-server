using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerNotices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "customer_notice",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Body = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                    SeverityId = table.Column<short>(type: "smallint", nullable: false),
                    TemplateName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    AllCompanies = table.Column<bool>(type: "boolean", nullable: false),
                    CompanyIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    RoleIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    RoleNames = table.Column<string[]>(type: "text[]", nullable: false),
                    InBell = table.Column<bool>(type: "boolean", nullable: false),
                    InWindow = table.Column<bool>(type: "boolean", nullable: false),
                    ByEmail = table.Column<bool>(type: "boolean", nullable: false),
                    EndDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PortalUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CompanyCount = table.Column<int>(type: "integer", nullable: false),
                    PeopleCount = table.Column<int>(type: "integer", nullable: false),
                    SentByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LiftedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LiftedByUserId = table.Column<int>(type: "integer", nullable: true),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_notice", x => x.Id);
                    table.CheckConstraint("CK_customer_notice_severity", "\"SeverityId\" BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_customer_notice_user_LiftedByUserId",
                        column: x => x.LiftedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_notice_user_SentByUserId",
                        column: x => x.SentByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_notice_template",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                    SeverityId = table.Column<short>(type: "smallint", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Body = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                    InBell = table.Column<bool>(type: "boolean", nullable: false),
                    InWindow = table.Column<bool>(type: "boolean", nullable: false),
                    ByEmail = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    UpdatedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_notice_template", x => x.Id);
                    table.CheckConstraint("CK_customer_notice_template_severity", "\"SeverityId\" BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_customer_notice_template_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_notice_template_user_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "user_notification",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    SourceId = table.Column<int>(type: "integer", nullable: false),
                    SeverityId = table.Column<short>(type: "smallint", nullable: false),
                    Title = table.Column<string>(type: "text", nullable: false),
                    Body = table.Column<string>(type: "text", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    InBell = table.Column<bool>(type: "boolean", nullable: false),
                    InWindow = table.Column<bool>(type: "boolean", nullable: false),
                    ReadDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DismissedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_notification", x => x.Id);
                    table.CheckConstraint("CK_user_notification_kind", "\"KindId\" BETWEEN 1 AND 1");
                    table.CheckConstraint("CK_user_notification_severity", "\"SeverityId\" BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_user_notification_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_user_notification_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_notice_recipient",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    NoticeId = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    EmailStatusId = table.Column<short>(type: "smallint", nullable: false),
                    EmailRef = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Problem = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_notice_recipient", x => x.Id);
                    table.CheckConstraint("CK_customer_notice_recipient_status", "\"EmailStatusId\" BETWEEN 1 AND 7");
                    table.ForeignKey(
                        name: "FK_customer_notice_recipient_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_notice_recipient_customer_notice_NoticeId",
                        column: x => x.NoticeId,
                        principalTable: "customer_notice",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_notice_recipient_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_customer_notice_LiftedByUserId",
                table: "customer_notice",
                column: "LiftedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_customer_notice_RequestKey",
                table: "customer_notice",
                column: "RequestKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customer_notice_SentByUserId",
                table: "customer_notice",
                column: "SentByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_customer_notice_recipient_CompanyId",
                table: "customer_notice_recipient",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_customer_notice_recipient_EmailStatusId_Id",
                table: "customer_notice_recipient",
                columns: new[] { "EmailStatusId", "Id" },
                filter: "\"EmailStatusId\" IN (2, 3, 4)");

            migrationBuilder.CreateIndex(
                name: "IX_customer_notice_recipient_NoticeId_CompanyId_UserId",
                table: "customer_notice_recipient",
                columns: new[] { "NoticeId", "CompanyId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customer_notice_recipient_UserId",
                table: "customer_notice_recipient",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_customer_notice_template_CreatedByUserId",
                table: "customer_notice_template",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_customer_notice_template_Name",
                table: "customer_notice_template",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customer_notice_template_UpdatedByUserId",
                table: "customer_notice_template",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_user_notification_CompanyId_UserId_Id",
                table: "user_notification",
                columns: new[] { "CompanyId", "UserId", "Id" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_user_notification_KindId_SourceId_CompanyId_UserId",
                table: "user_notification",
                columns: new[] { "KindId", "SourceId", "CompanyId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_notification_UserId",
                table: "user_notification",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
