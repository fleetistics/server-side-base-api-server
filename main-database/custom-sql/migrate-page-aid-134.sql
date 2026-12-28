-- AID-134 Signup Review: the new page 'portal-admin/signup-review' of the portal (ClientApplicationId 1). This adds its
-- application_page row with the values Sync pages would give it (CodeClassName and Title derived from the path, CodeSyncState 1 =
-- present in the code, no permission level) and links to it the menu items that until now point to the URL
-- '/portal-admin/signup-review' without a page. A linked item has no Path of its own (NULL, as the other linked items), so that
-- Path is cleared. No grant and no permission level is changed, and no table of the feature is touched: its start row comes with
-- the EF migration AddSignupReview.
--
-- Safe to run twice and after Sync pages has added the row: an existing page row is left as it is, except that CodeSyncState is set
-- back to 1. Runs in one transaction (a single DO block) and stops with an error, changing nothing, when there is neither an
-- unlinked menu item with that URL nor a menu item that already opens the page.

DO $$
DECLARE
	v_path constant text := 'portal-admin/signup-review';
	v_url constant text := '/portal-admin/signup-review';
	v_page_id integer;
	v_items integer;
BEGIN
	INSERT INTO application_page ("ClientApplicationId", "Path", "CodeClassName", "Title", "CodeSyncState", "StatusId", "DevKind")
	VALUES (1, v_path, 'PortalAdminSignupReview', 'Signup Review', 1, 0, 0)
	ON CONFLICT ("ClientApplicationId", "Path") DO UPDATE SET "CodeSyncState" = 1
	WHERE application_page."CodeSyncState" <> 1;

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
-- WHERE p."ClientApplicationId" = 1 AND p."Path" = 'portal-admin/signup-review';
