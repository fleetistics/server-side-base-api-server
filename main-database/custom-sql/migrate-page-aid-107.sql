-- AID-107 Security: the page 'admin/security/index' of the portal (ClientApplicationId 1) was a stub and is now migrated; its path
-- does not change. This keeps its application_page row (same Id) with the values Sync pages would give it (CodeClassName and Title
-- derived from the path, CodeSyncState 1 = present in the code), and adds the row when there is none. The menu item Security, the
-- parent of the item that opens 'admin/security/audit-log', has no page and no URL: it is linked to the page. Its children, their
-- order, grants and permission levels are not touched.
--
-- Safe to run twice and after Sync pages has added the row. Runs in one transaction (a single DO block) and stops with an error,
-- changing nothing, when the menu does not have exactly one such parent titled Security, or that item opens something else.

DO $$
DECLARE
	v_path constant text := 'admin/security/index';
	v_page_id integer;
	v_item application_menu_item%ROWTYPE;
	v_parents integer[];
BEGIN
	SELECT array_agg(DISTINCT child."ParentId") INTO v_parents
	FROM application_menu_item child
	JOIN application_page p ON p."Id" = child."ApplicationPageId"
	WHERE p."ClientApplicationId" = 1 AND p."Path" = 'admin/security/audit-log' AND child."ParentId" IS NOT NULL;

	IF coalesce(cardinality(v_parents), 0) <> 1 THEN
		RAISE EXCEPTION 'expected one parent of the item that opens admin/security/audit-log, found %: nothing was changed', coalesce(cardinality(v_parents), 0);
	END IF;
	SELECT * INTO STRICT v_item FROM application_menu_item WHERE "Id" = v_parents[1];
	IF v_item."Title" <> 'Security' THEN
		RAISE EXCEPTION 'the parent of the Audit Log item is titled "%", not Security: nothing was changed', v_item."Title";
	END IF;

	INSERT INTO application_page ("ClientApplicationId", "Path", "CodeClassName", "Title", "CodeSyncState", "StatusId", "DevKind")
	VALUES (1, v_path, 'AdminSecurity', 'Security', 1, 0, 0)
	ON CONFLICT ("ClientApplicationId", "Path") DO UPDATE SET "CodeClassName" = 'AdminSecurity', "CodeSyncState" = 1
	WHERE application_page."CodeSyncState" <> 1 OR application_page."CodeClassName" IS DISTINCT FROM 'AdminSecurity';

	SELECT "Id" INTO STRICT v_page_id FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = v_path;

	IF v_item."ApplicationPageId" = v_page_id THEN
		RAISE NOTICE 'menu item % already opens page % "%"', v_item."Id", v_page_id, v_path;
	ELSIF v_item."ApplicationPageId" IS NULL AND v_item."Path" IS NULL THEN
		UPDATE application_menu_item SET "ApplicationPageId" = v_page_id WHERE "Id" = v_item."Id";
		RAISE NOTICE 'menu item % linked to page % "%"', v_item."Id", v_page_id, v_path;
	ELSE
		RAISE EXCEPTION 'menu item % already opens page % / URL %: nothing was changed', v_item."Id", v_item."ApplicationPageId", v_item."Path";
	END IF;
END $$;

-- Check:
-- SELECT i."Id", i."Title", i."Path", p."Path" AS page_path, p."CodeClassName", p."Title" AS page_title, p."CodeSyncState"
-- FROM application_menu_item i JOIN application_page p ON p."Id" = i."ApplicationPageId"
-- WHERE p."ClientApplicationId" = 1 AND p."Path" LIKE 'admin/security%' ORDER BY p."Path";
