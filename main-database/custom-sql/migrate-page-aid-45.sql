-- AID-45 Reports: the pages 'reports/index' and 'reports/all' of the portal (ClientApplicationId 1) were stubs and are now migrated; their
-- paths do not change. This keeps their application_page rows (same Ids) with the values Sync pages would give them (CodeClassName
-- derived from the path, CodeSyncState 1 = present in the code), and adds a row when there is none. Menu items that point to the URL
-- '/reports/all' without a page are linked to 'reports/all'; a linked item has no Path of its own (NULL), so that Path is cleared.
-- 'reports/index' has no menu item of its own: the group item Reports stays a group. No permission level and no grant is changed.
--
-- Safe to run twice and after Sync pages has added the rows. Runs in one transaction (a single DO block) and stops with an error,
-- changing nothing, when no menu item opens 'reports/all'.

DO $$
DECLARE
	v_url constant text := '/reports/all';
	v_page record;
	v_page_id integer;
	v_items integer;
BEGIN
	FOR v_page IN
		SELECT * FROM (VALUES ('reports/index', 'Reports', 'Reports'), ('reports/all', 'ReportsAll', 'All')) AS pages(path, class_name, title)
	LOOP
		INSERT INTO application_page ("ClientApplicationId", "Path", "CodeClassName", "Title", "CodeSyncState", "StatusId", "DevKind")
		VALUES (1, v_page.path, v_page.class_name, v_page.title, 1, 0, 0)
		ON CONFLICT ("ClientApplicationId", "Path") DO UPDATE SET "CodeClassName" = v_page.class_name, "CodeSyncState" = 1
		WHERE application_page."CodeSyncState" <> 1 OR application_page."CodeClassName" IS DISTINCT FROM v_page.class_name;
	END LOOP;

	SELECT "Id" INTO STRICT v_page_id FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = 'reports/all';

	UPDATE application_menu_item SET "ApplicationPageId" = v_page_id, "Path" = NULL WHERE "ApplicationPageId" IS NULL AND "Path" = v_url;
	GET DIAGNOSTICS v_items = ROW_COUNT;

	IF v_items = 0 AND NOT EXISTS (SELECT 1 FROM application_menu_item WHERE "ApplicationPageId" = v_page_id) THEN
		RAISE EXCEPTION 'no menu item has the URL % without a page, and none opens the page reports/all yet: nothing was changed', v_url;
	END IF;
	RAISE NOTICE 'page % "reports/all": menu items linked: %', v_page_id, v_items;
END $$;

-- Check:
-- SELECT p."Id", p."Path", p."CodeClassName", p."Title", p."CodeSyncState", i."Id" AS item, i."Title" AS item_title, i."Path" AS item_path
-- FROM application_page p LEFT JOIN application_menu_item i ON i."ApplicationPageId" = p."Id"
-- WHERE p."ClientApplicationId" = 1 AND p."Path" IN ('reports/index', 'reports/all') ORDER BY p."Path", i."Id";
