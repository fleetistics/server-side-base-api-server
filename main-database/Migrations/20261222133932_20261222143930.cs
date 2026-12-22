using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class _20261222143930 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ai_design_application_menu_ApplicationMenuId",
                table: "ai_design");

            migrationBuilder.DropIndex(
                name: "IX_ai_design_ApplicationMenuId",
                table: "ai_design");

            migrationBuilder.DropColumn(
                name: "ApplicationMenuId",
                table: "ai_design");

            migrationBuilder.RenameColumn(
                name: "Ext_AiDesignId",
                table: "ai_design",
                newName: "DesignKey");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "DesignKey",
                table: "ai_design",
                newName: "Ext_AiDesignId");

            migrationBuilder.AddColumn<int>(
                name: "ApplicationMenuId",
                table: "ai_design",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ai_design_ApplicationMenuId",
                table: "ai_design",
                column: "ApplicationMenuId");

            migrationBuilder.AddForeignKey(
                name: "FK_ai_design_application_menu_ApplicationMenuId",
                table: "ai_design",
                column: "ApplicationMenuId",
                principalTable: "application_menu",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
