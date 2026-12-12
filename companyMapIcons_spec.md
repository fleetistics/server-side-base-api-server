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
- **Postgres:** the test fixture runs `postgis/postgis:16`. `NULLS NOT DISTINCT` unique indexes need PG 15 or later. The version of the dev and production databases was not checked; section 4.3 has a fallback that works on any version.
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

### 4.1 Library

**`map_icon_section`** (the library's grouping; not the assignment category): `Id`, `Key`, `Name`, `SortOrder`. Seeded with the pack's names: Weather, Assets, Alerts, "Road, HOS & other", "Map controls & app" (keys `weather`, `assets`, `alerts`, `road`, `controls`).

**`map_icon_color`**: `Id`, `Key`, `Name`, `Hex`, `SortOrder`. Seeded: Blue `#1565c0`, Orange `#ef7d00`, Red `#d32f2f`, Black `#111111` (from the pack's README).

**`map_icon`**

| Column | Type | Notes |
|---|---|---|
| Id | int | key |
| Code | text | **stable string id, unique**: the pack's `up-...`, `wx-...`, `cc-...`; for a new upload the server generates `up-<slug>`. The importer matches on it. |
| Name | text | display name, required, **not unique** |
| SectionId | int | FK `map_icon_section` |
| Tags | text | space-separated search tags |
| StatusId | int | 1 Active, 2 Hidden |
| Source | int | 1 Upload (came from a customer upload file), 2 Designed (made by the portal team, no original file), as in the pack's `source` column |
| EditedAt | timestamptz null | set when edited or replaced after import; drives the "Edited or replaced" counter |
| LatestUpdate | timestamptz | |

Hidden icons stay available to the assignments that already use them (they keep drawing); they only disappear from the picker.

**`map_icon_file`**: one row per icon and colour.

| Column | Type | Notes |
|---|---|---|
| IconId, ColorId | int | primary key together |
| FileKey | text | `<sha256 hex>.svg`, the name in the storage folder |
| OriginalFileName | text | shown as "From your upload" |
| PreviewKey | text null | `<sha256 hex>.png`, the 130 x 130 preview. The pack supplies one per file and the importer stores it, so the library screen can show thumbnails instead of loading 1,184 SVGs (some are 700 KB). Null after a replace until regenerated (open point 4); the screen then falls back to the SVG. |
| Version | int | starts at 1, +1 on every replace |
| UpdatedAt, UpdatedByUserId | | |

The same bytes uploaded twice share one stored file (the key is the hash). A file is deleted from the folder only by a cleanup job when no row references its key.

### 4.2 Assignment dimensions

**`map_category`**: `Id`, `Key`, `Name`, `IconSize` (css px, for example 32 for Assets), `AnchorX`, `AnchorY` (default 0.5 and 0.5). Seeded: Assets, AssetAlert, Weather. Weather is a slot only; its content is a later spec.

**`map_kind`**: `Id`, `CategoryId`, `Key`, `Name`, `SortOrder`, unique (`CategoryId`, `Key`). Seeded for Assets: Phone, Car, Pickup, Truck, Van, Bus, Motorcycle, Trailer, Equipment, Other (same numbers as `GpsAssetType` in `Key`: `phone`, `car` and so on). Seeded for AssetAlert: LowBattery, EngineFault.

**`map_state`**: `Id`, `CategoryId`, `Key`, `Name`, `SortOrder`, unique (`CategoryId`, `Key`). Seeded for Assets: Moving, Idle, Parked, Offline. AssetAlert has none in version 1 (severity is optional later).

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

**`map_icon_change_log`**: `Id`, `At`, `UserId`, `CompanyId` (null for platform changes), `Action`, `IconId` null, `ColorId` null, `AssignmentId` null, `Details` jsonb. Actions: ImportPack, IconCreated, Renamed, Retagged, MovedSection, Hidden, Unhidden, FileReplaced, AssignmentSet, AssignmentReset. It feeds the "Change log" tab; it is append-only and never edited.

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
- Platform defaults are seeded as complete exact combinations (every asset kind in every asset state), so for assets steps 5 to 8 are fallbacks only for kinds and states we haven't seen.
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
      "IconId": 17, "ColorKey": "orange", "FileUrl": "/api/map-icons/files/ab12...e9.svg", "FileVersion": 2, "Params": null },
    { "Scope": "platform", "Category": "assets", "Kind": "truck", "State": "moving", ... }
  ]
}
```

- `Rows` contains the company's rows and all platform rows. `Scope` is how the client applies rule 4 of section 3.
- Only icons that appear in a row are in the response; nothing else of the library is sent.
- `ETag` is `ConfigVersion`; `If-None-Match` gets 304.
- `FileUrl` is relative to the API origin and contains the content hash, so a replaced file has a new URL.

### 6.2 Files

`GET /api/map-icons/files/{fileKey}`
- **Anonymous** (open point 2), `Cache-Control: public, max-age=31536000, immutable`, `Content-Type: image/svg+xml` (for `.svg`), `X-Content-Type-Options: nosniff`, `Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'`.
- Serves SVG and PNG previews. The key is validated against `^[0-9a-f]{64}\.(svg|png)$` before it touches the storage, so it can't escape the folder. A `.png` key answers with `Content-Type: image/png`.
- 404 for an unknown key. Nothing else is served from the folder.

