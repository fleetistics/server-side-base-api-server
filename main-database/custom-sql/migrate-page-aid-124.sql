-- AID-124 Course assignments: the portal (ClientApplicationId 1) has a new page 'support-training/training/assignments', opened from
-- the Training dashboard. This adds its application_page row with the values Sync pages would give it (CodeClassName and Title
-- derived from the path, CodeSyncState 1 = present in the code). There is no menu item, and no permission level or grant is changed.
--
-- Safe to run twice and after Sync pages has added the row (only CodeClassName and CodeSyncState are set then).

INSERT INTO application_page ("ClientApplicationId", "Path", "CodeClassName", "Title", "CodeSyncState", "StatusId", "DevKind")
VALUES (1, 'support-training/training/assignments', 'SupportTrainingTrainingAssignments', 'Assignments', 1, 0, 0)
ON CONFLICT ("ClientApplicationId", "Path") DO UPDATE SET "CodeClassName" = 'SupportTrainingTrainingAssignments', "CodeSyncState" = 1
WHERE application_page."CodeSyncState" <> 1 OR application_page."CodeClassName" IS DISTINCT FROM 'SupportTrainingTrainingAssignments';

-- Check:
-- SELECT "Id", "Path", "CodeClassName", "Title", "CodeSyncState" FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = 'support-training/training/assignments';
