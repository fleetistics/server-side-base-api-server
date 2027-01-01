-- AID-23 to AID-29 Sales: the seven pages 'contacts/sales/*' of the portal (ClientApplicationId 1) were stubs, or a component of their own.
-- They are now one page: 'contacts/sales/index' (../pages/migration/contacts/sales/index.tsx) and six aliases of it, each naming its tab.
-- All rows are updated in place (same Id). The standard menu item Contacts > Sales, which opened nothing, and its company copies now open
-- the index page, and the roles that have those menu items get the same rights on that page. No page, menu item or permission level is
-- added or renamed, and nothing else is granted.
--
-- Safe to run twice and after Sync pages has run. Runs in one transaction (a single DO block) and stops with an error, changing nothing,
-- when a row is missing, when 'contacts/sales/index' is itself an alias, when the menu item is not exactly one item titled "Sales", or when
-- it (or a copy) already opens another page.

DO $$
DECLARE
	v_index_path constant text := 'contacts/sales/index';
	v_file constant text := '../pages/migration/contacts/sales/index.tsx';
	v_aliases constant text[][] := ARRAY[
		['contacts/sales/dashboard', '{"route":"sales-dashboard"}'],
		['contacts/sales/pipeline', '{"route":"sales-pipeline"}'],
		['contacts/sales/opportunities', '{"route":"sales-opportunities"}'],
		['contacts/sales/quotes', '{"route":"sales-quotes"}'],
		['contacts/sales/invoices', '{"route":"sales-invoices"}'],
		['contacts/sales/reports', '{"route":"sales-reports"}']];
	v_index_id integer;
	v_index_alias_of integer;
	v_alias_id integer;
	v_dashboard_id integer;
	v_parents integer[];
	v_items integer[];
	v_rows integer;
	v_index_rows integer;
	v_alias_rows integer := 0;
	v_menu_rows integer;
	v_grant_rows integer;
	i integer;
BEGIN
	SELECT "Id", "AliasPageId" INTO v_index_id, v_index_alias_of FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = v_index_path;
	IF v_index_id IS NULL THEN
		RAISE EXCEPTION 'the page % does not exist yet: nothing was changed', v_index_path;
	END IF;
	IF v_index_alias_of IS NOT NULL THEN
		RAISE EXCEPTION 'the page % is itself an alias: nothing was changed', v_index_path;
	END IF;

	UPDATE application_page SET "CodeComponentPath" = v_file, "CodeSyncState" = 1, "LatestUpdate" = now()
	WHERE "Id" = v_index_id AND ("CodeComponentPath" IS DISTINCT FROM v_file OR "CodeSyncState" <> 1);
	GET DIAGNOSTICS v_index_rows = ROW_COUNT;

	FOR i IN 1 .. array_length(v_aliases, 1) LOOP
		SELECT "Id" INTO v_alias_id FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = v_aliases[i][1];
		IF v_alias_id IS NULL THEN
			RAISE EXCEPTION 'the page % does not exist yet: nothing was changed', v_aliases[i][1];
		END IF;
		UPDATE application_page SET "AliasPageId" = v_index_id, "AliasJsonParameters" = v_aliases[i][2], "CodeComponentPath" = NULL, "CodeSyncState" = 1, "LatestUpdate" = now()
		WHERE "Id" = v_alias_id AND ("AliasPageId" IS DISTINCT FROM v_index_id OR "AliasJsonParameters" IS DISTINCT FROM v_aliases[i][2]
			OR "CodeComponentPath" IS NOT NULL OR "CodeSyncState" <> 1);
		GET DIAGNOSTICS v_rows = ROW_COUNT;
		v_alias_rows := v_alias_rows + v_rows;
	END LOOP;

	-- The menu item has no path of its own: it is the parent of the standard item that opens the Sales dashboard.
	SELECT "Id" INTO v_dashboard_id FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = v_aliases[1][1];
	SELECT array_agg(DISTINCT p."Id") INTO v_parents
	FROM application_menu_item c JOIN application_menu_item p ON p."Id" = c."ParentId"
	WHERE c."ApplicationPageId" = v_dashboard_id AND c."SourceItemId" IS NULL AND p."SourceItemId" IS NULL;
	IF v_parents IS NULL OR array_length(v_parents, 1) <> 1 OR NOT EXISTS (SELECT 1 FROM application_menu_item WHERE "Id" = v_parents[1] AND "Title" = 'Sales') THEN
		RAISE EXCEPTION 'the standard menu item "Sales" was not found exactly once (found %): nothing was changed', v_parents;
	END IF;
	SELECT array_agg("Id" ORDER BY "Id") INTO v_items FROM application_menu_item WHERE "Id" = v_parents[1] OR "SourceItemId" = v_parents[1];
	IF EXISTS (SELECT 1 FROM application_menu_item WHERE "Id" = ANY (v_items) AND "ApplicationPageId" <> v_index_id) THEN
		RAISE EXCEPTION 'a menu item "Sales" (%) already opens another page: nothing was changed', v_items;
	END IF;

	UPDATE application_menu_item SET "ApplicationPageId" = v_index_id WHERE "Id" = ANY (v_items) AND "ApplicationPageId" IS NULL;
	GET DIAGNOSTICS v_menu_rows = ROW_COUNT;

	-- Rights of the index page only, as insert-page-permissions.sql fills them, from exactly these menu items.
	INSERT INTO permission_role2application_page ("PermissionRoleId", "ApplicationPageId", "CompanyId", "CanView", "CanEdit", "CanDelete", "CanCreate")
	SELECT r."PermissionRoleId", v_index_id, r."CompanyId",
	       bool_or(COALESCE(r."CanView", false)), bool_or(COALESCE(r."CanEdit", false)),
	       bool_or(COALESCE(r."CanDelete", false)), bool_or(COALESCE(r."CanCreate", false))
	FROM role2menu_item r
	JOIN permission_role pr ON pr."Id" = r."PermissionRoleId"
	WHERE r."ApplicationMenuItemId" = ANY (v_items)
	GROUP BY r."PermissionRoleId", r."CompanyId"
	ON CONFLICT DO NOTHING;
	GET DIAGNOSTICS v_grant_rows = ROW_COUNT;

	RAISE NOTICE 'index page %: % updated; aliases: % updated; menu items %: % linked; rights of the index page: % added', v_index_id, v_index_rows, v_alias_rows, v_items, v_menu_rows, v_grant_rows;
END $$;

-- Check:
-- SELECT p."Id", p."Path", p."CodeComponentPath", p."CodeSyncState", p."AliasPageId", p."AliasJsonParameters" FROM application_page p
-- WHERE p."ClientApplicationId" = 1 AND p."Path" LIKE 'contacts/sales/%' ORDER BY p."Path";
-- SELECT i."Id", i."MenuId", i."Title", i."ApplicationPageId", x."PermissionRoleId", x."CompanyId", x."CanView" FROM application_menu_item i
-- JOIN application_page p ON p."Id" = i."ApplicationPageId" LEFT JOIN permission_role2application_page x ON x."ApplicationPageId" = p."Id"
-- WHERE p."ClientApplicationId" = 1 AND p."Path" = 'contacts/sales/index';
