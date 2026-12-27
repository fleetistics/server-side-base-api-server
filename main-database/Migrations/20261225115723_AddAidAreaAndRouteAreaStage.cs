using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddAidAreaAndRouteAreaStage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<short>(
                name: "AiDesignAreaId",
                table: "aid_route_item",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "MigrationStage",
                table: "aid_route_item",
                type: "smallint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "aid_area",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_aid_area", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_aid_route_item_AiDesignAreaId",
                table: "aid_route_item",
                column: "AiDesignAreaId");

            migrationBuilder.AddForeignKey(
                name: "FK_aid_route_item_aid_area_AiDesignAreaId",
                table: "aid_route_item",
                column: "AiDesignAreaId",
                principalTable: "aid_area",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_aid_route_item_aid_area_AiDesignAreaId",
                table: "aid_route_item");

            migrationBuilder.DropIndex(
                name: "IX_aid_route_item_AiDesignAreaId",
                table: "aid_route_item");
        }
    }
}
