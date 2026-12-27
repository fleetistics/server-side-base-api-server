-- AID-64 Citizen Manager: the stub pages 'citizen-manager/tickets' and 'citizen-manager/index' (address /citizen-manager) of the portal
-- (ClientApplicationId 1) became migrated pages at the same addresses; 'citizen-manager/index' only leads to 'citizen-manager/tickets'.
-- Run it after migrate-page-aid-79.sql. This keeps each application_page row (same Id), so the menu item that opens the tickets keeps its
-- name, link and grants: CodeClassName and Title as Sync pages derives them, CodeSyncState 1 = present in the code. A missing row is
-- created with the same values. No menu item is created, changed or linked (the group 'Citizen Manager' stays a group), and no permission
-- level or grant is touched.
-- It raises an error when no menu item opens the page citizen-manager/tickets: check the portal menu then, nothing is changed.
--
-- Safe to run twice and after Sync pages: the second run changes nothing and no second page row can appear.

DO $$
DECLARE
	v_page record;
BEGIN
	FOR v_page IN
		SELECT * FROM (VALUES ('citizen-manager/index', 'CitizenManager', 'Citizen Manager'), ('citizen-manager/tickets', 'CitizenManagerTickets', 'Tickets'))
			AS pages(path, class_name, title)
	LOOP
		INSERT INTO application_page ("ClientApplicationId", "Path", "CodeClassName", "Title", "CodeSyncState", "StatusId", "DevKind")
		VALUES (1, v_page.path, v_page.class_name, v_page.title, 1, 0, 0)
		ON CONFLICT ("ClientApplicationId", "Path") DO UPDATE SET "CodeClassName" = v_page.class_name, "Title" = v_page.title, "CodeSyncState" = 1
		WHERE application_page."CodeSyncState" <> 1 OR application_page."CodeClassName" IS DISTINCT FROM v_page.class_name
			OR application_page."Title" IS DISTINCT FROM v_page.title;
	END LOOP;

	IF NOT EXISTS (SELECT 1 FROM application_page p JOIN application_menu_item i ON i."ApplicationPageId" = p."Id"
		WHERE p."ClientApplicationId" = 1 AND p."Path" = 'citizen-manager/tickets') THEN
		RAISE EXCEPTION 'No menu item opens the page citizen-manager/tickets.';
	END IF;
END $$;

-- Check:
-- SELECT p."Id", p."Path", p."CodeClassName", p."Title", p."CodeSyncState", i."Id" AS item, i."Title" AS item_title
-- FROM application_page p LEFT JOIN application_menu_item i ON i."ApplicationPageId" = p."Id"
-- WHERE p."ClientApplicationId" = 1 AND p."Path" IN ('citizen-manager/index', 'citizen-manager/tickets');
