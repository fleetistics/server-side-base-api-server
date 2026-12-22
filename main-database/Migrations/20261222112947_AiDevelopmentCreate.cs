using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AiDevelopmentCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_design",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Ext_AiDesignId = table.Column<string>(type: "text", nullable: false),
                    ApplicationMenuId = table.Column<int>(type: "integer", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_design", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ai_design_application_menu_ApplicationMenuId",
                        column: x => x.ApplicationMenuId,
                        principalTable: "application_menu",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ai_design_folder",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "text", nullable: false),
                    AiDesignId = table.Column<int>(type: "integer", nullable: false),
                    IsDefault = table.Column<short>(type: "smallint", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_design_folder", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ai_design_folder_ai_design_AiDesignId",
                        column: x => x.AiDesignId,
                        principalTable: "ai_design",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ai_design_update",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AiDesignId = table.Column<int>(type: "integer", nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    LastDesignChangeLabel = table.Column<string>(type: "text", nullable: false),
                    LastDesignChangeHash = table.Column<string>(type: "text", nullable: false),
                    BriefDescriptionOfChanges = table.Column<string>(type: "text", nullable: false),
                    DescriptionOfChanges = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_design_update", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ai_design_update_ai_design_AiDesignId",
                        column: x => x.AiDesignId,
                        principalTable: "ai_design",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "aid_component",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ComponentName = table.Column<string>(type: "text", nullable: false),
                    AiDesignId = table.Column<int>(type: "integer", nullable: false),
                    AiDesignUpdateId = table.Column<int>(type: "integer", nullable: false),
                    UpdateKind = table.Column<short>(type: "smallint", nullable: false),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_aid_component", x => x.Id);
                    table.ForeignKey(
                        name: "FK_aid_component_ai_design_AiDesignId",
                        column: x => x.AiDesignId,
                        principalTable: "ai_design",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_aid_component_ai_design_update_AiDesignUpdateId",
                        column: x => x.AiDesignUpdateId,
                        principalTable: "ai_design_update",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "aid_menu_item",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RouteKey = table.Column<string>(type: "text", nullable: false),
                    Label = table.Column<string>(type: "text", nullable: false),
                    Icon = table.Column<string>(type: "text", nullable: true),
                    ParentId = table.Column<int>(type: "integer", nullable: true),
                    AiDesignId = table.Column<int>(type: "integer", nullable: false),
                    ApplicationMenuItemId = table.Column<int>(type: "integer", nullable: true),
                    AiDesignUpdateId = table.Column<int>(type: "integer", nullable: false),
                    UpdateKind = table.Column<short>(type: "smallint", nullable: false),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_aid_menu_item", x => x.Id);
                    table.ForeignKey(
                        name: "FK_aid_menu_item_ai_design_AiDesignId",
                        column: x => x.AiDesignId,
                        principalTable: "ai_design",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_aid_menu_item_ai_design_update_AiDesignUpdateId",
                        column: x => x.AiDesignUpdateId,
                        principalTable: "ai_design_update",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_aid_menu_item_application_menu_item_ApplicationMenuItemId",
                        column: x => x.ApplicationMenuItemId,
                        principalTable: "application_menu_item",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "aid_route_item",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RouteKey = table.Column<string>(type: "text", nullable: false),
                    ComponentName = table.Column<string>(type: "text", nullable: false),
                    RouteJsonParameters = table.Column<string>(type: "text", nullable: true),
                    AiDesignId = table.Column<int>(type: "integer", nullable: false),
                    AiDesignUpdateId = table.Column<int>(type: "integer", nullable: false),
                    UpdateKind = table.Column<short>(type: "smallint", nullable: false),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_aid_route_item", x => x.Id);
                    table.ForeignKey(
                        name: "FK_aid_route_item_ai_design_AiDesignId",
                        column: x => x.AiDesignId,
                        principalTable: "ai_design",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_aid_route_item_ai_design_update_AiDesignUpdateId",
                        column: x => x.AiDesignUpdateId,
                        principalTable: "ai_design_update",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ai_design_ApplicationMenuId",
                table: "ai_design",
                column: "ApplicationMenuId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_design_folder_AiDesignId",
                table: "ai_design_folder",
                column: "AiDesignId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_design_update_AiDesignId",
                table: "ai_design_update",
                column: "AiDesignId");

            migrationBuilder.CreateIndex(
                name: "IX_aid_component_AiDesignId",
                table: "aid_component",
                column: "AiDesignId");

            migrationBuilder.CreateIndex(
                name: "IX_aid_component_AiDesignUpdateId",
                table: "aid_component",
                column: "AiDesignUpdateId");

            migrationBuilder.CreateIndex(
                name: "IX_aid_menu_item_AiDesignId",
                table: "aid_menu_item",
                column: "AiDesignId");

            migrationBuilder.CreateIndex(
                name: "IX_aid_menu_item_AiDesignUpdateId",
                table: "aid_menu_item",
                column: "AiDesignUpdateId");

            migrationBuilder.CreateIndex(
                name: "IX_aid_menu_item_ApplicationMenuItemId",
                table: "aid_menu_item",
                column: "ApplicationMenuItemId");

            migrationBuilder.CreateIndex(
                name: "IX_aid_route_item_AiDesignId",
                table: "aid_route_item",
                column: "AiDesignId");

            migrationBuilder.CreateIndex(
                name: "IX_aid_route_item_AiDesignUpdateId",
                table: "aid_route_item",
                column: "AiDesignUpdateId");

            // The AI sync account writes these tables. Skipped where the role does not exist, so the migration still applies there.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'ai-sync-user') THEN
                        GRANT INSERT, UPDATE, DELETE ON TABLE public.ai_design, public.ai_design_folder, public.ai_design_update, public.aid_component, public.aid_menu_item, public.aid_route_item TO "ai-sync-user";
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "aid_component");

            migrationBuilder.DropTable(
                name: "aid_menu_item");

            migrationBuilder.DropTable(
                name: "aid_route_item");

            migrationBuilder.DropTable(
                name: "ai_design_folder");

            migrationBuilder.DropTable(
                name: "ai_design_update");

            migrationBuilder.DropTable(
                name: "ai_design");
        }
    }
}
