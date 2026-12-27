using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddRideshare : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rideshare_asset",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    CompanyAssetId = table.Column<int>(type: "integer", nullable: false),
                    ModeId = table.Column<short>(type: "smallint", nullable: false),
                    ParkingSpace = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rideshare_asset", x => x.Id);
                    table.CheckConstraint("CK_rideshare_asset_Mode", "\"ModeId\" BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_rideshare_asset_asset_company_asset_CompanyAssetId",
                        column: x => x.CompanyAssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rideshare_asset_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rideshare_reminder_setting",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    ReminderId = table.Column<short>(type: "smallint", nullable: false),
                    IsOn = table.Column<bool>(type: "boolean", nullable: false),
                    Amount = table.Column<short>(type: "smallint", nullable: false),
                    UnitId = table.Column<short>(type: "smallint", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rideshare_reminder_setting", x => x.Id);
                    table.CheckConstraint("CK_rideshare_reminder_setting_Amount", "\"Amount\" BETWEEN 0 AND 720");
                    table.CheckConstraint("CK_rideshare_reminder_setting_Reminder", "\"ReminderId\" BETWEEN 1 AND 6");
                    table.CheckConstraint("CK_rideshare_reminder_setting_Unit", "\"UnitId\" BETWEEN 1 AND 2");
                    table.ForeignKey(
                        name: "FK_rideshare_reminder_setting_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rideshare_reservation",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    CompanyAssetId = table.Column<int>(type: "integer", nullable: false),
                    DriverUserId = table.Column<int>(type: "integer", nullable: false),
                    StartDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    BusyFrom = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Purpose = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    OutDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReturnedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    IsLate = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CanceledByUserId = table.Column<int>(type: "integer", nullable: true),
                    CanceledDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rideshare_reservation", x => x.Id);
                    table.CheckConstraint("CK_rideshare_reservation_Status", "\"StatusId\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_rideshare_reservation_Times", "\"EndDate\" > \"StartDate\" AND \"BusyFrom\" <= \"StartDate\"");
                    table.ForeignKey(
                        name: "FK_rideshare_reservation_asset_company_asset_CompanyAssetId",
                        column: x => x.CompanyAssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rideshare_reservation_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rideshare_reservation_user_CanceledByUserId",
                        column: x => x.CanceledByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rideshare_reservation_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rideshare_reservation_user_DriverUserId",
                        column: x => x.DriverUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rideshare_settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    KeyPickupText = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    KeyDropoffText = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    PortalUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rideshare_settings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_rideshare_settings_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rideshare_file",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReservationId = table.Column<int>(type: "integer", nullable: false),
                    StageId = table.Column<short>(type: "smallint", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    FileName = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    OriginalName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    UploadedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rideshare_file", x => x.Id);
                    table.CheckConstraint("CK_rideshare_file_kind", "\"KindId\" BETWEEN 1 AND 3");
                    table.CheckConstraint("CK_rideshare_file_Stage", "\"StageId\" BETWEEN 1 AND 2");
                    table.ForeignKey(
                        name: "FK_rideshare_file_rideshare_reservation_ReservationId",
                        column: x => x.ReservationId,
                        principalTable: "rideshare_reservation",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rideshare_file_user_UploadedByUserId",
                        column: x => x.UploadedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rideshare_inspection",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReservationId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    Fuel = table.Column<short>(type: "smallint", nullable: false),
                    OdometerMeters = table.Column<double>(type: "double precision", nullable: true),
                    PassedChecks = table.Column<short[]>(type: "smallint[]", nullable: false),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rideshare_inspection", x => x.Id);
                    table.CheckConstraint("CK_rideshare_inspection_Fuel", "\"Fuel\" BETWEEN 0 AND 4");
                    table.CheckConstraint("CK_rideshare_inspection_Kind", "\"KindId\" BETWEEN 1 AND 2");
                    table.ForeignKey(
                        name: "FK_rideshare_inspection_rideshare_reservation_ReservationId",
                        column: x => x.ReservationId,
                        principalTable: "rideshare_reservation",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rideshare_inspection_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rideshare_issue",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReservationId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    Text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rideshare_issue", x => x.Id);
                    table.CheckConstraint("CK_rideshare_issue_Kind", "\"KindId\" BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_rideshare_issue_rideshare_reservation_ReservationId",
                        column: x => x.ReservationId,
                        principalTable: "rideshare_reservation",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rideshare_issue_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rideshare_notice",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReservationId = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    ReminderId = table.Column<short>(type: "smallint", nullable: false),
                    DriverUserId = table.Column<int>(type: "integer", nullable: false),
                    DueDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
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
                    table.PrimaryKey("PK_rideshare_notice", x => x.Id);
                    table.CheckConstraint("CK_rideshare_notice_Reminder", "\"ReminderId\" BETWEEN 1 AND 6");
                    table.CheckConstraint("CK_rideshare_notice_Status", "\"EmailStatusId\" BETWEEN 1 AND 6");
                    table.ForeignKey(
                        name: "FK_rideshare_notice_rideshare_reservation_ReservationId",
                        column: x => x.ReservationId,
                        principalTable: "rideshare_reservation",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rideshare_notice_user_DriverUserId",
                        column: x => x.DriverUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_asset_CompanyAssetId",
                table: "rideshare_asset",
                column: "CompanyAssetId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_asset_CompanyId",
                table: "rideshare_asset",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_file_FileName",
                table: "rideshare_file",
                column: "FileName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_file_ReservationId",
                table: "rideshare_file",
                column: "ReservationId");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_file_UploadedByUserId",
                table: "rideshare_file",
                column: "UploadedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_inspection_ReservationId_KindId",
                table: "rideshare_inspection",
                columns: new[] { "ReservationId", "KindId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_inspection_UserId",
                table: "rideshare_inspection",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_issue_ReservationId",
                table: "rideshare_issue",
                column: "ReservationId");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_issue_UserId",
                table: "rideshare_issue",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_notice_DriverUserId",
                table: "rideshare_notice",
                column: "DriverUserId");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_notice_EmailStatusId_DueDate",
                table: "rideshare_notice",
                columns: new[] { "EmailStatusId", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_notice_ReservationId_ReminderId_DriverUserId_DueD~",
                table: "rideshare_notice",
                columns: new[] { "ReservationId", "ReminderId", "DriverUserId", "DueDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_reminder_setting_CompanyId_ReminderId",
                table: "rideshare_reminder_setting",
                columns: new[] { "CompanyId", "ReminderId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_reservation_CanceledByUserId",
                table: "rideshare_reservation",
                column: "CanceledByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_reservation_CompanyAssetId",
                table: "rideshare_reservation",
                column: "CompanyAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_reservation_CompanyId_Number",
                table: "rideshare_reservation",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_reservation_CompanyId_StartDate",
                table: "rideshare_reservation",
                columns: new[] { "CompanyId", "StartDate" });

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_reservation_CompanyId_StatusId",
                table: "rideshare_reservation",
                columns: new[] { "CompanyId", "StatusId" });

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_reservation_CreatedByUserId",
                table: "rideshare_reservation",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_reservation_DriverUserId",
                table: "rideshare_reservation",
                column: "DriverUserId");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_reservation_Out",
                table: "rideshare_reservation",
                column: "CompanyAssetId",
                unique: true,
                filter: "\"StatusId\" = 2");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_settings_CompanyId",
                table: "rideshare_settings",
                column: "CompanyId",
                unique: true);

            // No double booking: reserved and checked out reservations of one asset may touch but not overlap. Both sides are ranges, so no extension is needed.
            migrationBuilder.Sql("""
                ALTER TABLE rideshare_reservation ADD CONSTRAINT "EX_rideshare_reservation_Busy"
                EXCLUDE USING gist (int4range("CompanyAssetId", "CompanyAssetId", '[]') WITH &&, tstzrange("BusyFrom", "EndDate", '[)') WITH &&)
                WHERE ("StatusId" IN (1, 2));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
