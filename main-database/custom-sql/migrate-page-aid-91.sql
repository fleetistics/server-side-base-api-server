-- AID-91 Payment Details: the stub page 'admin/billing/payment-details' of the portal (ClientApplicationId 1, address /admin/billing/payment-details) became the migrated page at the same path.
-- Run it after migrate-page-aid-89.sql. This updates that application_page row in place (same Id), so the menu item that opens it keeps
-- its name, link and grants: CodeClassName and Title as Sync pages derives them, CodeSyncState 1 = present in the code. When the row is
-- missing it is created with the same values. No menu item, no permission level, no grant and no other row is touched.
-- It raises an error when no menu item opens the page: check the portal menu then, nothing is changed.
--
-- Safe to run twice and after Sync pages: the second run changes nothing and no second page row can appear.

DO $$
BEGIN
	INSERT INTO application_page ("ClientApplicationId", "Path", "CodeClassName", "Title", "CodeSyncState", "StatusId", "DevKind")
	VALUES (1, 'admin/billing/payment-details', 'AdminBillingPaymentDetails', 'Payment Details', 1, 0, 0)
	ON CONFLICT ("ClientApplicationId", "Path") DO UPDATE SET "CodeClassName" = 'AdminBillingPaymentDetails', "Title" = 'Payment Details', "CodeSyncState" = 1
	WHERE application_page."CodeSyncState" <> 1 OR application_page."CodeClassName" IS DISTINCT FROM 'AdminBillingPaymentDetails' OR application_page."Title" IS DISTINCT FROM 'Payment Details';

	IF NOT EXISTS (SELECT 1 FROM application_page p JOIN application_menu_item i ON i."ApplicationPageId" = p."Id"
		WHERE p."ClientApplicationId" = 1 AND p."Path" = 'admin/billing/payment-details') THEN
		RAISE EXCEPTION 'No menu item opens the page admin/billing/payment-details.';
	END IF;
END $$;

-- Check:
-- SELECT p."Id", p."Path", p."CodeClassName", p."Title", p."CodeSyncState", i."Id" AS item, i."Title" AS item_title
-- FROM application_page p LEFT JOIN application_menu_item i ON i."ApplicationPageId" = p."Id"
-- WHERE p."ClientApplicationId" = 1 AND p."Path" = 'admin/billing/payment-details';
