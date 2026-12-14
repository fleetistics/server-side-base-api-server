# Map icons: specification for review

## 1. Purpose

The company map (see `companyMapContext_spec.md` and the portal's `companyMapContext_client_spec.md`) draws every asset, phone and alert as a marker. Today the marker is a code-drawn dot. This spec replaces it with **icons from a library kept in the database**, which the portal owner maintains and each customer can re-assign for their own map.

Two separate things:

1. **The library**: icons (SVG files), each in four colours, grouped in sections. Edited by the portal owner (the "Library" tab of the customer's Map Icons design).
2. **The assignments**: which icon and colour is drawn for a *category, kind and state* (for example Assets, Truck, Idle). The portal owner sets the platform defaults; a customer overrides them for their company.

Out of scope for version 1: weather and alert-area content itself (only the slots for it), uploads by customers, the mobile apps' map (they draw `react-native-svg` views today), per-company icon sizes, and the "Find & replace" tab of the design.

## 2. Facts this design rests on

Read from the code and the earlier spikes. Check them again if they change.

- **Customer design:** 296 icons in 5 sections (Weather 88, Assets 39, Alerts 48, Road/HOS/other 46, Map controls & app 75). Each icon has **four colour variants** (Blue, Orange, Red, Black), so about 1,184 SVG files of 65 x 65. The "Edit icon" popup has: name, section, search tags, per-colour download and replace, "Hide from library", and "From your upload: <file name>". Admin tabs: Library, Find & replace, Map defaults, Change log; an "Edited or replaced" counter.
- **The real pack** (`Map Icons.zip`, checked 12 Dec, 2,383 entries, 34 MB expanded): `index.csv` (columns `id,name,section,source,original_file,color,svg,png`), `SVG/<section>/<id>-<color>.svg` and `PNG/<section>/<id>-<color>.png` (130 x 130 previews, up to 17 KB), 296 icons x 4 colours, every icon has all four. Stable ids: `up-<slug>` (172, uploaded earlier by the customer), `wx-<slug>` (88 weather) and `cc-<slug>` (36, designed by the portal team, no original file). Colours: blue `#1565c0`, orange `#ef7d00`, red `#d32f2f`, black `#111111`. No script, event handler or external reference in any file.
- **What the pack does that a strict rule would reject:** 1,040 of the 1,184 SVGs have `width="65" height="65"` but `viewBox="0 0 51.75 51.749998"` (only 144 use `0 0 65 65`); 72 files (18 icons) embed a PNG as a `data:image/png;base64` `<image>` and recolour it with `<filter><feColorMatrix>`, up to 741 KB; 3 icons (`cc-panic`, `cc-stop-sign`, `cc-speed-limit`) contain `<text>` in Arial; masks, gradients, `clip-rule`, `fill-rule` and `xmlns:xlink` are everywhere. Section 7.3 is written from this.
- **Names are not unique:** "Lightening" appears twice in Weather and "Hazmat" and "Road Closure" appear in two sections, so the stable `id` (the new `Code`) is the key, not the name.
- **Asset kinds** come from `GpsAssetType`: Phone 1, Car 2, Pickup 3, Truck 4, Van 5, Bus 6, Motorcycle 7, Trailer 8, Equipment 9, Other 10. **Asset states** the client already derives: Moving, Idle, Parked, Offline (Offline from the age of `LatestUpdate`, default 900 s).
- **Asset alerts** for now: low battery and engine fault. They are not asset states: an asset can be driving and have a low battery. They are drawn as a badge above the pill (client spec 9.13).
- **Spike results** (`C:\tmp\map-spike`, client spec 9.11 to 9.13): file icons rasterize at the screen's pixel ratio; the marker sits on the position (anchor = centre), the heading arrow orbits it, the pill sits above it, the alert badge above the pill. Only the icons in use are rasterized (about 36), not the library.
- **Mobile apps** draw markers with `react-native-svg` (checked in `client-side-base-app` and `blt-client-side-app`), so SVG works there and PNG is not required now. `PreviewKey` stays nullable and PNG is decided when the mobile map work starts.
- **Postgres:** the test fixture runs `postgis/postgis:16`. The dev database is older than PostgreSQL 15 (it rejected `NULLS NOT DISTINCT` on 12 Dec), so the two "one row per slot" unique indexes are expression indexes with `COALESCE`, created by hand in the migration (see 4.3 and 13.13); they work on every version.
- **Portal owner** is `Menu:SuperUserIds` (the existing config list used by the menu editor). A customer's company admin is whoever the menu editor treats as company admin (`CompanyLevelRules`); the exact rule is open point 1.
- **Uploads** elsewhere use `IFormFile` with `[RequestSizeLimit]` (`MediaController`, `ClientLogController`) and a configured folder (`MediaSettings:UploadFolder`).
- Dev databases have `Database:MigrateOnStartup` false: migrations are applied by hand.

## 3. Decisions

| # | Decision | Why |
|---|---|---|
| 1 | Library and assignments are separate tables. | The library is edited rarely by one person; assignments are edited by every customer. |
| 2 | The assignment slot is **category + kind (nullable) + state (nullable)**, plus a nullable company. | Customers choose icons "for different causes". Weather kinds and states can come from the alert itself, so they must be data, not code. |
| 3 | Colour belongs to the assignment, not to the icon. | The customer chooses icon and colour together. |
| 4 | **Company rows beat platform rows regardless of specificity.** | Agreed with the customer-facing design: a company's choice must never be hidden by a more specific platform default. |
| 5 | Asset alerts are a category of their own ("Asset alert"), assigned through the same table. | One mechanism for everything; the badge is just another assignment. |
| 6 | Cluster ring colours are a fixed rule in client code, using the hex values of the colour table. | Independent of the colours a customer picks for icons. Not part of this spec. |
| 7 | Files are stored in a server folder behind a small interface; the database holds only a **content-hash file key**. | A folder now, object storage later, no change in the schema. |
| 8 | Only the portal owner uploads or replaces files. Customers pick from the library. | Uploaded SVG is an attack surface; one trusted uploader keeps it small. |
| 9 | The client gets **one effective config** for its company and rasterizes only the icons in use. | 1,184 files must never be fetched for a map. |

## 4. Tables

Names are snake_case like the existing ones. Every table has a `LatestUpdate` set by the database (`now()` default and the existing update trigger pattern).

**As built** (12 Dec, `db-model/migration/MapIcons/`, `main-database/DatabaseContext/migration/MainDatabaseContext.MapIcons.cs`, migration `20261212113722_MapIcons`, not applied anywhere): the tables follow `ai-rules/db-structure.md`, so every table has the prefix `map_icon` (`map_icon_category`, `map_icon_kind`, `map_icon_state` and so on), every table has `int Id` (a `long` for the change log) and `LatestUpdate` (its trigger is added by the migration generator), and the lookups are ref tables seeded in the migration with `HasData`: `map_icon_status` (Active, Hidden), `map_icon_source` (Upload, Designed), `map_icon_section`, `map_icon_color`, `map_icon_category`, `map_icon_kind`, `map_icon_state` and `map_icon_change_action`. The column lists below are the design; where they differ (names such as `SourceId`, `EditedDate`, `CreationDate`, `UploadDate`), the entity classes are right. Kind and state ids: assets use the numbers of `GpsAssetType` for kinds (1 to 10), the alert kinds are 101 and 102, and the asset states are 1 to 4. An assignment's `(KindId, CategoryId)` and `(StateId, CategoryId)` are composite foreign keys, so a kind or state of another category is refused by the database. The unique slot index and the config version index use `NULLS NOT DISTINCT`, which needs PostgreSQL 15 or later.

### 4.1 Library

**Revision 2 (13 Dec): no sections, no sources.** The library is grouped by **category** (`map_icon_category`) instead of a separate section table, and `map_icon_source` is gone (every icon is an upload; there is no icon editor that designs icons). Categories are now five: Weather (3), Assets (1), Alerts (2, key `asset_alert`, the badge category), "Road, HOS & other" (4, key `road`) and "Map controls & app" (5, key `controls`), ordered by `SortOrder` (weather, assets, alerts, road, controls). `IconSize`, `AnchorX` and `AnchorY` are **nullable**: a category with no size (`road`, `controls`) is only a group of the library, is not drawn on the map, has no kinds or states, is left out of the icon configuration, and refuses assignments (400 `Invalid`, field `Category`). The pack's `section` column is read as the category (Alerts becomes `asset_alert`); the `source` column is ignored and may be missing. The change action 5 is now "Moved to another category". Wherever this spec still says section or source below, read it so. The first-version migrations (`20261212113722_MapIcons`, `20261212145055_MapIconNameCollation`) were replaced by one, `20261213131054_MapIcons` (11 tables).

**`map_icon_color`**: `Id`, `Key`, `Name`, `Hex`, `SortOrder`. Seeded: Blue `#1565c0`, Orange `#ef7d00`, Red `#d32f2f`, Black `#111111` (from the pack's README).

**`map_icon`**

| Column | Type | Notes |
|---|---|---|
| Id | int | key |
| Code | text | **stable string id, unique**: the pack's `up-...`, `wx-...`, `cc-...`; for a new upload the server generates `up-<slug>`. The importer matches on it. |
| Name | text | display name, required, **not unique** |
| CategoryId | smallint | FK `map_icon_category`: the group the icon is shown under (revision 2; was SectionId) |
| Tags | text | space-separated search tags |
| StatusId | int | 1 Active, 2 Hidden |
| CreationDate | timestamptz | UTC, set once on insert |
| EditedDate | timestamptz null | set when edited or replaced after import; drives the "Edited or replaced" counter |
| LatestUpdate | timestamptz | |

Hidden icons stay available to the assignments that already use them (they keep drawing); they only disappear from the picker.

**`map_icon_file`**: one row per icon and colour.

| Column | Type | Notes |
|---|---|---|
| Id | int | key |
| IconId, ColorId | int, smallint | unique together (`UX_map_icon_file_icon_color`) |
| FileKey | text | `<sha256 hex>.svg`, the name in the storage folder |
| OriginalFileName | text | shown as "From your upload" |
| PreviewKey | text null | `<sha256 hex>.png`, the 130 x 130 preview. The pack supplies one per file and the importer stores it, so the library screen can show thumbnails instead of loading 1,184 SVGs (some are 700 KB). Null after a replace until regenerated (open point 4); the screen then falls back to the SVG. |
| Version | int | starts at 1, +1 on every replace |
| UploadDate, UploadedByUserId | | when and by whom; the user is null for an import |
| LibraryFileKey, LibraryPreviewKey, LibraryOriginalFileName | text null | what the colour was when the library brought it in (a pack import, or the creation of the icon); **"Reset to library"** puts them back. A pack import moves them to the pack's files, since the pack is the library's source of truth. Null where unknown (a colour replaced before this was recorded), which cannot be reset. A colour is "replaced" when `LibraryFileKey` is set and differs from `FileKey`. Added by migration `MapIconFileOriginal`, which fills them from the current files of every colour with `Version` 1. |

The same bytes uploaded twice share one stored file (the key is the hash). A file is deleted from the folder only by a cleanup job when no row references its key.

### 4.2 Assignment dimensions

**`map_icon_category`**: `Id`, `Key`, `Name`, `IconSize` (css px, for example 32 for Assets), `AnchorX`, `AnchorY` (default 0.5 and 0.5). Seeded: Assets, AssetAlert, Weather. Weather is a slot only; its content is a later spec.

**`map_icon_kind`**: `Id`, `CategoryId`, `Key`, `Name`, `SortOrder`, unique (`CategoryId`, `Key`). Seeded for Assets: Phone, Car, Pickup, Truck, Van, Bus, Motorcycle, Trailer, Equipment, Other (same numbers as `GpsAssetType` in `Key`: `phone`, `car` and so on). Seeded for AssetAlert: LowBattery, EngineFault.

**`map_icon_state`**: `Id`, `CategoryId`, `Key`, `Name`, `SortOrder`, unique (`CategoryId`, `Key`). Seeded for Assets: Moving, Idle, Parked, Offline. AssetAlert has none in version 1 (severity is optional later).

A category's kinds and states are rows, so a new category needs rows and no migration. A kind or state that arrives from data and is not in the catalog (a weather alert with a new type) simply has no row and falls through the chain in section 5.

### 4.3 Assignment

**`map_icon_assignment`**

| Column | Type | Notes |
|---|---|---|
| Id | int | key |
| CompanyId | int null | null = platform default |
| CategoryId | int | required |
| KindId | int null | null = any kind |
| StateId | int null | null = any state |
| IconId | int | FK `map_icon` |
| ColorId | int | FK `map_icon_color` |
| ParamsJson | jsonb null | optional overrides: `{ "size": 36, "anchor": [0.5, 1] }`, validated as in section 7.4; version 1 ignores it in the UI |
| UpdatedByUserId, LatestUpdate | | |

Constraints:
- **Uniqueness of the slot:** unique (`CompanyId`, `CategoryId`, `KindId`, `StateId`) treating nulls as equal. On PG 15 or later: `NULLS NOT DISTINCT`. On older versions: a unique index on `(coalesce("CompanyId", 0), "CategoryId", coalesce("KindId", 0), coalesce("StateId", 0))`. The migration picks one after checking the version.
- `KindId` and `StateId`, when set, must belong to the same category (a check in the service; a composite FK `(KindId, CategoryId)` is possible and preferred).
- A customer's "reset to default" **deletes** their row. Deletion is not a problem here because the client always fetches the whole effective config (section 8.1), never a delta.

### 4.4 Change log and versions

**`map_icon_change_log`**: `Id` (bigint), `CreationDate`, `UserId`, `CompanyId` (null for platform changes), `ActionId` (`map_icon_change_action`), `IconId` null, `ColorId` null, `AssignmentId` null, `Details` jsonb. Actions: ImportPack, IconCreated, Renamed, Retagged, MovedSection, Hidden, Unhidden, FileReplaced, AssignmentSet, AssignmentReset. It feeds the "Change log" tab; it is append-only and never edited.

**`map_icon_config_version`**: one row per scope: `CompanyId` (null = the platform row), `Version` (bigint). Every write that changes what a company would draw bumps the right row **in the same transaction**: a library or platform-assignment change bumps the platform row, a company assignment change bumps that company's row. The effective version a client sees is the pair (platform, company) as the string `"{platform}.{company}"`; a company with no row counts as 0.

## 5. Resolution: which icon for a thing

Input: `CompanyId`, category, kind (may be unknown or null), state (may be null). First hit wins:

1. company, exact (kind and state)
2. company, kind only (state null)
3. company, state only (kind null)
4. company, category only
5. platform, exact
6. platform, kind only
7. platform, state only
8. platform, category only
9. **none**: the client draws its built-in dot (or nothing for a category that has no dot)

Rules:
- A company row of any specificity beats every platform row, because the whole company chain (1 to 4) is tried before the platform chain.
- An archived or missing icon never matches; the chain continues. A **Hidden** icon matches (section 4.1).
- Platform defaults seed 4 state rows (kind empty) and exact kind x state rows for 8 of the 10 asset kinds, so steps 5 to 8 matter for Motorcycle and Other (they use the state rows) and for kinds and states we haven't seen.
- The chain is a **pure function** over a list of rows. It exists twice, in the server (admin preview, section 8.4) and in the client (drawing). Both must pass the same fixture file of cases (`tests/MapIconResolution.fixture.json`, section 12), so they can't drift.

## 6. Endpoints

All under `/api`, JSON unless noted, errors as `ProblemDetails` like the rest of the API. Dates are unix seconds, like the company map.

### 6.1 The caller's own config (portal and later mobile)

`GET /api/company/map-icons/config` (any active user of the company, like the map context)

Returns the **effective rows** for the caller's company, the files they need, and the version. The server does no resolution; the client runs section 5.

```
{
  "ConfigVersion": "12.3",
  "Categories": [ { "Key": "assets", "IconSize": 32, "AnchorX": 0.5, "AnchorY": 0.5 }, ... ],
  "Rows": [
    { "Scope": "company",  "Category": "assets", "Kind": "truck", "State": null,
      "IconId": 17, "ColorKey": "orange", "FileUrl": "https://files.example.com/media/map-icons/ab12...e9.svg", "FileVersion": 2, "Params": null },
    { "Scope": "platform", "Category": "assets", "Kind": "truck", "State": "moving", ... }
  ]
}
```

- `Rows` contains the company's rows and all platform rows. `Scope` is how the client applies rule 4 of section 3.
- Only icons that appear in a row are in the response; nothing else of the library is sent.
- `ETag` is `ConfigVersion`; `If-None-Match` gets 304.
- `FileUrl` is an absolute URL made by the media rule (`Media:BaseUrl` + `map-icons/{key}`, `MapIconFileUrls` over `MediaUrlResolver`), so mobile apps and the portal build it like every other media URL. It contains the content hash, so a replaced file has a new URL.

### 6.2 Files

There is **no files endpoint**. The icon files sit in the `map-icons` subfolder of the media folder (`Media:UploadFolder`) and are served by whatever serves the media folder at `Media:BaseUrl`: Kestrel's static files at `/media` in Development, the web server in production. They are anonymous like all media (the names are unguessable hashes and the files are not secret). The names are validated by `MapIconFileKey` before any path is built, as in 7.1.

What the serving side should add for the `map-icons` path, since this repo does not control it in production: `Cache-Control: public, max-age=31536000, immutable` (a name is a content hash, so it never changes), `X-Content-Type-Options: nosniff`, and for `.svg` `Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'`. Without them everything still works: the files are cleaned by the sanitizer before they are stored, and the config's `ConfigVersion` drives refetching; the headers only make caching and defence in depth better. **As built (13 Dec):** the map needs one more header, `Access-Control-Allow-Origin`, because it reads every icon into a canvas and a browser allows that only for an image whose server says the page's origin may. The `/media` static files are served before `UseCors`, so they never got it, and every icon fell back to the dot (the browser showed "CORS Missing Allow Origin"). `Program.cs` now passes `OnPrepareResponse` to the media `UseStaticFiles` (Development only, where `/media` is served by Kestrel), which calls `MapIconMediaHeaders.Apply`: for a path under `/media/map-icons` it sets the three headers above and `Vary: Origin`, and echoes the request's `Origin` as `Access-Control-Allow-Origin` only when it equals one of `Cors:AllowedOrigins` (the same list as the API's CORS policy, trailing slash removed, compared exactly: no pattern, no case folding, no wildcard). Other media files and other paths are untouched. Tested without a server (`MapIconMediaHeadersTests`, 16 cases); NOT tested through the real static-file middleware, because the test host runs as `Testing` where `/media` is not served. In production whoever serves `/media` still has to send the same headers for that path.

### 6.3 Catalog (any signed-in user)

`GET /api/map-icons/catalog`: sections, colours, categories, kinds and states with their ids and keys. Small and cacheable. The assignment screen and the library screen both use it.

### 6.4 Library (portal owner only)

- `GET /api/map-icons?includeHidden=true`: all icons with their four files (colour, `FileUrl`, `FileVersion`, `OriginalFileName`), `EditedDate`. About 300 rows; the client filters and searches. Also returns the "edited or replaced" count.
- `GET /api/map-icons/{id}`: one icon.
- `POST /api/map-icons` (multipart: `Name`, `CategoryId`, `Tags`, one SVG per colour `FileBlue`, `FileOrange`, `FileRed`, `FileBlack`): creates an icon from an upload. **All four files are required** (open point 3).
- `PATCH /api/map-icons/{id}`: `Name`, `CategoryId`, `Tags`, `StatusId` (all optional). Renaming to an existing name in the category is 409.
- `PUT /api/map-icons/{id}/files/{colorKey}` (multipart `File`): replaces one colour. Bumps `Version`, sets `EditedDate`, writes the change log. The old stored file stays until the cleanup job.
- `POST /api/map-icons/{id}/files/reset` (no body): **reset to library.** Puts every colour of the icon that was replaced (`ReplacedFromLibrary`) back to its `Library*` file, preview and original name, bumps `Version` (reset counts as a change), clears `EditedDate` (a rename or a tag change is not undone and keeps no mark), writes one change log entry per colour (`FilesReset`, action 11, details `{from, to}`) and bumps the configuration version once. Colours that were not replaced, or have no recorded original, are left alone. Nothing to reset is 200 with the icon unchanged. 409 (`MapIconChanged`, with its own sentence) when an original file is no longer in the icon folder: it is looked for before anything changes, so a row never points at a missing file. Each file of the icon in the list and in the icon answer carries `ReplacedFromLibrary`.
- `GET /api/map-icons/{id}/files/{colorKey}/download`: the **stored, cleaned** SVG (the original upload is not kept) with `Content-Disposition: attachment`, named `<original name>-<colour>.svg`, plus `X-Content-Type-Options: nosniff` and a restrictive `Content-Security-Policy`.
- `POST /api/map-icons/import` (multipart zip, `DryRun` flag): bulk import of a pack in the layout of `Map Icons.zip`: **`index.csv` is the manifest** (one row per file; `id` becomes `Code`, `name`, `section`, `source`, `original_file`, `color`, `svg` and `png` are paths inside the zip). Files not listed in the manifest are ignored and reported. An icon is created or, if its `Code` exists, its changed files are replaced (compared by cleaned-content hash). A dry run returns what would be created, replaced or rejected, and changes nothing.

**As built (library endpoints).** `MapIconLibraryController`, `MapIconLibraryService`, DTOs in `Dto/`; plus `GET /api/map-icons/catalog` (any signed-in user: sections, colours with hex, categories with size and anchor, kinds, states).
- **Multipart is a deliberate exception** to the project rule that new endpoints take JSON only: create, replace and import are multipart (an SVG could travel as text, but the pack is about 23 MB). Request limits: create 5 MiB, replace 2 MiB, import pack limit + 1 MiB.
- **Owner:** user ids in `Menu:SuperUserIds` (`IMapIconPortalOwner`); anyone else gets 403 `NotAllowed` from every endpoint except the catalog.
- **Errors:** 404 `MapIconNotFound` / `MapIconColorNotFound`; 400 `Invalid` with `errors` per field (`FileRed`, `CategoryId`, `Name`, ...) and `MapIconPackRefused`; 409 `NameTaken` (field `Name`) and `MapIconChanged`; 503 `MapIconStorageUnavailable`.
- **Names:** unique within a section, compared without letter case (the `Name` column uses the `case_insensitive` collation, migration `MapIconNameCollation`); checked only when the name or section changes, because the pack itself has same-section duplicates. Codes of uploads are `up-<slug>`, with `-2`, `-3` when taken.
- **Version bumps:** only a file replace (and the import) bumps the platform configuration version. A create, rename, retag, move or hide does not change what anyone draws.
- **Replacing the same drawing** changes nothing. A replace clears the preview key and keeps the old stored file.
- **Null properties** are left out of the JSON, so a missing `PreviewUrl` or `EditedDate` means null.

### 6.5 Assignments

- `GET /api/map-icons/assignments?scope=platform` (portal owner) or `scope=company` (the caller's company admin): the rows of that scope.
- `PUT /api/map-icons/assignments`: upsert by slot. Body: `Scope`, `Category`, `Kind`, `State`, `IconId`, `ColorKey`. Platform scope needs the portal owner; company scope needs a company admin and uses the caller's own `CompanyId` (never a company id from the body). The icon must exist and be Active (a Hidden icon is refused for new assignments).
- `DELETE /api/map-icons/assignments/{id}`: company scope = "reset to default" (only the caller's own rows); platform scope = portal owner.
- `GET /api/map-icons/resolve?category=assets&kind=truck&state=idle`: runs section 5 for the caller's company and returns the chosen row and where it came from. Used by the admin screen to show what the map will draw, and by tests.

**As built (assignments).** `MapIconAssignmentController`, `MapIconAssignmentService`, the pure `MapIconResolver`, DTOs in `Dto/MapIconAssignmentDtos.cs`.
- **Keys, not ids, in the request:** `PUT` takes `Scope` (`platform` or `company`), `Category`, `Kind`, `State` (keys from the catalog; kind and state optional), `IconId`, `ColorKey`. `ParamsJson` is not accepted yet.
- **Set is an upsert** by slot within the caller's scope and answers 200 with the row (both for a new and a changed row). Choosing what the slot already has writes nothing: no log row, no version bump. A kind or state of another category, an unknown key, a **Hidden** icon, or an icon without a file in that colour is 400 with the field named.
- **Scopes:** platform rows need the portal owner (403 otherwise); company rows use the caller's own `CompanyId` (the body has no company field) and an Active member of it.
- **Delete:** a company's own row is "reset to default" (204); a platform row needs the portal owner (403 for others); **another company's row is 404 for everybody**, even the portal owner (the owner manages the platform's rows, not a company's).
- **Versions and log:** every set or delete bumps the platform version (platform rows) or the company's version (company rows) in the same transaction as the write, and writes an `AssignmentSet` or `AssignmentReset` row with the company; a reset keeps its slot in `Details` because the row is gone.
- **Resolve:** `GET /api/map-icons/resolve?category=&kind=&state=` for the caller's company returns `Found`, the `Step` (1 to 8) and the row; an unknown kind or state is treated as none (the map asks about things it has met), an unknown category is 400.
- **Shared fixture:** `tests/MapIconResolution.fixture.json` holds 16 cases covering every step and the no-match case; the server resolver passes it, and the portal's resolver must too.

**As built (config).** `MapIconConfigController`, `MapIconConfigService`, `Dto/MapIconConfigDto.cs`; `MapIconConfigVersions.GetAsync` reads the version pair.
- **Version:** `"{platform}.{company}"`, a scope without a row counts as 0 (`"0.0"` before anything is configured). It is the `ETag` (quoted); the response also carries `Cache-Control: private, no-cache`, so the client always revalidates, which costs one small read.
- **304:** `If-None-Match` equal to the current version (weak prefix and quotes ignored) answers 304 with the `ETag` and no body, before the rows are read. A list of several values is not honoured and gets the configuration.
- **Rows:** the company's rows first, then the platform's (category, kind, state order). A row whose icon has no file in the chosen colour is left out so the client's chain falls through, and a Hidden icon is still sent (hiding only stops new choices). Another company's rows are never read into the answer.
- **Fields:** `Categories` (key, `IconSize`, `AnchorX`, `AnchorY`) and `Rows` (`Scope`, `Category`, `Kind`, `State`, `IconId`, `ColorKey`, `FileUrl`, `FileVersion`); `Params` is not sent yet because assignments carry no `ParamsJson`.
- **Access:** an Active user of the token's company (403 `NotAllowed` otherwise).

### 6.6 Change log (portal owner; a company admin sees only the company's own entries)

`GET /api/map-icons/change-log?skip=&take=&iconId=`: newest first, with user names.

**As built (change log).** `MapIconChangeLogController`, `MapIconChangeLogService`, `Dto/MapIconChangeLogDtos.cs`.
- **Who sees what:** the portal owner sees every entry (library, platform and every company). An Active user of a company sees only the entries whose `CompanyId` is their own company, that is, their company's assignment changes and resets; the library's and the platform's entries never reach them. Anybody else is 403 `NotAllowed` (the token's company claim alone is not enough).
- **Paging:** `skip` (0 or more, default 0), `take` (1 to 200, default 50) and `iconId`; out of range is 400 `Invalid` naming `skip` or `take`. The answer is `{ Total, Items }`: `Total` counts every entry under the same filter, so a screen can page; newest first (`CreationDate`, then `Id`, descending).
- **Entry:** `Id`, `CreationDate` (unix seconds like every date in this API), `UserId` and `UserName` (display name now, empty if none), `CompanyId` and `CompanyName`, `ActionId` and `Action` (the catalog's readable name, for example "File replaced"), `IconId`, `IconCode`, `IconName`, `ColorKey`, `AssignmentId` (null after a reset, the slot is then in `Details`) and `Details`, the JSON the action recorded, returned as a JSON value, not an escaped string.

### 6.7 Change to the company map context

Additive and optional: `CompanyMapContextRequest` gets `IconConfigVersion` (string, the version the client holds) and `CompanyMapContextDelta` gets `IconConfigVersion` (the current one). The client calls `GET /api/company/map-icons/config` only when the two differ. A missing request value counts as "different". No other map-context behaviour changes.

**As built (map context).** `CompanyMapContextRequest.IconConfigVersion` and `CompanyMapContextDelta.IconConfigVersion` exist; the delta always carries the current version (read before the data, so a change landing during the call comes again next time). A client that sends a version different from the current one gets an answer even when nothing else changed (the delta then holds only `IconConfigVersion` and the cursor); a client that omits the field is never forced into an answer, so existing clients are unaffected. The client sends back the version of its last fetched configuration, and fetches `GET /api/company/map-icons/config` when the delta's differs.

## 7. Files and validation

### 7.1 Storage

```
interface IMapIconFileStore {
    Task PutAsync(string fileKey, Stream content, CancellationToken ct);   // idempotent: same key = same bytes
    Task<Stream?> OpenReadAsync(string fileKey, CancellationToken ct);
    Task<bool> ExistsAsync(string fileKey, CancellationToken ct);
    Task DeleteAsync(string fileKey, CancellationToken ct);
}
```

Version 1: `FolderMapIconFileStore`, folder from `MapIcons:Folder` when set, else the `map-icons` subfolder of `Media:UploadFolder` (created on first use; with neither the icon endpoints answer 503 and the rest of the API is unaffected). The file path is built from a validated key only, then checked to stay inside the folder (the same containment check as `MediaInboundProcessor`).

Writes go to a temporary name and are renamed, so a crash never leaves a half-written file under a real key.

**As built** (`MapIconFileStore.cs`, `api_server.MapIcons`): `IMapIconFileStore` has `PutAsync(fileKey, bytes)`, `OpenReadAsync`, `ExistsAsync` and `DeleteAsync`, and `FolderMapIconFileStore` implements it over the folder in `MapIcons:Folder` (registered in `DiHelper.cs` together with the sanitizer; `MapIconsOptions.Resolve` gives the folder: `MapIcons:Folder`, else `{Media:UploadFolder}/map-icons`; `MapIconFileUrls` makes the absolute URL by the media rule). `MapIconFileKey` is the one place that decides what a key looks like (`^[0-9a-f]{64}\.(svg|png)$`) and builds it from a content. Differences from the sketch above: `PutAsync` **checks that the key is the hash of the content** and refuses otherwise, so a key can never stand for other bytes; a bad key on read, exists or delete returns null or false without touching the disk, while on `PutAsync` it throws; a file of the wrong size under a real key is replaced, and a file of the right size is left alone; reading never blocks a replace or a delete (shared file access); with no folder configured every call throws `InvalidOperationException` (the endpoints will turn that into 503). Stale `*.tmp` files left by a crash in the middle of a write are not cleaned up yet; the cleanup job of open point 8 should also remove temporary files older than a day.

### 7.2 Upload limits

- Request size limit **1 MB per SVG** (the pack's largest is 741 KB, 4 files are over 512 KB); 256 KB per PNG preview (the pack's are under 20 KB). Zip import: 64 MB compressed, **at most 5,000 entries** (the pack has 2,383), each entry limited to the limits above, total expanded size limited to 256 MB (the pack is 34 MB), as the zip bomb guard.
- Only `index.csv`, `.svg` and `.png` entries are read from a zip; everything else is reported and skipped. Entry names are never used as paths.

### 7.3 SVG sanitizing

An SVG can carry script, external references and event handlers, so every uploaded file is **parsed and rewritten**, never stored as received.

- Parsed as XML with DTD processing prohibited and no external resolver (no XXE, no entity expansion).
- Root must be `svg`, with **`width` and `height` both 65** (all 1,184 pack files). The `viewBox` is **not** required to be `0 0 65 65`: it must be four numbers with a positive, roughly square size (the pack's `0 0 51.75 51.749998` is accepted), and `preserveAspectRatio` is kept.
- **Allowed elements** (allow list, written from the pack plus the common safe set): `svg g path circle ellipse rect line polyline polygon text defs linearGradient radialGradient stop clipPath mask filter feColorMatrix image title desc use` (`use` only with a `#fragment` reference).
- **Allowed attributes**: presentation and geometry attributes only (`d fill fill-opacity fill-rule clip-rule stroke stroke-* opacity transform points cx cy r rx ry x y width height x1 y1 x2 y2 offset stop-color stop-opacity gradientUnits gradientTransform clip-path mask maskUnits filter color-interpolation-filters values id class viewBox preserveAspectRatio version zoomAndPan xmlns xmlns:xlink text-anchor font-family font-size font-weight`, and `style` limited to the same properties). `values` is accepted only on `feColorMatrix`, and `filter` only as `url(#local-id)`.
- **`image` is allowed only with an embedded raster:** `href` or `xlink:href` must be `data:image/png;base64,...` (or `jpeg` or `webp`), the base64 must decode, and the decoded bytes must start with that format's signature. The pack's 18 raster icons need this. Any other `href` on an `image` (http, file, a relative path, `javascript:`, `data:image/svg+xml`) is rejected, because an SVG inside an SVG could carry its own content. An SVG shown through `<img>` cannot load anything external anyway, but nothing is relied on beyond the checks here.
- **Removed and listed** (the file is still accepted): `script`, `foreignObject`, `style` elements, `a`, `animate*`, `set` and a few embedding elements; elements and attributes of **another namespace** (Inkscape and similar editor markup); all `on*` attributes; and an `href` / `xlink:href` that is not `#id` (a web address, a file, `javascript:`, a data URI on anything but an `image`).
- **Rejected:** any other element or attribute that is not on the allow list; a `url(...)` that is not `url(#id)` of this file (in an attribute or a `style`), `javascript:` or `expression(` in a value; text outside `text`, `title` and `desc`; a `values` attribute outside `feColorMatrix`; a DOCTYPE; more than 50,000 elements or 100 levels of nesting. An invalid file never produces a "fixed" version.
- Output is re-serialized from the cleaned tree, so what is stored is what was checked. The **hash and the file key are computed from the cleaned bytes**.
- A file that fails is rejected with a list of reasons, never "fixed" silently beyond the removals above; the removals are listed in the response and the change log.

**As built** (`api-server/Controllers/migration/MapIcons/Services/SvgIconSanitizer.cs`, namespace `api_server.MapIcons`, `ISvgIconSanitizer`; not yet registered in `DiHelper.cs`, which comes with the importer): it returns the cleaned bytes, their SHA-256 file key, the errors, the removed items and a "has raster image" flag. Things the real pack showed: its generated ids often start with a digit (`url(#572b103491)`), so an id is any run of word characters, dots, colons and hyphens; path data (`d`, `points`, `values`) can exceed 2,000 characters and is bounded only by the 1 MB file limit; plain `stroke` is an attribute as well as `stroke-*`. Proof on the pack: all 1,184 SVGs are accepted with nothing removed, the 72 raster files are detected, sanitizing a cleaned file again gives identical bytes, and 36 files picked to cover raster, text, mask, gradient and filter icons render **pixel-identical** to their originals (260 px canvas, maximum channel difference 0).

The file is only ever served with the headers in 6.2 and loaded by the client as an image (`<img>` or an `Image()` that is drawn to a canvas), never inlined into the page, so scripts could not run even if one slipped through.

### 7.4 Params validation

`ParamsJson`: `size` 8 to 128, `anchor` two numbers in 0 to 1; anything else is rejected on write. The client also falls back to the category defaults for a bad value (as in the spike).

## 8. Authorization summary

| Action | Who |
|---|---|
| Read own company's config | any active user of the company; the files themselves are anonymous media files (open point 2) |
| Read the catalog | any signed-in user |
| Library read and edit, import, platform assignments, whole change log | portal owner (`Menu:SuperUserIds`) |
| Company assignments, own change log entries | company admin (open point 1) |

The company is always the caller's own `CompanyId`; no endpoint takes a company id from the client for a company-scope action. A portal owner who works as another company ("work as company") would act as that company only for company-scope calls, not for platform scope.

## 9. Seeding and import

**Importer as built** (`MapIconCsv.cs`, `MapIconPackReader.cs`, `MapIconPackImporter.cs`, `MapIconConfigVersions.cs`; registered in `DiHelper.cs`; no endpoint yet): `MapIconPackReader` reads and checks the zip without touching the database or the disk, `MapIconPackImporter` (`IMapIconPackImporter.ImportAsync(zip, dryRun, userId)`) stores the files and writes the rows.
- **Zip guards:** the end record is read first, so more than 5,000 entries (or a central directory over 4 MiB, or zip64) is refused before any entry is read; 64 MB zip, 256 MB expanded, 4 MB manifest, 5,000 manifest rows; every entry is read with a hard byte limit whatever the zip declares; a non-seekable stream is copied with the same limit; two entries with the same name, or a damaged zip, refuse the pack. Entry names that are absolute, hold `..`, `.`, a drive colon or control characters are never used and are listed as ignored.
- **Manifest:** `index.csv` is found at the shallowest level (two at the same level refuse the pack), read as strict UTF-8 with an optional BOM; columns `id name section source color svg` are required, `original_file` and `png` optional. Paths are relative to the manifest's folder and may not leave it. Section is accepted by display name or key (`Road, HOS & other` / `road`, `Map controls & app` / `controls`), source is `upload` or `designed`, an id is `[a-z0-9][a-z0-9_-]*` up to 100 characters.
- **Per icon, all or nothing:** wrong or disagreeing rows, a colour missing or listed twice, a missing entry, an oversize or refused SVG reject the whole icon with the reason and the other icons carry on. An unusable PNG preview only warns and leaves `PreviewKey` null; markup the sanitizer removed warns.
- **Existing icons:** matched by `Code`; only colour files whose cleaned hash differs (or that are missing) are replaced (`Version` + 1, `UploadDate`, `EditedDate` of the icon set); a different name or section in the pack is a warning and the library keeps its own. A preview that differs is updated without a version bump.
- **One transaction:** files are written first (idempotent, content-named), then icons, files, one `ImportPack` change log row (counts as JSON) and the platform config version + 1; when nothing changed there is no log row and no version bump. A dry run (works without a configured folder) compares the pack with the library and writes nothing.
- **Result:** created and replaced codes, unchanged count, rejected and warnings with codes, ignored entries (first 50 names and a count), or a single `Error` when the whole pack is refused. Not configured folder throws `MapIconStorageNotConfiguredException` for a real run.
- **Proof on the real pack:** 296 icons (260 upload, 36 designed; 88 / 39 / 48 / 46 / 75 by section, 3 duplicate display names), 1,184 files and previews, nothing rejected or warned; the stored files are exactly the distinct SVG and PNG keys; a second run reports 296 unchanged and adds no row, no log entry and no version.

1. **Migration** creates the tables and seeds the sections, colours, categories, kinds and states (section 4.2).
2. **The icon pack** (`Map Icons.zip`) is imported once through the import endpoint (6.4) or a one-off tool using the same code. The importer reads `index.csv`, sanitizes each SVG, stores SVG and PNG under their hash keys, and creates 296 icons with 4 files each (`Source` from the pack's `source` column). Idempotent by `Code`: a second run only adds new icons or replaces changed files. A file that the sanitizer rejects fails only its icon, and the whole run reports it; an icon is never imported with fewer than its four colours.
3. **Platform defaults** are seeded as complete exact combinations of the assets category (10 kinds x 4 states) and the two alert kinds, pointing at icons from the pack. Which icon for which cell is a content decision for the portal owner, so the seed assigns one neutral icon per state and the portal owner then adjusts it in the Map defaults tab. The pack has candidates for the assets (Car, Van, Bus, Pickup Truck, Box Truck, Bucket Truck, Semi Truck, Trailer, Forklift, Excavator, Bulldozer, Generator) and for states ("ASSET LOC, MOV", "IDLE", "Stopped Asset", "Stopped Asset, Idle", "NOT REPORTING"), plus nine "... Degrees G" direction icons that this design does not need (the heading arrow is drawn by the client).

**Platform defaults as built (approved list, 38 slots).** `MapIconDefaults.cs` holds the list, `IMapIconDefaultsSeeder` seeds it, `POST /api/map-icons/defaults/seed?dryRun=` (portal owner, `MapIconDefaultsController`) runs it. Icons are named by pack code and looked up after the import, so it is a step and not a fixed-id migration.
- **State rows** (Assets, kind empty): Moving `up-asset-loc-mov` blue, Idle `up-idle` orange, Parked `up-stopped-asset` red, Offline `up-not-reporting` black.
- **Kind rows** (kind wins over state): the vehicle icon of each kind in all four states, coloured by state (blue, orange, red, black): Phone `up-app-general-driver`, Car `cc-car`, Pickup `cc-pickup`, Truck `cc-box-truck`, Van `cc-van`, Bus `cc-bus`, Trailer `cc-trailer`, Equipment `cc-forklift`. Motorcycle and Other have no icon and fall back to the state rows.
- **Alert badges** (AssetAlert, state empty): Low battery `cc-low-battery` orange, Engine fault `cc-check-engine` red. Weather has no kinds yet, so nothing is seeded.
- **Behaviour:** a slot that already has a platform row is never changed (an owner's own choice stays, a deleted default is added back); a default whose icon, or colour file, is not in the library is reported in `Problems` and skipped, so it can be run again after an import; one `AssignmentSet` log row per added slot and one platform config version bump per run that adds anything; a dry run writes nothing. Run order: import the pack, then seed.
- **Open choices:** Parked in red may read as an alarm; Truck is Box Truck; Phone uses the Map controls "App -General- Driver" icon.

## 10. Indexes

- `map_icon`: unique (`Code`); (`CategoryId`, `Name`); (`StatusId`).
- `map_icon_file`: primary key (`IconId`, `ColorId`); unique-ish lookup by `FileKey`.
- `map_icon_assignment`: the slot unique index (4.3); (`CompanyId`) for the per-company read.
- `map_icon_change_log`: (`At` desc); (`CompanyId`, `At` desc); (`IconId`).
- `map_icon_config_version`: primary key on `CompanyId` (null allowed once: a partial unique index for the platform row).

## 11. Rollout order

1. Migration for the tables, with seeded catalogs (not applied to any shared database until you decide).
2. The file store, the SVG sanitizer, the resolver and their unit tests. Nothing public yet.
3. Library endpoints (no files endpoint: the media folder serves the files), with the sanitizer tests as the gate.
4. Import tool and the first import of your pack (a dry run first). **Importer and file store done; the endpoint (portal owner only) comes with the library endpoints.**
5. Assignment endpoints, the platform defaults seed and the config endpoint with `ETag`.
6. The additive `IconConfigVersion` fields on the map context.
7. Client: resolver, rasterizer, marker layer using the config (portal spec 9.11 to 9.13). Until then the map keeps its code-drawn dot.
8. Admin screens (library, defaults, change log) in the portal.

Each step is independently deployable; steps 1 to 6 change no existing behaviour.

## 12. Tests

Integration tests use the existing Docker fixture (PostgreSQL 16, real HTTP). Unit tests need no database.

**Resolver (unit and a shared fixture)**
- `tests/MapIconResolution.fixture.json`: cases of rows plus an input and the expected row id, used by the server tests and by the client's Vitest run. Cases: exact beats kind-only; kind-only beats state-only; state-only beats category-only; a **company category-only row beats a platform exact row**; unknown kind falls to state or category; a Hidden icon matches; no row gives none; the same list in a different order gives the same answer.

**Sanitizer (unit)**
- Accepts a plain valid icon and produces stable bytes (same input, same hash). Accepts an `image` with a real PNG data URI; rejects one whose bytes aren't a PNG, an `image` with an `http:` or relative `href`, and an `image` whose `data:` URI is `image/svg+xml`.
- Rejects or strips: `<script>`, `onload=`, `foreignObject`, `<image href="http://...">`, `xlink:href="javascript:..."`, `style` element with `url(http://...)`, an external DTD or entity (XXE), a billion-laughs file, a width or height other than 65, a `viewBox` that is not four numbers, a non-SVG root, a file over the size limit.
- Allows `url(#gradient)` and a local `use`.

**The real pack (integration, run only when the zip is available)**
- All 1,184 SVGs pass the sanitizer, and re-sanitizing the stored output gives the same hash. The 144 files with `viewBox="0 0 51.75 51.749998"`, the 72 raster files and the 12 files with `<text>` are accepted.
- A dry run reports 296 icons x 4 colours, 5 sections, 260 `upload` and 36 `designed`, and 3 duplicate display names that are all imported.
- A second run changes nothing. Corrupting one file in a copy of the zip fails only that icon.

**Library and files (integration)**
- Upload four files, get four stable `FileUrl`s; the same file uploaded twice shares one stored file.
- Replace one colour: `Version` +1, new `FileUrl`, old file still readable until cleanup, change log row written, `EditedDate` set, counter +1.
- Non-owner: 403 on every library, platform and import endpoint.
- Path traversal keys (`..%2f`, absolute paths, wrong length, uppercase, `.svg.exe`) return 404 and never open a file outside the folder.
- Zip import: a dry run changes nothing; a zip with a `../` entry, an oversize entry and too many entries is refused or skipped as specified.

**Assignments and config (integration)**
- A company row of a different specificity wins over a platform exact row, through `GET /resolve`.
- Company A's change never changes company B's `ConfigVersion` or config; a platform change changes both.
- "Reset to default" removes only the caller's row; a company admin cannot touch a platform row or another company's row, even when the body names another company.
- An assignment to a Hidden icon is refused; an existing one keeps being returned.
- `ETag` and `If-None-Match` give 304; a changed assignment gives a new version.
- The change is visible through the map context: `IconConfigVersion` in the delta changes after a write.

## 13. Open points

1. **Who is a company admin** for company-scope assignments? **Decided (as built): any Active user of the caller's company**, because the project's company screens (menu editor, company admin) have no endpoint role check by decision. The token's company claim alone is not enough: the user must be Active with `User.CompanyId` equal to it. A role check can be added later in one place (`MayAsync`).
2. **Files anonymous or authenticated?** Decided: anonymous, as all media files are, served from the media folder (see 6.2). The names are unguessable hashes and the files are not secret. Still open: who serves the media folder in production and whether the cache and content-security headers of 6.2 can be set there.
3. **New icons: four files, or one file recoloured?** This spec requires all four. Recolouring one SVG (replacing its fill) is possible for single-colour icons but would need rules for multi-colour ones.
4. **PNG previews after a replace.** The pack brings a preview per file. When the portal owner replaces a file, the preview is stale, so it is cleared. Regenerating it needs an SVG renderer on the server (a library such as Svg.Skia, not checked), or the browser can render and upload it. Until then the library falls back to the SVG.
5. **Embedded raster icons.** 18 icons are PNGs wrapped in SVG (recoloured with a colour-matrix filter). They are accepted as they are, but they don't scale like vector icons and are the largest files (up to 741 KB). Do we keep them, or ask for vector versions? The map draws about 36 icons, so a large file only matters if an assignment uses one.
6. **Phone states.** The library has "mobile user active" and "mobile user log off" icons. Are these the Phone kind's Moving/Parked states or a separate "Phone presence" kind?
7. **Per-company size and anchor** (`ParamsJson`): stored and validated now, but not editable in the UI in version 1. Keep it, or drop the column until needed?
8. **Cleanup of unreferenced files:** a nightly job, or only on request. Nothing is lost by waiting.
9. **Multiple API instances:** the design keeps no in-memory state (config is read from the database; the version rows are the only coordination), so several instances work. The folder store, however, needs a shared folder or object storage in that case.
10. **Text icons.** Three icons draw text in Arial (`SOS`, stop sign, speed limit). Drawn from a file the browser uses only system fonts, so the look can differ by device; if exact lettering matters those should have the text converted to paths.
11. **Which pack icon is the default for each kind.** The pack's truck icons (Box, Bucket, Semi) don't match `GpsAssetType` Truck 1:1, and it has no icons for Motorcycle, Equipment or Other. A content decision for the portal owner, with a neutral fallback in the seed.
12. **Duplicate display names** ("Lightening" twice in Weather; "Hazmat" and "Road Closure" in two sections). Imported as they are; the library screen could show the section next to the name, or the names could be fixed in the pack.
13. **PostgreSQL version. Settled (12 Dec).** The dev database is older than PostgreSQL 15: running the first migration script there failed on `NULLS NOT DISTINCT` (the script runs in one transaction, so nothing was changed). The slot and config-version unique indexes are now expression indexes, `(COALESCE("CompanyId", 0), "CategoryId", COALESCE("KindId", 0), COALESCE("StateId", 0))` and `(COALESCE("CompanyId", 0))`, written as SQL in the `MapIcons` migration because EF cannot model an expression index (ids start at 1, so 0 stands for a null). Because they are not in the EF model, `EnsureCreated` does not create them: `ApiFixture` creates the same two indexes after it, and has to stay in step with the migration. EF also now adds its ordinary `IX_map_icon_assignment_CompanyId` and `IX_map_icon_config_version_CompanyId` foreign key indexes, which the unique indexes used to cover. Verified: the generated script applies on a bare PostgreSQL 14 and the slot and version rules hold there, and all 194 tests pass on PostgreSQL 16.
