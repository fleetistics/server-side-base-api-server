using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    // Data-only change: the four company-admin pages of Admin (Communication, Canned Messages, Links, KPI Standards) move to the CompanyManagement area (company-management/...).
    // Each page row is renamed when it exists and the new path is free; a menu item seeded without a page keeps only its Path, so that moves too. Safe to re-run.
    /// <inheritdoc />
    public partial class RenameCompanyAdminPages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Client application 1 is the portal. CodeClassName is what ApplicationPageRules.ClassName gives for the new path.
            migrationBuilder.Sql(@"
UPDATE application_page AS p
SET ""Path"" = v.new_path, ""CodeClassName"" = v.class_name, ""Title"" = v.title
FROM (VALUES
  ('admin/communication',  'company-management/communication',  'CompanyManagementCommunication',  'Communication'),
  ('admin/canned-messages', 'company-management/canned-messages', 'CompanyManagementCannedMessages', 'Canned Messages'),
  ('admin/links',          'company-management/links',          'CompanyManagementLinks',          'Links'),
  ('admin/kpi-standards',  'company-management/kpi-standards',  'CompanyManagementKpiStandards',   'KPI Standards')
) AS v(old_path, new_path, class_name, title)
WHERE p.""ClientApplicationId"" = 1 AND p.""Path"" = v.old_path
  AND NOT EXISTS (SELECT 1 FROM application_page x WHERE x.""ClientApplicationId"" = 1 AND x.""Path"" = v.new_path);
UPDATE application_menu_item AS m
SET ""Path"" = v.new_path
FROM (VALUES
  ('/admin/communication',  '/company-management/communication'),
  ('/admin/canned-messages', '/company-management/canned-messages'),
  ('/admin/links',          '/company-management/links'),
  ('/admin/kpi-standards',  '/company-management/kpi-standards')
) AS v(old_path, new_path)
WHERE m.""Path"" = v.old_path AND m.""ApplicationPageId"" IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The titles and class names are what ApplicationPageRules derives for the old paths (the stub pages).
            migrationBuilder.Sql(@"
UPDATE application_page AS p
SET ""Path"" = v.old_path, ""CodeClassName"" = v.class_name, ""Title"" = v.title
FROM (VALUES
  ('admin/communication',  'company-management/communication',  'AdminCommunication',  'Communication'),
  ('admin/canned-messages', 'company-management/canned-messages', 'AdminCannedMessages', 'Canned Messages'),
  ('admin/links',          'company-management/links',          'AdminLinks',          'Links'),
  ('admin/kpi-standards',  'company-management/kpi-standards',  'AdminKpiStandards',   'Kpi Standards')
) AS v(old_path, new_path, class_name, title)
WHERE p.""ClientApplicationId"" = 1 AND p.""Path"" = v.new_path
  AND NOT EXISTS (SELECT 1 FROM application_page x WHERE x.""ClientApplicationId"" = 1 AND x.""Path"" = v.old_path);
UPDATE application_menu_item AS m
SET ""Path"" = v.old_path
FROM (VALUES
  ('/admin/communication',  '/company-management/communication'),
  ('/admin/canned-messages', '/company-management/canned-messages'),
  ('/admin/links',          '/company-management/links'),
  ('/admin/kpi-standards',  '/company-management/kpi-standards')
) AS v(old_path, new_path)
WHERE m.""Path"" = v.new_path AND m.""ApplicationPageId"" IS NULL;");
        }
    }
}
