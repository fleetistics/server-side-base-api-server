using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class _20261222151721 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "DescriptionOfChanges",
                table: "ai_design_update",
                newName: "SummaryOfChanges");

            migrationBuilder.RenameColumn(
                name: "BriefDescriptionOfChanges",
                table: "ai_design_update",
                newName: "ChangeLog");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "SummaryOfChanges",
                table: "ai_design_update",
                newName: "DescriptionOfChanges");

            migrationBuilder.RenameColumn(
                name: "ChangeLog",
                table: "ai_design_update",
                newName: "BriefDescriptionOfChanges");
        }
    }
}
