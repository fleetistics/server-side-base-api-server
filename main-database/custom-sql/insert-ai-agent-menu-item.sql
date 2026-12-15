-- Adds the screen "Add-ons > AI Agent" (the AI Agent: questions about the company's fleet, fuel and team, free monthly credits, skills) to menu 1 ("Main"):
--   1. the page row   application_page  'add-ons/ai-agent'   (the portal file src/pages/add-ons/ai-agent.tsx)
--   2. the menu item  application_menu_item, last child of "Add-ons" (menu 1; no company has its own copy of the menu yet), icon 'Sparkles'
--   3. the default grant for the system role Administrator (CompanyId NULL): view, edit, create and delete.
-- Administrator only, by decision. The server lets every member of the company ask, but only the company's Administrator edit skills
-- and the fuel price. Other roles get nothing from this script; give them the item on Portal Admin > Roles if it should be wider.
-- The AI Agent is on for every company for now. When company add-ons exist, the item will be hidden for a company that has not got it.
--
-- Safe to run twice: each step does nothing when its row exists, and a grant that was changed in the portal is left as it is.
-- Runs in one transaction (a single DO block); stops with an error when menu 1, "Add-ons" or the role Administrator is missing.
-- A company that has saved its own copy of the menu (application_menu.OwnerCompanyId) does not get the item until its menu is reset.
-- The page row is also what Portal Admin > Developer > Pages > Sync would create; running that sync instead of step 1 gives the same row.
-- Icon 'Sparkles' is a name the portal maps (components/fromDesign/portal/nav-icons.ts).

DO $$
DECLARE
	v_menu_id constant integer := 1;
	v_page_path constant text := 'add-ons/ai-agent';
	v_parent_id integer;
	v_page_id integer;
	v_item_id integer;
	v_role_id integer;
	v_order smallint;
BEGIN
	IF NOT EXISTS (SELECT 1 FROM application_menu WHERE "Id" = v_menu_id) THEN
		RAISE EXCEPTION 'application_menu % does not exist', v_menu_id;
	END IF;
	SELECT "Id" INTO v_parent_id FROM application_menu_item WHERE "MenuId" = v_menu_id AND "ParentId" IS NULL AND "Title" = 'Add-ons';
	IF v_parent_id IS NULL THEN
		RAISE EXCEPTION 'menu % has no top-level item "Add-ons": run insert-menu-items.sql first', v_menu_id;
	END IF;
	SELECT "Id" INTO v_role_id FROM permission_role WHERE "Name" = 'Administrator' AND "CompanyId" IS NULL;
	IF v_role_id IS NULL THEN
		RAISE EXCEPTION 'the role Administrator does not exist: run insert-permission-roles.sql first';
	END IF;

	-- 1. The page (ClientApplicationId 1 = the portal; CodeSyncState 1 = present in the code, as the synced rows are).
	INSERT INTO application_page ("Path", "ClientApplicationId", "CodeClassName", "CodeSyncState", "IsNotForMenu")
	VALUES (v_page_path, 1, 'AddOnsAiAgent', 1, false)
	ON CONFLICT ("ClientApplicationId", "Path") DO NOTHING;
	SELECT "Id" INTO v_page_id FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = v_page_path;

	-- 2. The menu item, after the other children of Add-ons.
	SELECT "Id" INTO v_item_id FROM application_menu_item WHERE "MenuId" = v_menu_id AND "ParentId" = v_parent_id AND "ApplicationPageId" = v_page_id;
	IF v_item_id IS NULL THEN
		SELECT COALESCE(max("OrderBy"), 0) + 1 INTO v_order FROM application_menu_item WHERE "MenuId" = v_menu_id AND "ParentId" = v_parent_id;
		INSERT INTO application_menu_item ("MenuId", "Title", "Icon", "ParentId", "OrderBy", "ApplicationPageId")
		VALUES (v_menu_id, 'AI Agent', 'Sparkles', v_parent_id, v_order, v_page_id)
		RETURNING "Id" INTO v_item_id;
		RAISE NOTICE 'inserted menu item % (page %) under Add-ons %', v_item_id, v_page_id, v_parent_id;
	ELSE
		RAISE NOTICE 'menu item % already exists, not inserted', v_item_id;
	END IF;

	-- 3. The default grant (CompanyId NULL) of the Administrator role.
	INSERT INTO role2menu_item ("PermissionRoleId", "ApplicationMenuItemId", "CompanyId", "CanView", "CanEdit", "CanDelete", "CanCreate")
	VALUES (v_role_id, v_item_id, NULL, true, true, true, true)
	ON CONFLICT ("PermissionRoleId", "ApplicationMenuItemId") WHERE "CompanyId" IS NULL DO NOTHING;
END $$;

-- Check:
-- SELECT i."Id", i."Title", i."ParentId", i."OrderBy", p."Path", x."PermissionRoleId", x."CanView"
-- FROM application_menu_item i JOIN application_page p ON p."Id" = i."ApplicationPageId" LEFT JOIN role2menu_item x ON x."ApplicationMenuItemId" = i."Id" AND x."CompanyId" IS NULL
-- WHERE p."Path" = 'add-ons/ai-agent';
