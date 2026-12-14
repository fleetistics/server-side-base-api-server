using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    // Data-only change: Fleet > Reports opens the new Fleet Reports page (fleet-management/reports). The page row (add-ons/fleet/reports)
    // is renamed when it exists and the new path is free; a menu item seeded without a page keeps only its Path, so that moves too. Safe to re-run.
    /// <inheritdoc />
    public partial class RenameFleetReportsPage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Client application 1 is the portal. CodeClassName is what ApplicationPageRules.ClassName gives for the new path.
            migrationBuilder.Sql(@"
UPDATE application_page
SET ""Path"" = 'fleet-management/reports', ""CodeClassName"" = 'FleetManagementReports', ""Title"" = 'Fleet Reports'
WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'add-ons/fleet/reports'
  AND NOT EXISTS (SELECT 1 FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'fleet-management/reports');
UPDATE application_menu_item
SET ""Path"" = '/fleet-management/reports'
WHERE ""Path"" = '/add-ons/fleet/reports' AND ""ApplicationPageId"" IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
UPDATE application_page
SET ""Path"" = 'add-ons/fleet/reports', ""CodeClassName"" = 'AddOnsFleetReports', ""Title"" = 'Reports'
WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'fleet-management/reports'
  AND NOT EXISTS (SELECT 1 FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'add-ons/fleet/reports');
UPDATE application_menu_item
SET ""Path"" = '/add-ons/fleet/reports'
WHERE ""Path"" = '/fleet-management/reports' AND ""ApplicationPageId"" IS NULL;");
        }
    }
}
