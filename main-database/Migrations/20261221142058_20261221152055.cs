using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class _20261221152055 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<short>(
                name: "AiDesignSyncStatus",
                table: "application_menu_item",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Ext_AiDesignMenuItemId",
                table: "application_menu_item",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
