-- AID-18 / AID-19 Contacts Dashboard: the pages 'contacts/index' and 'contacts/dashboard' of the portal (ClientApplicationId 1) were stubs.
-- They are now one page: 'contacts/index' (../pages/migration/contacts/index.tsx) and its alias 'contacts/dashboard'. Both rows are updated
-- in place (same Id), so their menu items and rights stay. No page is added, and no title, menu item, permission level or grant is changed.
--
-- Safe to run twice and after Sync pages has run. Runs in one transaction (a single DO block) and stops with an error, changing nothing,
-- when a row is missing, when no menu item opens it, or when 'contacts/index' is itself an alias.

DO $$
DECLARE
	v_index_path constant text := 'contacts/index';
	v_alias_path constant text := 'contacts/dashboard';
	v_file constant text := '../pages/migration/contacts/index.tsx';
	v_parameters constant text := '{"route":"contacts-dashboard"}';
	v_index_id integer;
	v_index_alias_of integer;
	v_alias_id integer;
	v_index_rows integer;
	v_alias_rows integer;
BEGIN
	SELECT "Id", "AliasPageId" INTO v_index_id, v_index_alias_of FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = v_index_path;
	SELECT "Id" INTO v_alias_id FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = v_alias_path;

	IF v_index_id IS NULL OR v_alias_id IS NULL THEN
		RAISE EXCEPTION 'the page % or % does not exist yet: nothing was changed', v_index_path, v_alias_path;
	END IF;
	IF v_index_alias_of IS NOT NULL THEN
		RAISE EXCEPTION 'the page % is itself an alias: nothing was changed', v_index_path;
	END IF;
	IF NOT EXISTS (SELECT 1 FROM application_menu_item WHERE "ApplicationPageId" = v_index_id)
		OR NOT EXISTS (SELECT 1 FROM application_menu_item WHERE "ApplicationPageId" = v_alias_id) THEN
		RAISE EXCEPTION 'no menu item opens the page % or %: nothing was changed', v_index_path, v_alias_path;
	END IF;

	UPDATE application_page SET "CodeComponentPath" = v_file, "CodeSyncState" = 1, "LatestUpdate" = now()
	WHERE "Id" = v_index_id AND ("CodeComponentPath" IS DISTINCT FROM v_file OR "CodeSyncState" <> 1);
	GET DIAGNOSTICS v_index_rows = ROW_COUNT;

	UPDATE application_page SET "AliasPageId" = v_index_id, "AliasJsonParameters" = v_parameters, "CodeComponentPath" = NULL, "CodeSyncState" = 1, "LatestUpdate" = now()
	WHERE "Id" = v_alias_id AND ("AliasPageId" IS DISTINCT FROM v_index_id OR "AliasJsonParameters" IS DISTINCT FROM v_parameters
		OR "CodeComponentPath" IS NOT NULL OR "CodeSyncState" <> 1);
	GET DIAGNOSTICS v_alias_rows = ROW_COUNT;

	RAISE NOTICE 'page % "%": % updated; alias % "%": % updated', v_index_id, v_index_path, v_index_rows, v_alias_id, v_alias_path, v_alias_rows;
END $$;

-- Check:
-- SELECT p."Id", p."Path", p."CodeComponentPath", p."CodeSyncState", p."AliasPageId", p."AliasJsonParameters", i."Id" AS item, i."Title" AS item_title
-- FROM application_page p LEFT JOIN application_menu_item i ON i."ApplicationPageId" = p."Id"
-- WHERE p."ClientApplicationId" = 1 AND p."Path" IN ('contacts/index', 'contacts/dashboard');
