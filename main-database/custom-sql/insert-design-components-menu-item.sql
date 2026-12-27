-- Adds the branch "Development > Migration > Design Components" to menu 1 ("Main"):
--   1. the page row   application_page  'portal-admin/developer/design-components'   (the portal file src/pages/portal-admin/developer/design-components.tsx)
--   2. the groups     application_menu_item "Development" (top level, last) and "Migration" under it, without page or path
--   3. the menu item  "Design Components" under "Migration"
--   4. the default grant for the system role Administrator (CompanyId NULL) on that item only: view, edit, create and delete.
--      The two groups get no grant: they show only to someone who can see the page.
--
-- Safe to run twice. The menu item decides whether this is a first run: when menu 1 already has an item with this page, under any
-- parent, nothing else is changed (no group, no page level, no grant). So a branch that was moved or renamed in the menu editor stays
-- as it is, and a right taken away in the portal (which deletes the default grant row) is not given back.
-- Runs in one transaction (a single DO block); stops with an error when menu 1 or the role Administrator is missing.
--
-- Note:
--   * A company that has its own copy of the menu (application_menu.OwnerCompanyId) does not get the branch until its menu is reset.
--   * A company that has its own rights for the Administrator role does not see the item until it grants it.
--   * The page level (1 = site owner) closes the page for companies that are not site owners. The API
--     (GET /api/admin/design-components) stays open to any signed-in user.
-- Icons 'Code', 'Folder' and 'FileText' are names the portal already maps (components/fromDesign/portal/nav-icons.ts).

DO $$
DECLARE
	v_menu_id constant integer := 1;
	v_page_path constant text := 'portal-admin/developer/design-components';
	v_page_id integer;
	v_role_id integer;
	v_development_id integer;
	v_migration_id integer;
	v_item_id integer;
	v_order smallint;
BEGIN
	IF NOT EXISTS (SELECT 1 FROM application_menu WHERE "Id" = v_menu_id) THEN
		RAISE EXCEPTION 'application_menu % does not exist', v_menu_id;
	END IF;
	SELECT "Id" INTO v_role_id FROM permission_role WHERE "Name" = 'Administrator' AND "CompanyId" IS NULL;
	IF v_role_id IS NULL THEN
		RAISE EXCEPTION 'the role Administrator does not exist: run insert-permission-roles.sql first';
	END IF;

	-- The page (ClientApplicationId 1 = the portal; CodeSyncState 1 = present in the code; StatusId and DevKind 0 as Sync pages stores them).
	INSERT INTO application_page ("Path", "ClientApplicationId", "CodeClassName", "Title", "CodeSyncState", "IsNotForMenu", "CompanyPermissionLevelId", "StatusId", "DevKind")
	VALUES (v_page_path, 1, 'PortalAdminDeveloperDesignComponents', 'Design Components', 1, false, 1, 0, 0)
	ON CONFLICT ("ClientApplicationId", "Path") DO NOTHING;
	SELECT "Id" INTO v_page_id FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = v_page_path;

	SELECT "Id" INTO v_item_id FROM application_menu_item WHERE "MenuId" = v_menu_id AND "ApplicationPageId" = v_page_id ORDER BY "Id" LIMIT 1;
	IF v_item_id IS NOT NULL THEN
		RAISE NOTICE 'menu item % already opens the page, nothing changed', v_item_id;
		RETURN;
	END IF;

	-- "Development": the existing top-level group, or a new one after the last top-level item (without an order when one has none, since those sort last).
	SELECT "Id" INTO v_development_id FROM application_menu_item
	WHERE "MenuId" = v_menu_id AND "ParentId" IS NULL AND "Title" = 'Development' AND "ApplicationPageId" IS NULL AND COALESCE("Path", '') = ''
	ORDER BY "Id" LIMIT 1;
	IF v_development_id IS NULL THEN
		SELECT CASE WHEN count(*) > count("OrderBy") THEN NULL ELSE COALESCE(max("OrderBy"), 0) + 1 END INTO v_order
		FROM application_menu_item WHERE "MenuId" = v_menu_id AND "ParentId" IS NULL;
		INSERT INTO application_menu_item ("MenuId", "Title", "Icon", "ParentId", "OrderBy")
		VALUES (v_menu_id, 'Development', 'Code', NULL, v_order)
		RETURNING "Id" INTO v_development_id;
		RAISE NOTICE 'inserted group "Development" %', v_development_id;
	END IF;

	SELECT "Id" INTO v_migration_id FROM application_menu_item
	WHERE "MenuId" = v_menu_id AND "ParentId" = v_development_id AND "Title" = 'Migration' AND "ApplicationPageId" IS NULL AND COALESCE("Path", '') = ''
	ORDER BY "Id" LIMIT 1;
	IF v_migration_id IS NULL THEN
		SELECT COALESCE(max("OrderBy"), 0) + 1 INTO v_order FROM application_menu_item WHERE "MenuId" = v_menu_id AND "ParentId" = v_development_id;
		INSERT INTO application_menu_item ("MenuId", "Title", "Icon", "ParentId", "OrderBy")
		VALUES (v_menu_id, 'Migration', 'Folder', v_development_id, v_order)
		RETURNING "Id" INTO v_migration_id;
		RAISE NOTICE 'inserted group "Migration" %', v_migration_id;
	END IF;

	SELECT COALESCE(max("OrderBy"), 0) + 1 INTO v_order FROM application_menu_item WHERE "MenuId" = v_menu_id AND "ParentId" = v_migration_id;
	INSERT INTO application_menu_item ("MenuId", "Title", "Icon", "ParentId", "OrderBy", "ApplicationPageId")
	VALUES (v_menu_id, 'Design Components', 'FileText', v_migration_id, v_order, v_page_id)
	RETURNING "Id" INTO v_item_id;
	RAISE NOTICE 'inserted menu item "Design Components" % (page %)', v_item_id, v_page_id;

	-- A page row made by Sync pages before this script has no level yet; a level someone chose stays.
	UPDATE application_page SET "CompanyPermissionLevelId" = 1 WHERE "Id" = v_page_id AND "CompanyPermissionLevelId" IS NULL;

	INSERT INTO role2menu_item ("PermissionRoleId", "ApplicationMenuItemId", "CompanyId", "CanView", "CanEdit", "CanDelete", "CanCreate")
	VALUES (v_role_id, v_item_id, NULL, true, true, true, true)
	ON CONFLICT ("PermissionRoleId", "ApplicationMenuItemId") WHERE "CompanyId" IS NULL DO NOTHING;
END $$;

-- Check:
-- SELECT i."Id", i."Title", i."Icon", i."ParentId", i."OrderBy", p."Path", p."CompanyPermissionLevelId", x."PermissionRoleId", x."CanView"
-- FROM application_menu_item i LEFT JOIN application_page p ON p."Id" = i."ApplicationPageId" LEFT JOIN role2menu_item x ON x."ApplicationMenuItemId" = i."Id" AND x."CompanyId" IS NULL
-- WHERE i."MenuId" = 1 AND (i."Title" IN ('Development', 'Migration', 'Design Components'));
