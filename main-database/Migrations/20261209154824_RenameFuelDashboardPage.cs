using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    // Data-only change: the Fuel menu item and its Dashboard child open the new Fuel page (fleet-management/fuel). The stub page row
    // (add-ons/fuel/dashboard) is renamed when it exists and the new path is free; menu items seeded without a page keep only their Path,
    // so that moves too. The Fuel group item points at the registry row of the old stub parent page (add-ons/fuel/index), which is deleted
    // from the portal: it is repointed to the new page. Safe to re-run.
    /// <inheritdoc />
    public partial class RenameFuelDashboardPage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Client application 1 is the portal (MenuEditorService.PortalClientApplicationId). CodeClassName is what
            // ApplicationPageRules.ClassName gives for the new path.
            migrationBuilder.Sql(@"
UPDATE application_page
SET ""Path"" = 'fleet-management/fuel', ""CodeClassName"" = 'FleetManagementFuel', ""Title"" = 'Fuel'
WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'add-ons/fuel/dashboard'
  AND NOT EXISTS (SELECT 1 FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'fleet-management/fuel');
UPDATE application_menu_item
SET ""Path"" = '/fleet-management/fuel'
WHERE ""Path"" IN ('/add-ons/fuel', '/add-ons/fuel/dashboard') AND ""ApplicationPageId"" IS NULL;
UPDATE application_menu_item
SET ""ApplicationPageId"" = (SELECT ""Id"" FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'fleet-management/fuel')
WHERE ""ApplicationPageId"" = (SELECT ""Id"" FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'add-ons/fuel/index')
  AND EXISTS (SELECT 1 FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'fleet-management/fuel');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Both menu items point at the same path after Up, so they are told apart by identity (a company that renamed the title
            // keeps the new path, which is harmless): first the Dashboard items (title Dashboard whose parent is a Fuel item still on the
            // new path), then what is left on the new path with the title Fuel. The order matters: step 2 would otherwise restore the parent first.
            migrationBuilder.Sql(@"
UPDATE application_page
SET ""Path"" = 'add-ons/fuel/dashboard', ""CodeClassName"" = 'AddOnsFuelDashboard', ""Title"" = 'Dashboard'
WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'fleet-management/fuel'
  AND NOT EXISTS (SELECT 1 FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'add-ons/fuel/dashboard');
UPDATE application_menu_item
SET ""ApplicationPageId"" = (SELECT ""Id"" FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'add-ons/fuel/index')
WHERE ""Title"" = 'Fuel' AND ""ApplicationPageId"" = (SELECT ""Id"" FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'add-ons/fuel/dashboard')
  AND EXISTS (SELECT 1 FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'add-ons/fuel/index');
UPDATE application_menu_item AS c
SET ""Path"" = '/add-ons/fuel/dashboard'
WHERE c.""Path"" = '/fleet-management/fuel' AND c.""ApplicationPageId"" IS NULL AND c.""Title"" = 'Dashboard'
  AND EXISTS (SELECT 1 FROM application_menu_item AS p WHERE p.""Id"" = c.""ParentId"" AND p.""Title"" = 'Fuel' AND p.""Path"" = '/fleet-management/fuel');
UPDATE application_menu_item
SET ""Path"" = '/add-ons/fuel'
WHERE ""Path"" = '/fleet-management/fuel' AND ""ApplicationPageId"" IS NULL AND ""Title"" = 'Fuel';");
        }
    }
}
