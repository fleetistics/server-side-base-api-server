using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddTimeOff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "time_off_request",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    TypeId = table.Column<short>(type: "smallint", nullable: false),
                    OtherType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    DecidedByUserId = table.Column<int>(type: "integer", nullable: true),
                    DecidedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_time_off_request", x => x.Id);
                    table.CheckConstraint("CK_time_off_request_dates", "\"EndDate\" >= \"StartDate\"");
                    table.CheckConstraint("CK_time_off_request_status", "\"StatusId\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_time_off_request_type", "\"TypeId\" BETWEEN 1 AND 8");
                    table.ForeignKey(
                        name: "FK_time_off_request_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_time_off_request_user_DecidedByUserId",
                        column: x => x.DecidedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_time_off_request_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "time_off_request_counter",
                columns: table => new
                {
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    LastNumber = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_time_off_request_counter", x => x.CompanyId);
                    table.ForeignKey(
                        name: "FK_time_off_request_counter_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "time_off_request_change",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RequestId = table.Column<int>(type: "integer", nullable: false),
                    FromStatusId = table.Column<short>(type: "smallint", nullable: true),
                    ToStatusId = table.Column<short>(type: "smallint", nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ChangedByUserId = table.Column<int>(type: "integer", nullable: false),
                    ChangedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_time_off_request_change", x => x.Id);
                    table.ForeignKey(
                        name: "FK_time_off_request_change_time_off_request_RequestId",
                        column: x => x.RequestId,
                        principalTable: "time_off_request",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_time_off_request_change_user_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_time_off_request_CompanyId_Number",
                table: "time_off_request",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_time_off_request_CompanyId_StatusId",
                table: "time_off_request",
                columns: new[] { "CompanyId", "StatusId" });

            migrationBuilder.CreateIndex(
                name: "IX_time_off_request_CompanyId_UserId_StartDate",
                table: "time_off_request",
                columns: new[] { "CompanyId", "UserId", "StartDate" });

            migrationBuilder.CreateIndex(
                name: "IX_time_off_request_DecidedByUserId",
                table: "time_off_request",
                column: "DecidedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_time_off_request_UserId",
                table: "time_off_request",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_time_off_request_change_ChangedByUserId",
                table: "time_off_request_change",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_time_off_request_change_RequestId",
                table: "time_off_request_change",
                column: "RequestId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
