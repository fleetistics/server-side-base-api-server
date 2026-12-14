using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    // Changes the existing class UserSettings (new nullable CompanyId: a row with UserId null and CompanyId set is that company's default),
    // approved separately (step 4, Part A). Down deletes the company rows first: without CompanyId they would read as global defaults.
    /// <inheritdoc />
    public partial class UpdateUserSettingsAddCompanyId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "user_settings",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_settings_CompanyId",
                table: "user_settings",
                column: "CompanyId");

            migrationBuilder.AddForeignKey(
                name: "FK_user_settings_company_CompanyId",
                table: "user_settings",
                column: "CompanyId",
                principalTable: "company",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DELETE FROM user_settings WHERE ""CompanyId"" IS NOT NULL;");

            migrationBuilder.DropForeignKey(
                name: "FK_user_settings_company_CompanyId",
                table: "user_settings");

            migrationBuilder.DropIndex(
                name: "IX_user_settings_CompanyId",
                table: "user_settings");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "user_settings");
        }
    }
}
