-- Moves one company to a new Id: copies the company row with the new Id, re-points every column that holds a
-- company Id from the old Id to the new one, then deletes the old company row.
--
-- Run by hand (psql / DBeaver / pgAdmin). Creates the function move_company_id(old_id, new_id) in the public schema.
-- Call:   SELECT move_company_id(2, 102);
-- One call = one transaction: if anything fails, nothing is changed.
--
-- Which columns are updated (found at run time, so new tables are covered without editing this script):
--   1. every single-column foreign key that references company("Id"), in any schema
--      (CompanyId, OwnerCompanyId, ContactCompanyId, ...);
--   2. every integer column whose name ends with "CompanyId" and that has no foreign key to another table.
--      Many company columns have no FK (user.CompanyId, gps_device.CompanyId, user_session.CompanyId,
--      gps_device_map_state.CompanyId, mobile_gps_device_track_point.CompanyId, ...).
-- Every updated column and its row count is printed as a NOTICE.
--
-- Not covered: company Ids stored inside text / jsonb values (for example settings_entry."Value"), and anything
-- outside this database (caches, tokens or sessions held by clients, other databases).
--
-- The old company row is deleted only after all references were moved, so the ON DELETE CASCADE foreign keys
-- have nothing left to delete.

CREATE OR REPLACE FUNCTION public.move_company_id(old_id integer, new_id integer)
RETURNS void
LANGUAGE plpgsql
AS $fn$
DECLARE
    company_tbl  constant regclass := 'public.company'::regclass;
    col_list     text;
    select_list  text;
    overriding   text := '';
    rec          record;
    n            bigint;
BEGIN
    IF old_id IS NULL OR new_id IS NULL OR old_id = new_id THEN
        RAISE EXCEPTION 'move_company_id: invalid ids (old=%, new=%)', old_id, new_id;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM public.company WHERE "Id" = old_id) THEN
        RAISE EXCEPTION 'move_company_id: company % does not exist', old_id;
    END IF;
    IF EXISTS (SELECT 1 FROM public.company WHERE "Id" = new_id) THEN
        RAISE EXCEPTION 'move_company_id: company % already exists', new_id;
    END IF;

    -- 1. Copy the company row with the new Id (all columns, whatever the current model has).
    SELECT string_agg(format('%I', a.attname), ', ' ORDER BY a.attnum),
           string_agg(CASE WHEN a.attname = 'Id' THEN '$2' ELSE format('%I', a.attname) END, ', ' ORDER BY a.attnum)
      INTO col_list, select_list
      FROM pg_attribute a
     WHERE a.attrelid = company_tbl AND a.attnum > 0 AND NOT a.attisdropped AND a.attgenerated = '';

    IF EXISTS (SELECT 1 FROM pg_attribute WHERE attrelid = company_tbl AND attname = 'Id' AND attidentity = 'a') THEN
        overriding := 'OVERRIDING SYSTEM VALUE';
    END IF;

    EXECUTE format('INSERT INTO public.company (%s) %s SELECT %s FROM public.company WHERE "Id" = $1',
                   col_list, overriding, select_list)
      USING old_id, new_id;

    -- 2. Re-point every company reference.
    FOR rec IN
        WITH fk_cols AS (          -- single-column FKs to company("Id")
            SELECT c.conrelid AS tbl, a.attname AS col
              FROM pg_constraint c
              JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = c.conkey[1]
             WHERE c.contype = 'f' AND c.confrelid = company_tbl AND cardinality(c.conkey) = 1
        ),
        name_cols AS (             -- "...CompanyId" integer columns without an FK to some other table
            SELECT a.attrelid AS tbl, a.attname AS col
              FROM pg_attribute a
              JOIN pg_class cl     ON cl.oid = a.attrelid AND cl.relkind IN ('r', 'p')
              JOIN pg_namespace ns ON ns.oid = cl.relnamespace
             WHERE a.attnum > 0 AND NOT a.attisdropped
               AND a.attname LIKE '%CompanyId'
               AND a.atttypid IN ('int2'::regtype, 'int4'::regtype, 'int8'::regtype)
               AND a.attrelid <> company_tbl
               AND ns.nspname NOT IN ('pg_catalog', 'information_schema')
               AND ns.nspname NOT LIKE 'pg_toast%'
               AND NOT EXISTS (SELECT 1 FROM pg_constraint c
                                WHERE c.contype = 'f' AND c.conrelid = a.attrelid
                                  AND a.attnum = ANY (c.conkey) AND c.confrelid <> company_tbl)
        )
        SELECT x.tbl::regclass AS tbl, x.col
          FROM (SELECT tbl, col FROM fk_cols UNION SELECT tbl, col FROM name_cols) x   -- UNION removes duplicates
         ORDER BY x.tbl::regclass::text, x.col
    LOOP
        EXECUTE format('UPDATE %s SET %I = $2 WHERE %I = $1', rec.tbl, rec.col, rec.col)
          USING old_id, new_id;
        GET DIAGNOSTICS n = ROW_COUNT;
        IF n > 0 THEN
            RAISE NOTICE 'company % -> %: %.% (% rows)', old_id, new_id, rec.tbl, rec.col, n;
        END IF;
    END LOOP;

    -- 3. Remove the old company row (nothing references it any more).
    DELETE FROM public.company WHERE "Id" = old_id;

    -- 4. Keep the Id sequence ahead of the highest Id, so new companies don't collide with moved ones.
    PERFORM setval(pg_get_serial_sequence('public.company', 'Id'), (SELECT max("Id") FROM public.company));

    RAISE NOTICE 'company % moved to %', old_id, new_id;
END;
$fn$;
