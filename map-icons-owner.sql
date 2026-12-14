-- Map icons: make "base-dev-user" the owner of the 11 tables created by the migration 20261213131054_MapIcons.
-- Run it AFTER map-icons-migrations.sql, as a role that may do it: a superuser, the current owner of the
-- tables, or a member of "base-dev-user". Safe to run again: a table that already belongs to the role is
-- left as it is, and a missing table is skipped with a notice.
--
-- ALTER TABLE ... OWNER TO also moves what belongs to the table: its indexes (including the two COALESCE
-- unique indexes), its identity/serial sequences and its toast table. Triggers and constraints have no owner.
-- Nothing else is touched: no other table, no data, no grants.

DO $$
DECLARE
    new_owner constant name := 'base-dev-user';
    tbl text;
    tables constant text[] := ARRAY[
        'map_icon_status',
        'map_icon_color',
        'map_icon_category',
        'map_icon_kind',
        'map_icon_state',
        'map_icon_change_action',
        'map_icon',
        'map_icon_file',
        'map_icon_assignment',
        'map_icon_change_log',
        'map_icon_config_version'
    ];
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = new_owner) THEN
        RAISE EXCEPTION 'Role "%" does not exist', new_owner;
    END IF;

    FOREACH tbl IN ARRAY tables LOOP
        IF to_regclass(format('public.%I', tbl)) IS NULL THEN
            RAISE NOTICE 'Table public.% does not exist, skipped', tbl;
        ELSIF (SELECT pg_get_userbyid(relowner) FROM pg_class WHERE oid = to_regclass(format('public.%I', tbl))) = new_owner THEN
            RAISE NOTICE 'Table public.% already belongs to "%"', tbl, new_owner;
        ELSE
            EXECUTE format('ALTER TABLE public.%I OWNER TO %I', tbl, new_owner);
            RAISE NOTICE 'Table public.% is now owned by "%"', tbl, new_owner;
        END IF;
    END LOOP;
END $$;

-- Check: every map_icon table, its owner, and anything of the same family still owned by someone else.
SELECT c.relname AS table_name, pg_get_userbyid(c.relowner) AS owner
FROM pg_class c
JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE n.nspname = 'public' AND c.relkind = 'r' AND c.relname LIKE 'map\_icon%'
ORDER BY c.relname;

-- Indexes and sequences of those tables should show the same owner (expected: no rows).
SELECT c.relname AS object_name, c.relkind, pg_get_userbyid(c.relowner) AS owner
FROM pg_class c
JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE n.nspname = 'public' AND c.relkind IN ('i', 'S')
  AND (c.relname LIKE '%map\_icon%')
  AND pg_get_userbyid(c.relowner) <> 'base-dev-user'
ORDER BY c.relname;
