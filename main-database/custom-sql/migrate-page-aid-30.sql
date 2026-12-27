-- AID-30 Fleet Maintenance: the stub page 'fleet/maintenance' of the portal (ClientApplicationId 1) became the migrated page
-- 'fleet-management/maintenance'. This updates that application_page row in place (same Id), so the menu items that open it keep their
-- name and grants: Path, CodeClassName and Title as Sync pages derives them, CodeSyncState 1 = present in the code. It also moves
-- unlinked menu items that point to the old URL. No permission level and no grant is changed.
--
-- Safe to run twice: when only the new row exists the page row is left as it is. Runs in one transaction (a single DO block) and
-- stops with an error, changing nothing, when the page row is missing, when both rows exist, or when no menu item opens the page.
-- Run it before Sync pages: Sync pages would add a second row for the new path.

DO $$
DECLARE
	v_old_path constant text := 'fleet/maintenance';
	v_new_path constant text := 'fleet-management/maintenance';
	v_old_id integer;
	v_new_id integer;
	v_items integer;
BEGIN
	SELECT "Id" INTO v_old_id FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = v_old_path;
	SELECT "Id" INTO v_new_id FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = v_new_path;

	IF v_old_id IS NULL AND v_new_id IS NULL THEN
		RAISE EXCEPTION 'application_page has neither "%" nor "%" for the portal', v_old_path, v_new_path;
	END IF;
	IF v_old_id IS NOT NULL AND v_new_id IS NOT NULL THEN
		RAISE EXCEPTION 'application_page has both "%" (%) and "%" (%): Sync pages ran before this script. Remove the new, unused row and run the script again', v_old_path, v_old_id, v_new_path, v_new_id;
	END IF;
	IF NOT EXISTS (SELECT 1 FROM application_menu_item WHERE "ApplicationPageId" = COALESCE(v_old_id, v_new_id)) THEN
		RAISE EXCEPTION 'no menu item opens the page % (application_page %)', CASE WHEN v_old_id IS NULL THEN v_new_path ELSE v_old_path END, COALESCE(v_old_id, v_new_id);
	END IF;

	IF v_old_id IS NULL THEN
		RAISE NOTICE 'page % is already "%", its row is unchanged', v_new_id, v_new_path;
	ELSE
		UPDATE application_page
		SET "Path" = v_new_path, "CodeClassName" = 'FleetManagementMaintenance', "Title" = 'Maintenance', "CodeSyncState" = 1
		WHERE "Id" = v_old_id;
		RAISE NOTICE 'page % moved from "%" to "%"', v_old_id, v_old_path, v_new_path;
	END IF;

	UPDATE application_menu_item SET "Path" = '/' || v_new_path WHERE "ApplicationPageId" IS NULL AND "Path" = '/' || v_old_path;
	GET DIAGNOSTICS v_items = ROW_COUNT;
	RAISE NOTICE 'unlinked menu items moved: %', v_items;
END $$;

-- Check:
-- SELECT p."Id", p."Path", p."CodeClassName", p."Title", p."CodeSyncState", i."Id" AS item, i."Title" AS item_title
-- FROM application_page p LEFT JOIN application_menu_item i ON i."ApplicationPageId" = p."Id"
-- WHERE p."ClientApplicationId" = 1 AND p."Path" IN ('fleet/maintenance', 'fleet-management/maintenance');
