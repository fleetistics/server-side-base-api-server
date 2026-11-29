using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class _20261126173646 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // text -> timestamptz has no implicit cast in Postgres, so convert explicitly (blank text becomes NULL).
            migrationBuilder.Sql(
                @"ALTER TABLE mission_details ALTER COLUMN ""LastSeenDate"" TYPE timestamp with time zone USING NULLIF(""LastSeenDate"", '')::timestamp with time zone;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "LastSeenDate",
                table: "mission_details",
                type: "text",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "timestamp with time zone",
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastSeenTime",
                table: "mission_details",
                type: "text",
                nullable: true);
        }
    }
}
