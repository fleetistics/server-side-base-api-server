-- Fills permission_role2application_page from role2menu_item, through the page each menu item opens (ApplicationPageId).
-- Migration AddPagePermissionsAndComponentPath runs this same statement when it creates the table, so this file is only for running it by hand.
--
-- One row per role, page and company; CompanyId is copied (null = the defaults). Menu items that open the same page are combined: a right
-- that any of them has, the page has. Rows of roles that no longer exist are left out.
-- Existing rows are left as they are. Do NOT run it again after rights were edited in the portal: a default right that was taken away
-- there has no row, so this would bring it back from the old table.

INSERT INTO permission_role2application_page ("PermissionRoleId", "ApplicationPageId", "CompanyId", "CanView", "CanEdit", "CanDelete", "CanCreate")
SELECT r."PermissionRoleId", i."ApplicationPageId", r."CompanyId",
       bool_or(COALESCE(r."CanView", false)), bool_or(COALESCE(r."CanEdit", false)),
       bool_or(COALESCE(r."CanDelete", false)), bool_or(COALESCE(r."CanCreate", false))
FROM role2menu_item r
JOIN application_menu_item i ON i."Id" = r."ApplicationMenuItemId"
JOIN application_page p ON p."Id" = i."ApplicationPageId"
JOIN permission_role pr ON pr."Id" = r."PermissionRoleId"
GROUP BY r."PermissionRoleId", i."ApplicationPageId", r."CompanyId"
ON CONFLICT DO NOTHING;

-- Check: pages per role.
-- SELECT r."Name", x."CompanyId", count(*) FROM permission_role2application_page x JOIN permission_role r ON r."Id" = x."PermissionRoleId" GROUP BY 1, 2 ORDER BY 1, 2;
