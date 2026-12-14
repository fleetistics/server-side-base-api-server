START TRANSACTION;
ALTER TABLE map_icon_file ADD "LibraryFileKey" character varying(80);

ALTER TABLE map_icon_file ADD "LibraryOriginalFileName" character varying(260);

ALTER TABLE map_icon_file ADD "LibraryPreviewKey" character varying(80);

UPDATE map_icon_file SET "LibraryFileKey" = "FileKey", "LibraryPreviewKey" = "PreviewKey", "LibraryOriginalFileName" = "OriginalFileName" WHERE "Version" = 1;

INSERT INTO map_icon_change_action ("Id", "Name")
VALUES (11, 'Files reset to library');

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261213144613_MapIconFileOriginal', '10.0.13');

COMMIT;

