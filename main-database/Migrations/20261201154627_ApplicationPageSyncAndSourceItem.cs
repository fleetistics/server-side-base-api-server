using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class ApplicationPageSyncAndSourceItem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SourceItemId",
                table: "application_menu_item",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_application_page_path",
                table: "application_page",
                columns: new[] { "ClientApplicationId", "Path" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_application_page_path",
                table: "application_page");

            migrationBuilder.DropColumn(
                name: "SourceItemId",
                table: "application_menu_item");
        }
    }
}
