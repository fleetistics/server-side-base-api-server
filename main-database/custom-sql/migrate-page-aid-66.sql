-- AID-66 Report a Problem form: the page 'citizen-manager/report-form' of the portal (ClientApplicationId 1) was a stub and is now migrated; its
-- path does not change. This keeps its application_page row (same Id) with the values Sync pages would give it (CodeClassName and
-- Title derived from the path, CodeSyncState 1 = present in the code), and adds the row when there is none. Menu items that point to
-- the URL '/citizen-manager/report-form' without a page are linked to it; a linked item has no Path of its own (NULL), so that Path is cleared.
-- No permission level and no grant is changed.
--
-- Safe to run twice and after Sync pages has added the row. Runs in one transaction (a single DO block) and stops with an error,
-- changing nothing, when no menu item opens the page.

DO $$
DECLARE
	v_path constant text := 'citizen-manager/report-form';
	v_url constant text := '/citizen-manager/report-form';
	v_page_id integer;
	v_items integer;
BEGIN
	INSERT INTO application_page ("ClientApplicationId", "Path", "CodeClassName", "Title", "CodeSyncState", "StatusId", "DevKind")
	VALUES (1, v_path, 'CitizenManagerReportForm', 'Report Form', 1, 0, 0)
	ON CONFLICT ("ClientApplicationId", "Path") DO UPDATE SET "CodeClassName" = 'CitizenManagerReportForm', "CodeSyncState" = 1
	WHERE application_page."CodeSyncState" <> 1 OR application_page."CodeClassName" IS DISTINCT FROM 'CitizenManagerReportForm';

	SELECT "Id" INTO STRICT v_page_id FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = v_path;

	UPDATE application_menu_item SET "ApplicationPageId" = v_page_id, "Path" = NULL WHERE "ApplicationPageId" IS NULL AND "Path" = v_url;
	GET DIAGNOSTICS v_items = ROW_COUNT;

	IF v_items = 0 AND NOT EXISTS (SELECT 1 FROM application_menu_item WHERE "ApplicationPageId" = v_page_id) THEN
		RAISE EXCEPTION 'no menu item has the URL % without a page, and none opens the page % yet: nothing was changed', v_url, v_path;
	END IF;
	RAISE NOTICE 'page % "%": menu items linked: %', v_page_id, v_path, v_items;
END $$;

-- Check:
-- SELECT p."Id", p."Path", p."CodeClassName", p."Title", p."CodeSyncState", i."Id" AS item, i."Title" AS item_title, i."Path" AS item_path
-- FROM application_page p LEFT JOIN application_menu_item i ON i."ApplicationPageId" = p."Id"
-- WHERE p."ClientApplicationId" = 1 AND p."Path" = 'citizen-manager/report-form';
