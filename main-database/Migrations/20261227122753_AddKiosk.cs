using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddKiosk : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "kiosk_entry",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    ActionId = table.Column<short>(type: "smallint", nullable: false),
                    OccurredDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RecordedByUserId = table.Column<int>(type: "integer", nullable: false),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    IsUnusual = table.Column<bool>(type: "boolean", nullable: false),
                    PhotoFileName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    NoPhotoReasonId = table.Column<short>(type: "smallint", nullable: true),
                    Latitude = table.Column<double>(type: "double precision", nullable: true),
                    Longitude = table.Column<double>(type: "double precision", nullable: true),
                    AccuracyMeters = table.Column<double>(type: "double precision", nullable: true),
                    TimeOffRequestId = table.Column<int>(type: "integer", nullable: true),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    StatusByUserId = table.Column<int>(type: "integer", nullable: true),
                    StatusDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    StatusNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_kiosk_entry", x => x.Id);
                    table.CheckConstraint("CK_kiosk_entry_action", "\"ActionId\" BETWEEN 1 AND 5");
                    table.CheckConstraint("CK_kiosk_entry_photo", "(\"PhotoFileName\" IS NULL) <> (\"NoPhotoReasonId\" IS NULL)");
                    table.CheckConstraint("CK_kiosk_entry_point", "(\"Latitude\" IS NULL AND \"Longitude\" IS NULL) OR (\"Latitude\" IS NOT NULL AND \"Longitude\" IS NOT NULL AND \"Latitude\" BETWEEN -90 AND 90 AND \"Longitude\" BETWEEN -180 AND 180)");
                    table.CheckConstraint("CK_kiosk_entry_reason", "\"NoPhotoReasonId\" BETWEEN 1 AND 3");
                    table.CheckConstraint("CK_kiosk_entry_status", "\"StatusId\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_kiosk_entry_time_off", "(\"ActionId\" = 5) = (\"TimeOffRequestId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_kiosk_entry_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_kiosk_entry_time_off_request_TimeOffRequestId",
                        column: x => x.TimeOffRequestId,
                        principalTable: "time_off_request",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_kiosk_entry_user_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_kiosk_entry_user_StatusByUserId",
                        column: x => x.StatusByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_kiosk_entry_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "kiosk_guest_visit",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    GuestName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Visiting = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    OccurredDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RecordedByUserId = table.Column<int>(type: "integer", nullable: false),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    PhotoFileName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    NoPhotoReasonId = table.Column<short>(type: "smallint", nullable: true),
                    Latitude = table.Column<double>(type: "double precision", nullable: true),
                    Longitude = table.Column<double>(type: "double precision", nullable: true),
                    AccuracyMeters = table.Column<double>(type: "double precision", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_kiosk_guest_visit", x => x.Id);
                    table.CheckConstraint("CK_kiosk_guest_visit_photo", "(\"PhotoFileName\" IS NULL) <> (\"NoPhotoReasonId\" IS NULL)");
                    table.CheckConstraint("CK_kiosk_guest_visit_point", "(\"Latitude\" IS NULL AND \"Longitude\" IS NULL) OR (\"Latitude\" IS NOT NULL AND \"Longitude\" IS NOT NULL AND \"Latitude\" BETWEEN -90 AND 90 AND \"Longitude\" BETWEEN -180 AND 180)");
                    table.CheckConstraint("CK_kiosk_guest_visit_reason", "\"NoPhotoReasonId\" BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_kiosk_guest_visit_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_kiosk_guest_visit_user_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "kiosk_entry_change",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EntryId = table.Column<int>(type: "integer", nullable: false),
                    FromStatusId = table.Column<short>(type: "smallint", nullable: false),
                    ToStatusId = table.Column<short>(type: "smallint", nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ChangedByUserId = table.Column<int>(type: "integer", nullable: false),
                    ChangedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_kiosk_entry_change", x => x.Id);
                    table.ForeignKey(
                        name: "FK_kiosk_entry_change_kiosk_entry_EntryId",
                        column: x => x.EntryId,
                        principalTable: "kiosk_entry",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_kiosk_entry_change_user_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_kiosk_entry_CompanyId_OccurredDate",
                table: "kiosk_entry",
                columns: new[] { "CompanyId", "OccurredDate" });

            migrationBuilder.CreateIndex(
                name: "IX_kiosk_entry_CompanyId_RequestKey",
                table: "kiosk_entry",
                columns: new[] { "CompanyId", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_kiosk_entry_CompanyId_UserId_OccurredDate",
                table: "kiosk_entry",
                columns: new[] { "CompanyId", "UserId", "OccurredDate" });

            migrationBuilder.CreateIndex(
                name: "IX_kiosk_entry_RecordedByUserId",
                table: "kiosk_entry",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_kiosk_entry_StatusByUserId",
                table: "kiosk_entry",
                column: "StatusByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_kiosk_entry_TimeOffRequestId",
                table: "kiosk_entry",
                column: "TimeOffRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_kiosk_entry_UserId",
                table: "kiosk_entry",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_kiosk_entry_change_ChangedByUserId",
                table: "kiosk_entry_change",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_kiosk_entry_change_EntryId",
                table: "kiosk_entry_change",
                column: "EntryId");

            migrationBuilder.CreateIndex(
                name: "IX_kiosk_guest_visit_CompanyId_OccurredDate",
                table: "kiosk_guest_visit",
                columns: new[] { "CompanyId", "OccurredDate" });

            migrationBuilder.CreateIndex(
                name: "IX_kiosk_guest_visit_CompanyId_RequestKey",
                table: "kiosk_guest_visit",
                columns: new[] { "CompanyId", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_kiosk_guest_visit_RecordedByUserId",
                table: "kiosk_guest_visit",
                column: "RecordedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
