using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class _20261126171603 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Age",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastLocation",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastSeenDate",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastSeenTime",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LicensePlate",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Race",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RaidAddress",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RallyPoint",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Sex",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SpecialInstructions",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubjectName",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TeamLeadEmail",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TeamLeadName",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TeamLeadNotes",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TeamLeadPhone",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UniqueFeatures",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VehicleDescription",
                table: "mission_details",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Weapons",
                table: "mission_details",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
