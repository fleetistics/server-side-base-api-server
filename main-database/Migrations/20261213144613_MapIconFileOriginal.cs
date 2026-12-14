using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class MapIconFileOriginal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LibraryFileKey",
                table: "map_icon_file",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LibraryOriginalFileName",
                table: "map_icon_file",
                type: "character varying(260)",
                maxLength: 260,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LibraryPreviewKey",
                table: "map_icon_file",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            // Files that were never replaced (Version 1) are still the library's own, so that is what "reset to library" goes back to. A file replaced before
            // this migration (Version above 1) has no known original and stays unresettable until a pack import brings the library's file in again.
            migrationBuilder.Sql(
                "UPDATE map_icon_file SET \"LibraryFileKey\" = \"FileKey\", \"LibraryPreviewKey\" = \"PreviewKey\", \"LibraryOriginalFileName\" = \"OriginalFileName\" WHERE \"Version\" = 1;");

            migrationBuilder.InsertData(
                table: "map_icon_change_action",
                columns: new[] { "Id", "Name" },
                values: new object[] { (short)11, "Files reset to library" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "map_icon_change_action",
                keyColumn: "Id",
                keyValue: (short)11);
        }
    }
}
