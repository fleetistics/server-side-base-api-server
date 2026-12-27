-- AID-93 e-Signature: the stub page 'admin/billing/e-signature' of the portal (ClientApplicationId 1, address /admin/billing/e-signature) became the migrated page at the same path.
-- Run it after migrate-page-aid-91.sql. This updates that application_page row in place (same Id), so the menu item that opens it keeps
-- its name, link and grants: CodeClassName as Sync pages derives it, Title as the menu names the page, CodeSyncState 1 = present in the code. When the row is
-- missing it is created with the same values. No menu item, no permission level, no grant and no other row is touched.
-- It raises an error when no menu item opens the page: check the portal menu then, nothing is changed.
--
-- Safe to run twice and after Sync pages: the second run changes nothing and no second page row can appear.

DO $$
BEGIN
	INSERT INTO application_page ("ClientApplicationId", "Path", "CodeClassName", "Title", "CodeSyncState", "StatusId", "DevKind")
	VALUES (1, 'admin/billing/e-signature', 'AdminBillingESignature', 'e-Signature', 1, 0, 0)
	ON CONFLICT ("ClientApplicationId", "Path") DO UPDATE SET "CodeClassName" = 'AdminBillingESignature', "Title" = 'e-Signature', "CodeSyncState" = 1
	WHERE application_page."CodeSyncState" <> 1 OR application_page."CodeClassName" IS DISTINCT FROM 'AdminBillingESignature' OR application_page."Title" IS DISTINCT FROM 'e-Signature';

	IF NOT EXISTS (SELECT 1 FROM application_page p JOIN application_menu_item i ON i."ApplicationPageId" = p."Id"
		WHERE p."ClientApplicationId" = 1 AND p."Path" = 'admin/billing/e-signature') THEN
		RAISE EXCEPTION 'No menu item opens the page admin/billing/e-signature.';
	END IF;
END $$;

-- Check:
-- SELECT p."Id", p."Path", p."CodeClassName", p."Title", p."CodeSyncState", i."Id" AS item, i."Title" AS item_title
-- FROM application_page p LEFT JOIN application_menu_item i ON i."ApplicationPageId" = p."Id"
-- WHERE p."ClientApplicationId" = 1 AND p."Path" = 'admin/billing/e-signature';