### 6.3 Catalog (any signed-in user)

`GET /api/map-icons/catalog`: sections, colours, categories, kinds and states with their ids and keys. Small and cacheable. The assignment screen and the library screen both use it.

### 6.4 Library (portal owner only)

- `GET /api/map-icons?includeHidden=true`: all icons with their four files (colour, `FileUrl`, `FileVersion`, `OriginalFileName`), `EditedAt`, `Source`. About 300 rows; the client filters and searches. Also returns the "edited or replaced" count.
- `GET /api/map-icons/{id}`: one icon.
- `POST /api/map-icons` (multipart: `Name`, `SectionId`, `Tags`, one SVG per colour `File_blue`, `File_orange`, `File_red`, `File_black`): creates an icon from an upload. **All four files are required** (open point 3).
- `PATCH /api/map-icons/{id}`: `Name`, `SectionId`, `Tags`, `StatusId` (all optional). Renaming to an existing name in the section is 409.
- `PUT /api/map-icons/{id}/files/{colorKey}` (multipart `File`): replaces one colour. Bumps `Version`, sets `EditedAt`, writes the change log. The old stored file stays until the cleanup job.
- `GET /api/map-icons/{id}/files/{colorKey}/download`: the original bytes with `Content-Disposition: attachment` and the original name.
- `POST /api/map-icons/import` (multipart zip, `DryRun` flag): bulk import of a pack in the layout of `Map Icons.zip`: **`index.csv` is the manifest** (one row per file; `id` becomes `Code`, `name`, `section`, `source`, `original_file`, `color`, `svg` and `png` are paths inside the zip). Files not listed in the manifest are ignored and reported. An icon is created or, if its `Code` exists, its changed files are replaced (compared by cleaned-content hash). A dry run returns what would be created, replaced or rejected, and changes nothing.

### 6.5 Assignments

