using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    // Approved change to existing classes: CompanyId becomes required (int, NOT NULL) with a Restrict FK to company on
    // user, user_session, gps_device, gps_device_map_state, mobile_gps_device_track_point and mission (whose FK was Cascade).
    // A user or draft mission with no other company uses CompanyConsts.PublicCompanyId (1).
    // Touches a shared project: UserSession lives in exs.modelCommons (server-side-commons).
    //
    // Run only after, by hand: company 1 exists (KindId 4); user_session, gps_device_map_state and
    // mobile_gps_device_track_point are emptied; user, gps_device and mission hold no null or orphaned CompanyId.
    // No default value is set, so a NULL left behind fails the migration instead of turning into a bogus company.
    // Track points whose CompanyId names no company are deleted here, before their FK is added.
    /// <inheritdoc />
    public partial class _20261205134538 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_mission_company_CompanyId",
                table: "mission");

            migrationBuilder.AlterColumn<int>(
                name: "CompanyId",
                table: "user_session",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "CompanyId",
                table: "user",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "CompanyId",
                table: "mobile_gps_device_track_point",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "CompanyId",
                table: "mission",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "CompanyId",
                table: "gps_device_map_state",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "CompanyId",
                table: "gps_device",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_session_CompanyId",
                table: "user_session",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_user_CompanyId",
                table: "user",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_mobile_gps_device_track_point_CompanyId",
                table: "mobile_gps_device_track_point",
                column: "CompanyId");

            migrationBuilder.AddForeignKey(
                name: "FK_gps_device_company_CompanyId",
                table: "gps_device",
                column: "CompanyId",
                principalTable: "company",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_gps_device_map_state_company_CompanyId",
                table: "gps_device_map_state",
                column: "CompanyId",
                principalTable: "company",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_mission_company_CompanyId",
                table: "mission",
                column: "CompanyId",
                principalTable: "company",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Track points are history that can be lost: rows that name no company are deleted instead of failing the FK.
            migrationBuilder.Sql("""
                DELETE FROM mobile_gps_device_track_point t
                WHERE NOT EXISTS (SELECT 1 FROM company c WHERE c."Id" = t."CompanyId");
                """);

            migrationBuilder.AddForeignKey(
                name: "FK_mobile_gps_device_track_point_company_CompanyId",
                table: "mobile_gps_device_track_point",
                column: "CompanyId",
                principalTable: "company",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_user_company_CompanyId",
                table: "user",
                column: "CompanyId",
                principalTable: "company",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_user_session_company_CompanyId",
                table: "user_session",
                column: "CompanyId",
                principalTable: "company",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_gps_device_company_CompanyId",
                table: "gps_device");

            migrationBuilder.DropForeignKey(
                name: "FK_gps_device_map_state_company_CompanyId",
                table: "gps_device_map_state");

            migrationBuilder.DropForeignKey(
                name: "FK_mission_company_CompanyId",
                table: "mission");

            migrationBuilder.DropForeignKey(
                name: "FK_mobile_gps_device_track_point_company_CompanyId",
                table: "mobile_gps_device_track_point");

            migrationBuilder.DropForeignKey(
                name: "FK_user_company_CompanyId",
                table: "user");

            migrationBuilder.DropForeignKey(
                name: "FK_user_session_company_CompanyId",
                table: "user_session");

            migrationBuilder.DropIndex(
                name: "IX_user_session_CompanyId",
                table: "user_session");

            migrationBuilder.DropIndex(
                name: "IX_user_CompanyId",
                table: "user");

            migrationBuilder.DropIndex(
                name: "IX_mobile_gps_device_track_point_CompanyId",
                table: "mobile_gps_device_track_point");

            migrationBuilder.AlterColumn<int>(
                name: "CompanyId",
                table: "user_session",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<int>(
                name: "CompanyId",
                table: "user",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<int>(
                name: "CompanyId",
                table: "mobile_gps_device_track_point",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<int>(
                name: "CompanyId",
                table: "mission",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<int>(
                name: "CompanyId",
                table: "gps_device_map_state",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<int>(
                name: "CompanyId",
                table: "gps_device",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddForeignKey(
                name: "FK_mission_company_CompanyId",
                table: "mission",
                column: "CompanyId",
                principalTable: "company",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
