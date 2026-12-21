-- Weather alerts: make "base-dev-user" the owner of the 28 tables created by the migrations
-- 20261216164845_WeatherAlerts (25 tables) and 20261218122527_WeatherAlertsNearby (3 tables: weather_alert_nearby_part,
-- weather_alert_nearby_rule, weather_alert_proximity).
-- Run it AFTER weather-alerts-migration.sql and weather-alerts-nearby-migration.sql, as a role that may do it: a
-- superuser, the current owner of the tables, or a member of "base-dev-user". Safe to run again: a table that
-- already belongs to the role is left as it is, and a missing table is skipped with a notice.
--
-- ALTER TABLE ... OWNER TO also moves what belongs to the table: its indexes (GiST, filtered and unique ones),
-- its identity sequences and its toast table. Triggers and constraints have no owner. Nothing else is touched:
-- no other table, no data, no grants.

DO $$
DECLARE
    new_owner constant name := 'base-dev-user';
    tbl text;
    tables constant text[] := ARRAY[
        'weather_alert',
        'weather_alert_area_part',
        'weather_alert_area_source',
        'weather_alert_category',
        'weather_alert_certainty',
        'weather_alert_device',
        'weather_alert_device_left_reason',
        'weather_alert_end_reason',
        'weather_alert_event_kind',
        'weather_alert_event_kind_status',
        'weather_alert_event_type',
        'weather_alert_feed_state',
        'weather_alert_inbox',
        'weather_alert_inbox_source',
        'weather_alert_level',
        'weather_alert_message',
        'weather_alert_message_type',
        'weather_alert_nearby_part',
        'weather_alert_nearby_rule',
        'weather_alert_provider',
        'weather_alert_proximity',
        'weather_alert_response',
        'weather_alert_seen_file',
        'weather_alert_severity',
        'weather_alert_status',
        'weather_alert_urgency',
        'weather_alert_zone',
        'weather_alert_zone_kind'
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

-- Check: every weather_alert table and its owner (expected: 28 rows, all base-dev-user).
SELECT c.relname AS table_name, pg_get_userbyid(c.relowner) AS owner
FROM pg_class c
JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE n.nspname = 'public' AND c.relkind = 'r' AND c.relname LIKE 'weather\_alert%'
ORDER BY c.relname;

-- Indexes and sequences of those tables should show the same owner (expected: no rows).
SELECT c.relname AS object_name, c.relkind, pg_get_userbyid(c.relowner) AS owner
FROM pg_class c
JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE n.nspname = 'public' AND c.relkind IN ('i', 'S')
  AND (c.relname LIKE '%weather\_alert%')
  AND pg_get_userbyid(c.relowner) <> 'base-dev-user'
ORDER BY c.relname;
