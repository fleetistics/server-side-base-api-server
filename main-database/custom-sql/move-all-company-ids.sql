-- Moves every company except 1 and 25 to Id + 100 (2 -> 102, 3 -> 103, ...), using move_company_id from
-- move-company-id.sql (run that file first).
--
-- Run ONCE, by hand. Running it again would move the companies another +100.
-- Companies are moved from the highest Id down, so a company that already has an Id in the target range
-- (for example 102) is moved out of the way (to 202) before company 2 needs that Id.
-- Everything runs in one transaction: if any company fails, nothing is changed.
--
-- Optional dry run: replace COMMIT with ROLLBACK at the end and read the NOTICE output.

BEGIN;

DO $$
DECLARE
    id_offset    constant integer   := 100;
    excluded_ids constant integer[] := ARRAY[1, 25];
    c record;
BEGIN
    FOR c IN
        SELECT "Id" FROM public.company
         WHERE "Id" <> ALL (excluded_ids)
         ORDER BY "Id" DESC
    LOOP
        PERFORM public.move_company_id(c."Id", c."Id" + id_offset);
    END LOOP;
END;
$$;

ROLLBACK;

-- Remove the helper once the move is done:
-- DROP FUNCTION public.move_company_id(integer, integer);
