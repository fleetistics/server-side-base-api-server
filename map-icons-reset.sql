-- Map icons: remove the map icon tables of the FIRST version, so the regenerated migration can be applied.
--
-- The library no longer has sections or sources (the category groups the library, and every icon is an upload), so the migrations
-- 20261212113722_MapIcons and 20261212145055_MapIconNameCollation were replaced by one: 20261213131054_MapIcons. A migration never
-- drops anything, so the old tables have to go by hand. Run this FIRST, then map-icons-migrations.sql, then map-icons-owner.sql.
--
-- WHAT IT DELETES: the 13 map_icon* tables and every row in them (the imported library, the assignments, the change log) and the two
-- history rows of the old migrations. It does not touch any other table, the shared update_latestupdate_column() function, the
-- history rows of other migrations, or the icon files on disk. After the new migration, import "Map Icons.zip" again (files with the
-- same content are not stored twice) and run the platform-defaults seed once.
--
-- Safe to run again: a table or a row that is already gone is skipped. It runs in one transaction: either all of it happens or none.

START TRANSACTION;

DROP TABLE IF EXISTS map_icon_change_log;
DROP TABLE IF EXISTS map_icon_assignment;
DROP TABLE IF EXISTS map_icon_config_version;
DROP TABLE IF EXISTS map_icon_file;
DROP TABLE IF EXISTS map_icon;
DROP TABLE IF EXISTS map_icon_kind;
DROP TABLE IF EXISTS map_icon_state;
DROP TABLE IF EXISTS map_icon_category;
DROP TABLE IF EXISTS map_icon_section;
DROP TABLE IF EXISTS map_icon_source;
DROP TABLE IF EXISTS map_icon_status;
DROP TABLE IF EXISTS map_icon_color;
DROP TABLE IF EXISTS map_icon_change_action;

DELETE FROM "__EFMigrationsHistory"
WHERE "MigrationId" IN ('20261212113722_MapIcons', '20261212145055_MapIconNameCollation');

COMMIT;

-- Check (expected: no rows): any table of the family, or a history row of an old migration, still there.
SELECT c.relname AS leftover
FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE n.nspname = 'public' AND c.relkind = 'r' AND c.relname LIKE 'map\_icon%'
UNION ALL
SELECT "MigrationId" FROM "__EFMigrationsHistory" WHERE "MigrationId" IN ('20261212113722_MapIcons', '20261212145055_MapIconNameCollation');
