using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    // Data-only change (step 5): the page Organization (org-structure/organization) for the portal, its item in the standard menu under Admin
    // (after Billing, before Configuration) and the default rights of the system role Administrator. Everything is found by stable values (menu kind,
    // titles, path, role name), not by ids. Safe to re-run. A company's own menu copy is not changed: the company adds the item in the Menu Editor.
    // A fresh database has no menu items yet when this runs: insert-menu-items.sql seeds the item there.
    /// <inheritdoc />
    public partial class AddOrganizationPage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Client application 1 is the portal. CodeClassName is what ApplicationPageRules.ClassName gives for the path; CodeSyncState 1 is PageSyncState.Present.
            migrationBuilder.Sql(@"
INSERT INTO application_page (""ClientApplicationId"", ""Path"", ""CodeClassName"", ""CodeSyncState"", ""Title"")
SELECT 1, 'org-structure/organization', 'OrgStructureOrganization', 1, 'Organization'
WHERE NOT EXISTS (SELECT 1 FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'org-structure/organization');");

            migrationBuilder.Sql(@"
DO $$
DECLARE
    v_menu integer;
    v_admin integer;
    v_page integer;
    v_item integer;
    v_pos smallint;
BEGIN
    SELECT ""Id"" INTO v_page FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'org-structure/organization';
    -- the standard menu: EMenuKind.AppMenu (1), no owner company
    SELECT ""Id"" INTO v_menu FROM application_menu WHERE ""MenuKind"" = 1 AND ""OwnerCompanyId"" IS NULL ORDER BY ""Id"" LIMIT 1;
    SELECT ""Id"" INTO v_admin FROM application_menu_item WHERE ""MenuId"" = v_menu AND ""ParentId"" IS NULL AND ""Title"" = 'Admin' ORDER BY ""Id"" LIMIT 1;
    IF v_menu IS NULL OR v_admin IS NULL THEN
        RETURN;
    END IF;

    SELECT ""Id"" INTO v_item FROM application_menu_item WHERE ""MenuId"" = v_menu AND ""ApplicationPageId"" = v_page ORDER BY ""Id"" LIMIT 1;
    IF v_item IS NULL THEN
        -- Take Configuration's place (after Billing); Configuration and the items after it move down by one. Without Configuration: last.
        SELECT COALESCE(
            (SELECT ""OrderBy"" FROM application_menu_item WHERE ""ParentId"" = v_admin AND ""Title"" = 'Configuration' ORDER BY ""Id"" LIMIT 1),
            (SELECT COALESCE(MAX(""OrderBy""), 0) + 1 FROM application_menu_item WHERE ""ParentId"" = v_admin)) INTO v_pos;
        UPDATE application_menu_item SET ""OrderBy"" = ""OrderBy"" + 1 WHERE ""ParentId"" = v_admin AND ""OrderBy"" >= v_pos;
        INSERT INTO application_menu_item (""MenuId"", ""Title"", ""Icon"", ""ParentId"", ""OrderBy"", ""ApplicationPageId"")
        VALUES (v_menu, 'Organization', 'Building', v_admin, v_pos, v_page)
        RETURNING ""Id"" INTO v_item;
    END IF;

    -- Default rights (CompanyId null) of the system role Administrator, as insert-role-menu-permissions.sql gives for every item.
    INSERT INTO role2menu_item (""PermissionRoleId"", ""ApplicationMenuItemId"", ""CompanyId"", ""CanView"", ""CanEdit"", ""CanDelete"", ""CanCreate"")
    SELECT r.""Id"", v_item, NULL, true, true, true, true
    FROM permission_role r
    WHERE r.""CompanyId"" IS NULL AND r.""Name"" = 'Administrator'
    ON CONFLICT (""PermissionRoleId"", ""ApplicationMenuItemId"") WHERE ""CompanyId"" IS NULL DO NOTHING;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Removes the rights, the item of the standard menu (its siblings move up again) and the page row (kept when a company's menu copy still points at it).
            migrationBuilder.Sql(@"
DO $$
DECLARE
    v_page integer;
    v_item integer;
    v_parent integer;
    v_ord smallint;
BEGIN
    SELECT ""Id"" INTO v_page FROM application_page WHERE ""ClientApplicationId"" = 1 AND ""Path"" = 'org-structure/organization';
    IF v_page IS NULL THEN
        RETURN;
    END IF;

    FOR v_item, v_parent, v_ord IN
        SELECT i.""Id"", i.""ParentId"", i.""OrderBy""
        FROM application_menu_item i JOIN application_menu m ON m.""Id"" = i.""MenuId""
        WHERE i.""ApplicationPageId"" = v_page AND m.""MenuKind"" = 1 AND m.""OwnerCompanyId"" IS NULL
    LOOP
        DELETE FROM role2menu_item WHERE ""ApplicationMenuItemId"" = v_item;
        DELETE FROM application_menu_item WHERE ""Id"" = v_item;
        UPDATE application_menu_item SET ""OrderBy"" = ""OrderBy"" - 1 WHERE ""ParentId"" = v_parent AND ""OrderBy"" > v_ord;
    END LOOP;

    DELETE FROM application_page WHERE ""Id"" = v_page AND NOT EXISTS (SELECT 1 FROM application_menu_item WHERE ""ApplicationPageId"" = v_page);
END $$;");
        }
    }
}
