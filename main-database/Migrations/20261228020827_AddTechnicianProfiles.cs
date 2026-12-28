using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddTechnicianProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fleet_technician_profile",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    EmployeeNumber = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    JobTitle = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RatingId = table.Column<short>(type: "smallint", nullable: true),
                    QualificationIds = table.Column<short[]>(type: "smallint[]", nullable: false),
                    Certifications = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Manager = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    HourlyRate = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    ClockStatusId = table.Column<short>(type: "smallint", nullable: true),
                    ClockStatusDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    TimeOffFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    TimeOffTo = table.Column<DateOnly>(type: "date", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_technician_profile", x => x.Id);
                    table.CheckConstraint("CK_fleet_technician_profile_clock", "\"ClockStatusId\" BETWEEN 1 AND 2");
                    table.CheckConstraint("CK_fleet_technician_profile_qualifications", "\"QualificationIds\" <@ ARRAY[1,2,3,4,5,6,7,8,9]::smallint[]");
                    table.CheckConstraint("CK_fleet_technician_profile_rate", "\"HourlyRate\" >= 0");
                    table.CheckConstraint("CK_fleet_technician_profile_rating", "\"RatingId\" BETWEEN 1 AND 3");
                    table.CheckConstraint("CK_fleet_technician_profile_time_off", "(\"TimeOffFrom\" IS NULL) = (\"TimeOffTo\" IS NULL) AND (\"TimeOffTo\" IS NULL OR \"TimeOffTo\" >= \"TimeOffFrom\")");
                    table.ForeignKey(
                        name: "FK_fleet_technician_profile_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_technician_profile_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_fleet_technician_profile_UserId",
                table: "fleet_technician_profile",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "UX_fleet_technician_profile_company_user",
                table: "fleet_technician_profile",
                columns: new[] { "CompanyId", "UserId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
