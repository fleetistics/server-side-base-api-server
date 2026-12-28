-- AID-68 Stock: the pages 'inventory/index' (address /inventory) and 'inventory/stock' of the portal (ClientApplicationId 1) were stubs
-- and are now migrated; their paths do not change ('inventory/index' only leads to 'inventory/stock'). This keeps each application_page row (same Id) with the
-- values Sync pages would give it (CodeClassName and Title derived from the path, CodeSyncState 1 = present in the code), and adds
-- the row when there is none. Menu items that point to the URL of a page without a page are linked to it; a linked item has no Path
-- of its own (NULL), so that Path is cleared. No permission level and no grant is changed.
--
-- Safe to run twice and after Sync pages has added the rows. Runs in one transaction (a single DO block) and stops with an error,
-- changing nothing, when no menu item opens one of the pages.

DO $$
DECLARE
	v_page record;
	v_page_id integer;
	v_items integer;
BEGIN
	FOR v_page IN
		SELECT * FROM (VALUES ('inventory/index', 'Inventory', 'Inventory', '/inventory'), ('inventory/stock', 'InventoryStock', 'Stock', '/inventory/stock')) AS pages(path, class_name, title, url)
	LOOP
		INSERT INTO application_page ("ClientApplicationId", "Path", "CodeClassName", "Title", "CodeSyncState", "StatusId", "DevKind")
		VALUES (1, v_page.path, v_page.class_name, v_page.title, 1, 0, 0)
		ON CONFLICT ("ClientApplicationId", "Path") DO UPDATE SET "CodeClassName" = v_page.class_name, "CodeSyncState" = 1
		WHERE application_page."CodeSyncState" <> 1 OR application_page."CodeClassName" IS DISTINCT FROM v_page.class_name;

		SELECT "Id" INTO STRICT v_page_id FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = v_page.path;

		UPDATE application_menu_item SET "ApplicationPageId" = v_page_id, "Path" = NULL WHERE "ApplicationPageId" IS NULL AND "Path" = v_page.url;
		GET DIAGNOSTICS v_items = ROW_COUNT;

		IF v_items = 0 AND NOT EXISTS (SELECT 1 FROM application_menu_item WHERE "ApplicationPageId" = v_page_id) THEN
			RAISE EXCEPTION 'no menu item has the URL % without a page, and none opens the page % yet: nothing was changed', v_page.url, v_page.path;
		END IF;
		RAISE NOTICE 'page % "%": menu items linked: %', v_page_id, v_page.path, v_items;
	END LOOP;
END $$;

-- Check:
-- SELECT p."Id", p."Path", p."CodeClassName", p."Title", p."CodeSyncState", i."Id" AS item, i."Title" AS item_title, i."Path" AS item_path
-- FROM application_page p LEFT JOIN application_menu_item i ON i."ApplicationPageId" = p."Id"
-- WHERE p."ClientApplicationId" = 1 AND p."Path" IN ('inventory/index', 'inventory/stock') ORDER BY p."Path", i."Id";
