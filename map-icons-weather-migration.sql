START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (201, 3, 'tornado', 'Tornado', 1);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (202, 3, 'severe_thunderstorm', 'Severe Thunderstorm', 2);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (203, 3, 'lightning', 'Lightning', 3);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (204, 3, 'rain', 'Rain', 4);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (205, 3, 'flood', 'Flood', 5);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (206, 3, 'winter_storm', 'Winter Storm / Snow & Ice', 6);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (207, 3, 'freeze', 'Freeze / Frost', 7);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (208, 3, 'cold', 'Cold', 8);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (209, 3, 'heat', 'Heat', 9);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (210, 3, 'wind', 'Wind', 10);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (211, 3, 'fog', 'Fog', 11);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (212, 3, 'dust', 'Dust', 12);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (213, 3, 'smoke', 'Smoke / Air Quality', 13);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (214, 3, 'fire', 'Fire', 14);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (215, 3, 'hurricane', 'Hurricane / Tropical', 15);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (216, 3, 'storm_surge', 'Storm Surge', 16);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (217, 3, 'tsunami', 'Tsunami', 17);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (218, 3, 'high_surf', 'High Surf / Rip Current', 18);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (219, 3, 'marine', 'Marine', 19);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (220, 3, 'avalanche', 'Avalanche', 20);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (221, 3, 'civil_emergency', 'Civil Emergency', 21);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (222, 3, 'test', 'Test', 22);
    INSERT INTO map_icon_kind ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (223, 3, 'general', 'General', 23);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    INSERT INTO map_icon_state ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (201, 3, 'emergency', 'Emergency', 1);
    INSERT INTO map_icon_state ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (202, 3, 'warning', 'Warning', 2);
    INSERT INTO map_icon_state ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (203, 3, 'watch', 'Watch', 3);
    INSERT INTO map_icon_state ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (204, 3, 'advisory', 'Advisory', 4);
    INSERT INTO map_icon_state ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (205, 3, 'statement', 'Statement', 5);
    INSERT INTO map_icon_state ("Id", "CategoryId", "Key", "Name", "SortOrder")
    VALUES (206, 3, 'other', 'Other', 6);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 201
    WHERE "Id" = 1;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 202
    WHERE "Id" = 2;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 203
    WHERE "Id" = 3;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 204
    WHERE "Id" = 4;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 205
    WHERE "Id" = 5;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 206
    WHERE "Id" = 6;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 207
    WHERE "Id" = 7;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 208
    WHERE "Id" = 8;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 209
    WHERE "Id" = 9;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 210
    WHERE "Id" = 10;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 211
    WHERE "Id" = 11;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 212
    WHERE "Id" = 12;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 213
    WHERE "Id" = 13;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 214
    WHERE "Id" = 14;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 215
    WHERE "Id" = 15;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 216
    WHERE "Id" = 16;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 217
    WHERE "Id" = 17;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 218
    WHERE "Id" = 18;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 219
    WHERE "Id" = 19;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 220
    WHERE "Id" = 20;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 221
    WHERE "Id" = 21;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 222
    WHERE "Id" = 22;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    UPDATE weather_alert_event_kind SET "MapIconKindId" = 223
    WHERE "Id" = 23;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221093744_MapIconsWeatherCatalog') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261221093744_MapIconsWeatherCatalog', '10.0.13');
    END IF;
END $EF$;
COMMIT;

