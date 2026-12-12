using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class CompanyMapContextIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_user_CompanyId",
                table: "user");

            migrationBuilder.CreateIndex(
                name: "IX_user_CompanyId_LatestUpdate",
                table: "user",
                columns: new[] { "CompanyId", "LatestUpdate" });

            migrationBuilder.CreateIndex(
                name: "IX_user_CompanyId_StatusId",
                table: "user",
                columns: new[] { "CompanyId", "StatusId" });

            migrationBuilder.CreateIndex(
                name: "IX_gps_device_map_state_LatestUpdate",
                table: "gps_device_map_state",
                column: "LatestUpdate");

            migrationBuilder.CreateIndex(
                name: "IX_gps_device_CompanyId_LatestUpdate",
                table: "gps_device",
                columns: new[] { "CompanyId", "LatestUpdate" });

            migrationBuilder.CreateIndex(
                name: "IX_gps_device_UserId",
                table: "gps_device",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_user_CompanyId_LatestUpdate",
                table: "user");

            migrationBuilder.DropIndex(
                name: "IX_user_CompanyId_StatusId",
                table: "user");

            migrationBuilder.DropIndex(
                name: "IX_gps_device_map_state_LatestUpdate",
                table: "gps_device_map_state");

            migrationBuilder.DropIndex(
                name: "IX_gps_device_CompanyId_LatestUpdate",
                table: "gps_device");

            migrationBuilder.DropIndex(
                name: "IX_gps_device_UserId",
                table: "gps_device");

            migrationBuilder.CreateIndex(
                name: "IX_user_CompanyId",
                table: "user",
                column: "CompanyId");
        }
    }
}
