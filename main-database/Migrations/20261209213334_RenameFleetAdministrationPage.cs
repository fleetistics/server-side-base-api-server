using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    // Data-only change: Fleet > Administration opens the new asset registry page (fleet-management/administration). The page row (add-ons/fleet/administration)
    // is renamed when it exists and the new path is free; a menu item seeded without a page keeps only its Path, so that moves too. Safe to re-run.
    /// <inheritdoc />
    public partial class RenameFleetAdministrationPage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Client application 1 is the portal. CodeClassName is what ApplicationPageRules.ClassName gives for the new path.
            migrationBuilder.Sql(@"
UPDATE application_page
SET ""Path"" = 'fleet-management/administration', ""CodeClassName"" = 'FleetManagementAdministration', ""Title"" = 'Fleet Administration'
WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'add-ons/fleet/administration'
  AND NOT EXISTS (SELECT 1 FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'fleet-management/administration');
UPDATE application_menu_item
SET ""Path"" = '/fleet-management/administration'
WHERE ""Path"" = '/add-ons/fleet/administration' AND ""ApplicationPageId"" IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
UPDATE application_page
SET ""Path"" = 'add-ons/fleet/administration', ""CodeClassName"" = 'AddOnsFleetAdministration', ""Title"" = 'Administration'
WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'fleet-management/administration'
  AND NOT EXISTS (SELECT 1 FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'add-ons/fleet/administration');
UPDATE application_menu_item
SET ""Path"" = '/add-ons/fleet/administration'
WHERE ""Path"" = '/fleet-management/administration' AND ""ApplicationPageId"" IS NULL;");
        }
    }
}
