-- AID-129 Field App Activity: a new page 'fleet-management/field-app-activity' of the portal (ClientApplicationId 1), and the menu item with
-- the plain path '/fleet/field-app-activity' now opens it. Run it after migrate-page-aid-128.sql. CodeClassName and Title as Sync pages
-- derives them, CodeSyncState 1 = present in the code. The menu item keeps its name, place and grants; its plain path is cleared. No
-- permission level, no grant and no other row is touched.
--
-- Safe to run twice and after Sync pages: the second run changes nothing and no second page row can appear. Runs in one transaction (a
-- single DO block) and stops with an error, changing nothing, when no menu item opens or points to the page.

DO $$
DECLARE
	v_path constant text := 'fleet-management/field-app-activity';
	v_old_url constant text := '/fleet/field-app-activity';
	v_page integer;
	v_items integer;
BEGIN
	INSERT INTO application_page ("ClientApplicationId", "Path", "CodeClassName", "Title", "CodeSyncState", "StatusId", "DevKind")
	VALUES (1, v_path, 'FleetManagementFieldAppActivity', 'Field App Activity', 1, 0, 0)
	ON CONFLICT ("ClientApplicationId", "Path") DO UPDATE SET "CodeClassName" = 'FleetManagementFieldAppActivity', "Title" = 'Field App Activity', "CodeSyncState" = 1
	WHERE application_page."CodeSyncState" <> 1 OR application_page."CodeClassName" IS DISTINCT FROM 'FleetManagementFieldAppActivity' OR application_page."Title" IS DISTINCT FROM 'Field App Activity';
	SELECT "Id" INTO v_page FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = v_path;

	UPDATE application_menu_item SET "ApplicationPageId" = v_page, "Path" = NULL WHERE "ApplicationPageId" IS NULL AND "Path" = v_old_url;
	GET DIAGNOSTICS v_items = ROW_COUNT;
	IF NOT EXISTS (SELECT 1 FROM application_menu_item WHERE "ApplicationPageId" = v_page) THEN
		RAISE EXCEPTION 'no menu item opens or points to the page "%"', v_path;
	END IF;
	RAISE NOTICE 'page % is "%"; menu items linked now: %', v_page, v_path, v_items;
END $$;

-- Check:
-- SELECT p."Id", p."Path", p."CodeClassName", p."Title", p."CodeSyncState", i."Id" AS item, i."Title" AS item_title, i."Path" AS item_path
-- FROM application_page p LEFT JOIN application_menu_item i ON i."ApplicationPageId" = p."Id"
-- WHERE p."ClientApplicationId" = 1 AND p."Path" = 'fleet-management/field-app-activity';
