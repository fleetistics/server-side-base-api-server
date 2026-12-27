using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddMediaViewerItem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "media_viewer_item",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WorkOrderPhotoId = table.Column<int>(type: "integer", nullable: true),
                    IncidentFileId = table.Column<int>(type: "integer", nullable: true),
                    IsFlagged = table.Column<bool>(type: "boolean", nullable: false),
                    IsLocked = table.Column<bool>(type: "boolean", nullable: false),
                    IsArchived = table.Column<bool>(type: "boolean", nullable: false),
                    ChangedByUserId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_media_viewer_item", x => x.Id);
                    table.CheckConstraint("CK_media_viewer_item_LockedArchived", "NOT (\"IsLocked\" AND \"IsArchived\")");
                    table.CheckConstraint("CK_media_viewer_item_Source", "num_nonnulls(\"WorkOrderPhotoId\", \"IncidentFileId\") = 1");
                    table.ForeignKey(
                        name: "FK_media_viewer_item_fleet_incident_file_IncidentFileId",
                        column: x => x.IncidentFileId,
                        principalTable: "fleet_incident_file",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_media_viewer_item_fleet_work_order_photo_WorkOrderPhotoId",
                        column: x => x.WorkOrderPhotoId,
                        principalTable: "fleet_work_order_photo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_media_viewer_item_user_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_media_viewer_item_ChangedByUserId",
                table: "media_viewer_item",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_media_viewer_item_IncidentFileId",
                table: "media_viewer_item",
                column: "IncidentFileId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_media_viewer_item_WorkOrderPhotoId",
                table: "media_viewer_item",
                column: "WorkOrderPhotoId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