- `GET /api/map-icons/assignments?scope=platform` (portal owner) or `scope=company` (the caller's company admin): the rows of that scope.
- `PUT /api/map-icons/assignments`: upsert by slot. Body: `Scope`, `Category`, `Kind`, `State`, `IconId`, `ColorKey`. Platform scope needs the portal owner; company scope needs a company admin and uses the caller's own `CompanyId` (never a company id from the body). The icon must exist and be Active (a Hidden icon is refused for new assignments).
- `DELETE /api/map-icons/assignments/{id}`: company scope = "reset to default" (only the caller's own rows); platform scope = portal owner.
- `GET /api/map-icons/resolve?category=assets&kind=truck&state=idle`: runs section 5 for the caller's company and returns the chosen row and where it came from. Used by the admin screen to show what the map will draw, and by tests.

### 6.6 Change log (portal owner; a company admin sees only the company's own entries)

`GET /api/map-icons/change-log?skip=&take=&iconId=`: newest first, with user names.

### 6.7 Change to the company map context

Additive and optional: `CompanyMapContextRequest` gets `IconConfigVersion` (string, the version the client holds) and `CompanyMapContextDelta` gets `IconConfigVersion` (the current one). The client calls `GET /api/company/map-icons/config` only when the two differ. A missing request value counts as "different". No other map-context behaviour changes.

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

Version 1: `FolderMapIconFileStore`, folder from `MapIcons:Folder` (absolute path, created at start if missing; the app refuses to start the icon endpoints, not the whole API, when it is missing). The file path is built from a validated key only, then checked to stay inside the folder (the same containment check as `MediaInboundProcessor`).

Writes go to a temporary name and are renamed, so a crash never leaves a half-written file under a real key.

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
- Removed: `script`, `foreignObject`, `style` elements, `a`, `animate*`, `set`, all `on*` attributes, and any attribute value containing `url(` that is not `url(#local-id)`, `javascript:`, or an external `href` / `xlink:href`.
- Output is re-serialized from the cleaned tree, so what is stored is what was checked. The **hash and the file key are computed from the cleaned bytes**.
- A file that fails is rejected with a list of reasons, never "fixed" silently beyond the removals above; the removals are listed in the response and the change log.

The file is only ever served with the headers in 6.2 and loaded by the client as an image (`<img>` or an `Image()` that is drawn to a canvas), never inlined into the page, so scripts could not run even if one slipped through.

### 7.4 Params validation

`ParamsJson`: `size` 8 to 128, `anchor` two numbers in 0 to 1; anything else is rejected on write. The client also falls back to the category defaults for a bad value (as in the spike).

## 8. Authorization summary

| Action | Who |
|---|---|
| Read own company's config, files | any active user of the company; files anonymous (open point 2) |
| Read the catalog | any signed-in user |
| Library read and edit, import, platform assignments, whole change log | portal owner (`Menu:SuperUserIds`) |
| Company assignments, own change log entries | company admin (open point 1) |

The company is always the caller's own `CompanyId`; no endpoint takes a company id from the client for a company-scope action. A portal owner who works as another company ("work as company") would act as that company only for company-scope calls, not for platform scope.

## 9. Seeding and import

1. **Migration** creates the tables and seeds the sections, colours, categories, kinds and states (section 4.2).
2. **The icon pack** (`Map Icons.zip`) is imported once through the import endpoint (6.4) or a one-off tool using the same code. The importer reads `index.csv`, sanitizes each SVG, stores SVG and PNG under their hash keys, and creates 296 icons with 4 files each (`Source` from the pack's `source` column). Idempotent by `Code`: a second run only adds new icons or replaces changed files. A file that the sanitizer rejects fails only its icon, and the whole run reports it; an icon is never imported with fewer than its four colours.
3. **Platform defaults** are seeded as complete exact combinations of the assets category (10 kinds x 4 states) and the two alert kinds, pointing at icons from the pack. Which icon for which cell is a content decision for the portal owner, so the seed assigns one neutral icon per state and the portal owner then adjusts it in the Map defaults tab. The pack has candidates for the assets (Car, Van, Bus, Pickup Truck, Box Truck, Bucket Truck, Semi Truck, Trailer, Forklift, Excavator, Bulldozer, Generator) and for states ("ASSET LOC, MOV", "IDLE", "Stopped Asset", "Stopped Asset, Idle", "NOT REPORTING"), plus nine "... Degrees G" direction icons that this design does not need (the heading arrow is drawn by the client).

## 10. Indexes

- `map_icon`: unique (`Code`); (`SectionId`); (`StatusId`).
- `map_icon_file`: primary key (`IconId`, `ColorId`); unique-ish lookup by `FileKey`.
- `map_icon_assignment`: the slot unique index (4.3); (`CompanyId`) for the per-company read.
- `map_icon_change_log`: (`At` desc); (`CompanyId`, `At` desc); (`IconId`).
- `map_icon_config_version`: primary key on `CompanyId` (null allowed once: a partial unique index for the platform row).

## 11. Rollout order

1. Migration for the tables, with seeded catalogs (not applied to any shared database until you decide).
2. The file store, the SVG sanitizer, the resolver and their unit tests. Nothing public yet.
3. Library endpoints and the files endpoint, with the sanitizer tests as the gate.
4. Import tool and the first import of your pack (a dry run first).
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
- Replace one colour: `Version` +1, new `FileUrl`, old file still readable until cleanup, change log row written, `EditedAt` set, counter +1.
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

1. **Who is a company admin** for company-scope assignments? The menu editor's company-level rule (`CompanyLevelRules`) looks like the right one to reuse; I haven't checked it fits.
2. **Files anonymous or authenticated?** Anonymous with an unguessable hash is simple and lets `<img>` and the mobile apps load them without cookies; the files are not secret. The alternative needs the auth cookie or a token on every image request.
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
