-- AID-54 Support Cases: the stub page 'support-training/cases' of the portal (ClientApplicationId 1) became the migrated page of the
-- same path (pages/migration/support-training/cases.tsx). This updates that application_page row in place (same Id), so the menu
-- items that open it keep their name and grants: CodeClassName and Title as Sync pages derives them, CodeSyncState 1 = present in
-- the code. The path and the address do not change. No permission level and no grant is changed.
--
-- Safe to run twice: the same values are written again. Runs in one transaction (a single DO block) and stops with an error,
-- changing nothing, when the page row is missing or when no menu item opens the page.

DO $$
DECLARE
	v_path constant text := 'support-training/cases';
	v_id integer;
BEGIN
	SELECT "Id" INTO v_id FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = v_path;

	IF v_id IS NULL THEN
		RAISE EXCEPTION 'application_page has no "%" for the portal', v_path;
	END IF;
	IF NOT EXISTS (SELECT 1 FROM application_menu_item WHERE "ApplicationPageId" = v_id) THEN
		RAISE EXCEPTION 'no menu item opens the page % (application_page %)', v_path, v_id;
	END IF;

	UPDATE application_page
	SET "CodeClassName" = 'SupportTrainingCases', "Title" = 'Cases', "CodeSyncState" = 1
	WHERE "Id" = v_id;
	RAISE NOTICE 'page % "%" is up to date', v_id, v_path;
END $$;

-- Check:
-- SELECT p."Id", p."Path", p."CodeClassName", p."Title", p."CodeSyncState", i."Id" AS item, i."Title" AS item_title
-- FROM application_page p LEFT JOIN application_menu_item i ON i."ApplicationPageId" = p."Id"
-- WHERE p."ClientApplicationId" = 1 AND p."Path" = 'support-training/cases';
