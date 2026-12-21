-- Weather defaults for Map Icons (platform rows, category 3): the same 145 slots POST /api/map-icons/defaults/seed would create.
-- Run it AFTER map-icons-weather-migration.sql and after the icon pack is imported. Safe to run again: a slot that already has a platform
-- row is skipped (so anything you changed in the platform Weather tab is never overwritten). If an icon or a colour file is missing,
-- nothing is written and the error lists what is missing. Run it inside one transaction; it writes the change log and bumps the
-- platform icon configuration version once, like the endpoint (the change log's user is left empty).
BEGIN;

CREATE TEMP TABLE wx_slot ("KindId" smallint NULL, "StateId" smallint NULL, "IconCode" text NOT NULL, "ColorId" smallint NOT NULL) ON COMMIT DROP;

INSERT INTO wx_slot ("KindId", "StateId", "IconCode", "ColorId") VALUES
    (201, 201, 'wx-tornado-warning', 3),   -- tornado
    (201, 202, 'wx-tornado-warning', 3),   -- tornado
    (201, 203, 'wx-tornado-watch', 2),   -- tornado
    (201, 204, 'wx-tornado', 1),   -- tornado
    (201, 205, 'wx-tornado', 1),   -- tornado
    (201, 206, 'wx-tornado', 4),   -- tornado
    (202, 201, 'wx-severe-thunderstorm-warning', 3),   -- severe_thunderstorm
    (202, 202, 'wx-severe-thunderstorm-warning', 3),   -- severe_thunderstorm
    (202, 203, 'wx-severe-thunderstorm-watch', 2),   -- severe_thunderstorm
    (202, 204, 'wx-storm-lightening', 1),   -- severe_thunderstorm
    (202, 205, 'wx-storm-lightening', 1),   -- severe_thunderstorm
    (202, 206, 'wx-storm-lightening', 4),   -- severe_thunderstorm
    (203, 201, 'wx-lightening-warnming', 3),   -- lightning
    (203, 202, 'wx-lightening-warnming', 3),   -- lightning
    (203, 203, 'wx-lightening-watch', 2),   -- lightning
    (203, 204, 'wx-lightening', 1),   -- lightning
    (203, 205, 'wx-lightening', 1),   -- lightning
    (203, 206, 'wx-lightening', 4),   -- lightning
    (204, 201, 'wx-rain-severe', 3),   -- rain
    (204, 202, 'wx-rain-severe', 3),   -- rain
    (204, 203, 'wx-rain', 2),   -- rain
    (204, 204, 'wx-rain', 1),   -- rain
    (204, 205, 'wx-rain', 1),   -- rain
    (204, 206, 'wx-rain', 4),   -- rain
    (205, 201, 'wx-flash-flood-warning', 3),   -- flood
    (205, 202, 'wx-flash-flood-warning', 3),   -- flood
    (205, 203, 'wx-flood-watch', 2),   -- flood
    (205, 204, 'wx-flood-possible', 1),   -- flood
    (205, 205, 'wx-flood-possible', 1),   -- flood
    (205, 206, 'wx-flood-water', 4),   -- flood
    (206, 201, 'wx-snow-ice-warning', 3),   -- winter_storm
    (206, 202, 'wx-snow-ice-warning', 3),   -- winter_storm
    (206, 203, 'wx-snow-ice-watch', 2),   -- winter_storm
    (206, 204, 'wx-snow-ice', 1),   -- winter_storm
    (206, 205, 'wx-snow-ice', 1),   -- winter_storm
    (206, 206, 'wx-snow-ice', 4),   -- winter_storm
    (207, 201, 'wx-freeze-watch', 3),   -- freeze
    (207, 202, 'wx-freeze-watch', 3),   -- freeze
    (207, 203, 'wx-freeze-watch', 2),   -- freeze
    (207, 204, 'wx-freeze-advisory', 1),   -- freeze
    (207, 205, 'wx-freeze-advisory', 1),   -- freeze
    (207, 206, 'wx-freeze-advisory', 4),   -- freeze
    (208, 201, 'wx-freeze-advisory', 3),   -- cold
    (208, 202, 'wx-freeze-advisory', 3),   -- cold
    (208, 203, 'wx-freeze-advisory', 2),   -- cold
    (208, 204, 'wx-freeze-advisory', 1),   -- cold
    (208, 205, 'wx-freeze-advisory', 1),   -- cold
    (208, 206, 'wx-freeze-advisory', 4),   -- cold
    (209, 201, 'wx-heat-warning', 3),   -- heat
    (209, 202, 'wx-heat-warning', 3),   -- heat
    (209, 203, 'wx-heat', 2),   -- heat
    (209, 204, 'wx-heat-advisory', 1),   -- heat
    (209, 205, 'wx-heat-advisory', 1),   -- heat
    (209, 206, 'wx-heat', 4),   -- heat
    (210, 201, 'wx-wind-warning', 3),   -- wind
    (210, 202, 'wx-wind-warning', 3),   -- wind
    (210, 203, 'wx-wind-watch', 2),   -- wind
    (210, 204, 'wx-wind-watch', 1),   -- wind
    (210, 205, 'wx-wind-watch', 1),   -- wind
    (210, 206, 'wx-wind-watch', 4),   -- wind
    (211, 201, 'wx-fog', 3),   -- fog
    (211, 202, 'wx-fog', 3),   -- fog
    (211, 203, 'wx-fog', 2),   -- fog
    (211, 204, 'wx-fog', 1),   -- fog
    (211, 205, 'wx-fog', 1),   -- fog
    (211, 206, 'wx-fog', 4),   -- fog
    (212, 201, 'wx-dust', 3),   -- dust
    (212, 202, 'wx-dust', 3),   -- dust
    (212, 203, 'wx-dust', 2),   -- dust
    (212, 204, 'wx-dust', 1),   -- dust
    (212, 205, 'wx-dust', 1),   -- dust
    (212, 206, 'wx-dust', 4),   -- dust
    (213, 201, 'wx-smoke', 3),   -- smoke
    (213, 202, 'wx-smoke', 3),   -- smoke
    (213, 203, 'wx-smoke', 2),   -- smoke
    (213, 204, 'wx-air-quality', 1),   -- smoke
    (213, 205, 'wx-air-quality', 1),   -- smoke
    (213, 206, 'wx-air-quality', 4),   -- smoke
    (214, 201, 'wx-fire-warning', 3),   -- fire
    (214, 202, 'wx-fire-warning', 3),   -- fire
    (214, 203, 'wx-fire-watch', 2),   -- fire
    (214, 204, 'wx-fire-watch', 1),   -- fire
    (214, 205, 'wx-fire-watch', 1),   -- fire
    (214, 206, 'wx-fire-watch', 4),   -- fire
    (215, 201, 'wx-hurricane-warning', 3),   -- hurricane
    (215, 202, 'wx-hurricane-warning', 3),   -- hurricane
    (215, 203, 'wx-hurricane-watch', 2),   -- hurricane
    (215, 204, 'wx-tropical-storm', 1),   -- hurricane
    (215, 205, 'wx-tropical-storm-statement', 1),   -- hurricane
    (215, 206, 'wx-tropical-cyclone', 4),   -- hurricane
    (216, 201, 'wx-storm-surge-warning', 3),   -- storm_surge
    (216, 202, 'wx-storm-surge-warning', 3),   -- storm_surge
    (216, 203, 'wx-storm-surge-watch', 2),   -- storm_surge
    (216, 204, 'wx-storm-surge-advisory', 1),   -- storm_surge
    (216, 205, 'wx-storm-surge-advisory', 1),   -- storm_surge
    (216, 206, 'wx-storm-surge-advisory', 4),   -- storm_surge
    (217, 201, 'wx-tsunami-warning', 3),   -- tsunami
    (217, 202, 'wx-tsunami-warning', 3),   -- tsunami
    (217, 203, 'wx-tsunami-watch', 2),   -- tsunami
    (217, 204, 'wx-tsunami-advisory', 1),   -- tsunami
    (217, 205, 'wx-tsunami-advisory', 1),   -- tsunami
    (217, 206, 'wx-tsunami-advisory', 4),   -- tsunami
    (218, 201, 'wx-high-surf-warning', 3),   -- high_surf
    (218, 202, 'wx-high-surf-warning', 3),   -- high_surf
    (218, 203, 'wx-high-surf-watch', 2),   -- high_surf
    (218, 204, 'wx-high-surf-advisory', 1),   -- high_surf
    (218, 205, 'wx-rip-current', 1),   -- high_surf
    (218, 206, 'wx-rip-current', 4),   -- high_surf
    (219, 201, 'wx-storm-warning', 3),   -- marine
    (219, 202, 'wx-storm-warning', 3),   -- marine
    (219, 203, 'wx-storm-watch', 2),   -- marine
    (219, 204, 'wx-small-craft-advisory', 1),   -- marine
    (219, 205, 'wx-high-seas', 1),   -- marine
    (219, 206, 'wx-high-seas', 4),   -- marine
    (220, 201, 'wx-avalanche-warning', 3),   -- avalanche
    (220, 202, 'wx-avalanche-warning', 3),   -- avalanche
    (220, 203, 'wx-avalanche-warning', 2),   -- avalanche
    (220, 204, 'wx-avalanche-warning', 1),   -- avalanche
    (220, 205, 'wx-avalanche-warning', 1),   -- avalanche
    (220, 206, 'wx-avalanche-warning', 4),   -- avalanche
    (221, 201, 'wx-civil-emergency', 3),   -- civil_emergency
    (221, 202, 'wx-civil-emergency', 3),   -- civil_emergency
    (221, 203, 'wx-civil-emergency', 2),   -- civil_emergency
    (221, 204, 'wx-civil-emergency', 1),   -- civil_emergency
    (221, 205, 'wx-civil-emergency', 1),   -- civil_emergency
    (221, 206, 'wx-civil-emergency', 4),   -- civil_emergency
    (222, 201, 'wx-test', 3),   -- test
    (222, 202, 'wx-test', 3),   -- test
    (222, 203, 'wx-test', 2),   -- test
    (222, 204, 'wx-test', 1),   -- test
    (222, 205, 'wx-test', 1),   -- test
    (222, 206, 'wx-test', 4),   -- test
    (223, 201, 'wx-general', 3),   -- general
    (223, 202, 'wx-general', 3),   -- general
    (223, 203, 'wx-general', 2),   -- general
    (223, 204, 'wx-general-adivisory', 1),   -- general
    (223, 205, 'wx-general', 1),   -- general
    (223, 206, 'wx-general', 4),   -- general
    (NULL, 201, 'wx-weather', 3),   -- level fallback
    (NULL, 202, 'wx-weather', 3),   -- level fallback
    (NULL, 203, 'wx-weather', 2),   -- level fallback
    (NULL, 204, 'wx-weather', 1),   -- level fallback
    (NULL, 205, 'wx-weather', 1),   -- level fallback
    (NULL, 206, 'wx-weather', 4),   -- level fallback
    (NULL, NULL, 'wx-weather', 4);   -- category fallback

DO $$
DECLARE
    problems text;
    created integer;
BEGIN
    SELECT string_agg(p, '; ' ORDER BY p) INTO problems FROM (
        SELECT DISTINCT 'icon ' || s."IconCode" || ' is not in the library' AS p
        FROM wx_slot s WHERE NOT EXISTS (SELECT 1 FROM map_icon i WHERE i."Code" = s."IconCode")
        UNION
        SELECT DISTINCT 'icon ' || s."IconCode" || ' has no file in colour ' || s."ColorId"
        FROM wx_slot s JOIN map_icon i ON i."Code" = s."IconCode"
        WHERE NOT EXISTS (SELECT 1 FROM map_icon_file f WHERE f."IconId" = i."Id" AND f."ColorId" = s."ColorId")
    ) x;
    IF problems IS NOT NULL THEN
        RAISE EXCEPTION 'Weather defaults not written: %', problems;
    END IF;

    WITH todo AS (
        SELECT s."KindId", s."StateId", s."IconCode", s."ColorId", i."Id" AS "IconId"
        FROM wx_slot s JOIN map_icon i ON i."Code" = s."IconCode"
        WHERE NOT EXISTS (
            SELECT 1 FROM map_icon_assignment a
            WHERE a."CompanyId" IS NULL AND a."CategoryId" = 3
              AND COALESCE(a."KindId"::integer, 0) = COALESCE(s."KindId"::integer, 0)
              AND COALESCE(a."StateId"::integer, 0) = COALESCE(s."StateId"::integer, 0))
    ), ins AS (
        INSERT INTO map_icon_assignment ("CompanyId", "CategoryId", "KindId", "StateId", "IconId", "ColorId")
        SELECT NULL, 3, t."KindId", t."StateId", t."IconId", t."ColorId" FROM todo t
        RETURNING "Id", "KindId", "StateId", "IconId", "ColorId"
    )
    INSERT INTO map_icon_change_log ("CreationDate", "ActionId", "IconId", "ColorId", "AssignmentId", "Details")
    SELECT now(), 9, ins."IconId", ins."ColorId", ins."Id",
           jsonb_build_object('CategoryId', 3, 'KindId', ins."KindId", 'StateId', ins."StateId", 'iconCode', t."IconCode", 'seeded', true)
    FROM ins JOIN todo t
      ON COALESCE(t."KindId"::integer, 0) = COALESCE(ins."KindId"::integer, 0)
     AND COALESCE(t."StateId"::integer, 0) = COALESCE(ins."StateId"::integer, 0);
    GET DIAGNOSTICS created = ROW_COUNT;

    IF created > 0 THEN
        UPDATE map_icon_config_version SET "Version" = "Version" + 1, "LatestUpdate" = now() WHERE "CompanyId" IS NULL;
        IF NOT FOUND THEN
            INSERT INTO map_icon_config_version ("CompanyId", "Version") VALUES (NULL, 1);
        END IF;
    END IF;
    RAISE NOTICE 'Weather defaults created: %', created;
END $$;

COMMIT;
