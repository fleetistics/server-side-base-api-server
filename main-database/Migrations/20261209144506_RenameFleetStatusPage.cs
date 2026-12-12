using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    // Data-only change: the Fleet menu item opens the new Fleet Status page. The stub page row (add-ons/fleet/index) is renamed
    // when it exists and the new path is free; menu items seeded without a page keep only their Path, so that moves too.
    // Safe to re-run.
    /// <inheritdoc />
    public partial class RenameFleetStatusPage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Client application 1 is the portal (MenuEditorService.PortalClientApplicationId). CodeClassName is what
            // ApplicationPageRules.ClassName gives for the new path.
            migrationBuilder.Sql(@"
UPDATE application_page
SET ""Path"" = 'fleet-management/status', ""CodeClassName"" = 'FleetManagementStatus', ""Title"" = 'Fleet Status'
WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'add-ons/fleet/index'
  AND NOT EXISTS (SELECT 1 FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'fleet-management/status');
UPDATE application_menu_item
SET ""Path"" = '/fleet-management/status'
WHERE ""Path"" = '/add-ons/fleet' AND ""ApplicationPageId"" IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
UPDATE application_page
SET ""Path"" = 'add-ons/fleet/index', ""CodeClassName"" = 'AddOnsFleet', ""Title"" = 'Fleet'
WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'fleet-management/status'
  AND NOT EXISTS (SELECT 1 FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'add-ons/fleet/index');
UPDATE application_menu_item
SET ""Path"" = '/add-ons/fleet'
WHERE ""Path"" = '/fleet-management/status' AND ""ApplicationPageId"" IS NULL;");
        }
    }
}
