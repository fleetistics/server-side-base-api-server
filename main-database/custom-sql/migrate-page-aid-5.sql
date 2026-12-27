-- AID-5 Work Status: the board page 'fleet-management/work-orders-board' of the portal (ClientApplicationId 1). This adds its
-- application_page row with the values Sync pages would give it: CodeClassName and Title derived from the path, CodeSyncState 1 =
-- present in the code, no permission level.
--
-- No menu item and no grant is created: the design has no menu entry for this page, it is opened by the "Board" button of
-- Maintenance Orders. So the usual check of these scripts, that a menu item opens the page, does not apply.
--
-- Safe to run twice and after Sync pages has added the row: an existing row is left as it is (a title or level someone chose stays),
-- except that CodeSyncState is set back to 1 if it is something else.

INSERT INTO application_page ("ClientApplicationId", "Path", "CodeClassName", "Title", "CodeSyncState", "StatusId", "DevKind")
VALUES (1, 'fleet-management/work-orders-board', 'FleetManagementWorkOrdersBoard', 'Work Orders Board', 1, 0, 0)
ON CONFLICT ("ClientApplicationId", "Path") DO UPDATE SET "CodeSyncState" = 1
WHERE application_page."CodeSyncState" <> 1;

-- Check:
-- SELECT "Id", "Path", "CodeClassName", "Title", "CodeSyncState", "IsNotForMenu", "CompanyPermissionLevelId"
-- FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = 'fleet-management/work-orders-board';
