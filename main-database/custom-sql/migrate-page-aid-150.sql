-- AID-150 Requests: the page 'jobs/requests' (address /jobs/requests) of the portal (ClientApplicationId 1) and the menu item
-- "Requests", the first entry under Jobs in the standard menu (menu 1). The page row has the values Sync pages would give it
-- (CodeClassName and Title derived from the path, CodeSyncState 1 = present in the code). The item takes status and dividers as its
-- siblings have them. No grant and no other row is changed. The design's icon is Inbox; the portal does not map it, so Message is used.
--
-- Company copies of the menu are not touched: they do not get the item until the company adds it or its menu is reset.
-- Safe to run twice and after Sync pages has added the page row. Runs in one transaction (a single DO block) and stops with an error,
-- changing nothing, when the Jobs item of menu 1 is missing or not unique.

DO $$
DECLARE
	v_menu_id constant integer := 1;
	v_path constant text := 'jobs/requests';
	v_parents integer;
	v_parent_id integer;
	v_page_id integer;
	v_item_id integer;
	v_order smallint;
BEGIN
	-- The parent is the top-level item that opens the page 'jobs/index' or has its address.
	SELECT count(*), min(i."Id") INTO v_parents, v_parent_id
	FROM application_menu_item i LEFT JOIN application_page p ON p."Id" = i."ApplicationPageId"
	WHERE i."MenuId" = v_menu_id AND i."ParentId" IS NULL AND (p."Path" = 'jobs/index' OR i."Path" IN ('/jobs', '/jobs/index'));
	IF v_parents <> 1 THEN
		RAISE EXCEPTION 'menu % has % top-level items for Jobs, expected 1: nothing was changed', v_menu_id, v_parents;
	END IF;

	INSERT INTO application_page ("ClientApplicationId", "Path", "CodeClassName", "Title", "CodeSyncState", "StatusId", "DevKind")
	VALUES (1, v_path, 'JobsRequests', 'Requests', 1, 0, 0)
	ON CONFLICT ("ClientApplicationId", "Path") DO UPDATE SET "CodeClassName" = 'JobsRequests', "CodeSyncState" = 1
	WHERE application_page."CodeSyncState" <> 1 OR application_page."CodeClassName" IS DISTINCT FROM 'JobsRequests';
	SELECT "Id" INTO STRICT v_page_id FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = v_path;

	SELECT "Id" INTO v_item_id FROM application_menu_item
	WHERE "MenuId" = v_menu_id AND ("ApplicationPageId" = v_page_id OR "Path" = '/' || v_path) ORDER BY "Id" LIMIT 1;
	IF v_item_id IS NOT NULL THEN
		RAISE NOTICE 'menu item % already opens the page %, not added', v_item_id, v_path;
		RETURN;
	END IF;

	SELECT COALESCE(min("OrderBy"), 1) - 1 INTO v_order FROM application_menu_item WHERE "MenuId" = v_menu_id AND "ParentId" = v_parent_id;
	INSERT INTO application_menu_item ("MenuId", "Title", "Icon", "ParentId", "DividerBefore", "DividerAfter", "StatusId", "OrderBy", "ApplicationPageId")
	VALUES (v_menu_id, 'Requests', 'Message', v_parent_id, false, false, 1, v_order, v_page_id)
	RETURNING "Id" INTO v_item_id;
	RAISE NOTICE 'inserted menu item % (page %) under %', v_item_id, v_page_id, v_parent_id;
END $$;

-- Check:
-- SELECT i."Id", i."Title", i."Icon", i."OrderBy", p."Path", p."CodeClassName" FROM application_menu_item i
-- LEFT JOIN application_page p ON p."Id" = i."ApplicationPageId"
-- WHERE i."ParentId" = (SELECT "ParentId" FROM application_menu_item WHERE "MenuId" = 1 AND "Title" = 'Requests' AND "ParentId" IS NOT NULL LIMIT 1) ORDER BY i."OrderBy";
