using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class _20261224131503 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Not a rename of Ext_AiDesignScreenId: its values are not alias parameters. The old column stays in the database.
            migrationBuilder.AddColumn<string>(
                name: "AliasJsonParameters",
                table: "application_page",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AliasPageId",
                table: "application_page",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "DevKind",
                table: "application_page",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.AddColumn<short>(
                name: "StatusId",
                table: "application_page",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.CreateTable(
                name: "aid_component2application_page",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ApplicationPageId = table.Column<int>(type: "integer", nullable: false),
                    AidComponentId = table.Column<int>(type: "integer", nullable: false),
                    AidRouteItemId = table.Column<int>(type: "integer", nullable: true),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_aid_component2application_page", x => x.Id);
                    table.ForeignKey(
                        name: "FK_aid_component2application_page_aid_component_AidComponentId",
                        column: x => x.AidComponentId,
                        principalTable: "aid_component",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_aid_component2application_page_aid_route_item_AidRouteItemId",
                        column: x => x.AidRouteItemId,
                        principalTable: "aid_route_item",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_aid_component2application_page_application_page_Application~",
                        column: x => x.ApplicationPageId,
                        principalTable: "application_page",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "dev_work_item",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DevKind = table.Column<short>(type: "smallint", nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dev_work_item", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "dev_work_item2aid_component",
                columns: table => new
                {
                    DevWorkItemId = table.Column<int>(type: "integer", nullable: false),
                    AidComponentId = table.Column<int>(type: "integer", nullable: false),
                    RoleKind = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dev_work_item2aid_component", x => new { x.DevWorkItemId, x.AidComponentId });
                    table.ForeignKey(
                        name: "FK_dev_work_item2aid_component_aid_component_AidComponentId",
                        column: x => x.AidComponentId,
                        principalTable: "aid_component",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_dev_work_item2aid_component_dev_work_item_DevWorkItemId",
                        column: x => x.DevWorkItemId,
                        principalTable: "dev_work_item",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "dev_work_item2aid_route_item",
                columns: table => new
                {
                    DevWorkItemId = table.Column<int>(type: "integer", nullable: false),
                    AidRouteItemId = table.Column<int>(type: "integer", nullable: false),
                    RoleKind = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dev_work_item2aid_route_item", x => new { x.DevWorkItemId, x.AidRouteItemId });
                    table.ForeignKey(
                        name: "FK_dev_work_item2aid_route_item_aid_route_item_AidRouteItemId",
                        column: x => x.AidRouteItemId,
                        principalTable: "aid_route_item",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_dev_work_item2aid_route_item_dev_work_item_DevWorkItemId",
                        column: x => x.DevWorkItemId,
                        principalTable: "dev_work_item",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "dev_work_item2app_page",
                columns: table => new
                {
                    DevWorkItemId = table.Column<int>(type: "integer", nullable: false),
                    ApplicationPageId = table.Column<int>(type: "integer", nullable: false),
                    RoleKind = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dev_work_item2app_page", x => new { x.DevWorkItemId, x.ApplicationPageId });
                    table.ForeignKey(
                        name: "FK_dev_work_item2app_page_application_page_ApplicationPageId",
                        column: x => x.ApplicationPageId,
                        principalTable: "application_page",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_dev_work_item2app_page_dev_work_item_DevWorkItemId",
                        column: x => x.DevWorkItemId,
                        principalTable: "dev_work_item",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_application_page_AliasPageId",
                table: "application_page",
                column: "AliasPageId");

            migrationBuilder.CreateIndex(
                name: "IX_aid_component2application_page_AidComponentId",
                table: "aid_component2application_page",
                column: "AidComponentId");

            migrationBuilder.CreateIndex(
                name: "IX_aid_component2application_page_AidRouteItemId",
                table: "aid_component2application_page",
                column: "AidRouteItemId");

            migrationBuilder.CreateIndex(
                name: "IX_aid_component2application_page_ApplicationPageId",
                table: "aid_component2application_page",
                column: "ApplicationPageId");

            migrationBuilder.CreateIndex(
                name: "IX_dev_work_item2aid_component_AidComponentId",
                table: "dev_work_item2aid_component",
                column: "AidComponentId");

            migrationBuilder.CreateIndex(
                name: "IX_dev_work_item2aid_route_item_AidRouteItemId",
                table: "dev_work_item2aid_route_item",
                column: "AidRouteItemId");

            migrationBuilder.CreateIndex(
                name: "IX_dev_work_item2app_page_ApplicationPageId",
                table: "dev_work_item2app_page",
                column: "ApplicationPageId");

            migrationBuilder.AddForeignKey(
                name: "FK_application_page_application_page_AliasPageId",
                table: "application_page",
                column: "AliasPageId",
                principalTable: "application_page",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            // The AI sync account works with these tables. Skipped where the role does not exist, so the migration still applies there.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'ai-sync-user') THEN
                        GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE public.ai_design, public.ai_design_folder, public.ai_design_update, public.aid_component, public.aid_menu_item, public.aid_route_item, public.aid_component2application_page, public.application_page, public.dev_work_item, public.dev_work_item2app_page, public.dev_work_item2aid_component, public.dev_work_item2aid_route_item TO "ai-sync-user";
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_application_page_application_page_AliasPageId",
                table: "application_page");

            migrationBuilder.DropIndex(
                name: "IX_application_page_AliasPageId",
                table: "application_page");
        }
    }
}
