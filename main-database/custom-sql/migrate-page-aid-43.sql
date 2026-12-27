-- AID-43 Job Invoices: the stub page 'jobs/invoices' of the portal (ClientApplicationId 1) became the migrated page at the same address.
-- This updates that application_page row in place (same Id), so the menu item that opens it keeps its name and grants: CodeClassName
-- and Title as Sync pages derives them, CodeSyncState 1 = present in the code. When the row is missing it is created with the same
-- values. No menu item, no permission level, no grant and no other row is touched.
--
-- Safe to run twice and after Sync pages: the second run changes nothing and no second page row can appear.

INSERT INTO application_page ("ClientApplicationId", "Path", "CodeClassName", "Title", "CodeSyncState", "StatusId", "DevKind")
VALUES (1, 'jobs/invoices', 'JobsInvoices', 'Invoices', 1, 0, 0)
ON CONFLICT ("ClientApplicationId", "Path") DO UPDATE SET "CodeClassName" = 'JobsInvoices', "Title" = 'Invoices', "CodeSyncState" = 1
WHERE application_page."CodeSyncState" <> 1 OR application_page."CodeClassName" IS DISTINCT FROM 'JobsInvoices' OR application_page."Title" IS DISTINCT FROM 'Invoices';

-- Check:
-- SELECT p."Id", p."Path", p."CodeClassName", p."Title", p."CodeSyncState", i."Id" AS item, i."Title" AS item_title
-- FROM application_page p LEFT JOIN application_menu_item i ON i."ApplicationPageId" = p."Id"
-- WHERE p."ClientApplicationId" = 1 AND p."Path" = 'jobs/invoices';
