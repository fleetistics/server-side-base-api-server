# Map icons subsystem: how it works

Status: as built on 13 Dec 2026. Nothing here is committed or deployed. This report describes the whole feature end to end:
the database, the files on disk, the server API, how the map draws icons, and the admin screens (the editor).
The design decisions and their history are in [companyMapIcons_spec.md](companyMapIcons_spec.md) (server) and
[companyMapContext_client_spec.md](../client-side-base-portal/companyMapContext_client_spec.md) (portal, sections 9.11 to 9.23).

Revision 2 (13 Dec): the library is grouped by category (there is no separate section list) and icons have no source, so the schema is 11 tables. The migration was
regenerated as one (`20261213131054_MapIcons`); the first-version tables on the dev database were dropped by `map-icons-reset.sql`.

---

## 1. What it is, in one page

The company map used to draw every device as a code-drawn coloured dot. The map icons subsystem replaces the dot with an icon
from a **library**, chosen by **what the thing is** (a truck, a phone), **what it is doing** (moving, idle, parked, offline) and
**who is looking** (the company can choose its own icons; the platform provides defaults).

```
                    PORTAL OWNER                              COMPANY USER
                         |                                         |
       Library tab: import pack, new icon,            Assignments tab: pick an icon and a colour
       edit, hide, replace a colour file              for a slot ("Truck, parked")
       Map defaults tab: the platform's choices       Library tab: browse only
                         |                                         |
                         v                                         v
   +----------------------------------------------------------------------------------+
   |  SERVER (api-server)                                                             |
   |  sanitizer -> file store (media folder) -> database (11 tables) -> change log    |
   |  GET /api/company/map-icons/config   one answer: the rows a company draws with   |
   |  POST /api/company/map-context       every answer carries IconConfigVersion      |
   +----------------------------------------------------------------------------------+
                         |   config (ETag) + media files (https, CORS)
                         v
   +----------------------------------------------------------------------------------+
   |  PORTAL                                                                          |
   |  config service -> resolver (8-step chain) -> rasterizer (SVG -> bitmap)         |
   |  -> map layers: marker, heading arrow, name pill, alert badge, selection ring    |
   |  -> clusters (core + ring) -> the same icon on the item card (popup, side list)  |
   +----------------------------------------------------------------------------------+
```

Three ideas carry everything:

1. **An icon is a library entry with four colour files.** Blue, Orange, Red, Black. The colour is part of the choice, not of
   the file name.
2. **A slot is `category + kind + state`.** An assignment says "for this slot, draw this icon in this colour". A missing kind or
   state means "any".
3. **The server stores and serves, the client decides.** The server sends a company's rows plus all platform rows; one pure
   function in the portal (the resolver) picks the row for each thing. The server has the same function for its own tests and
   both pass the same fixture file.

---

## 2. Vocabulary

| Term | Meaning |
|---|---|
| **Icon** | One library entry: a unique code, a name, a category, tags, a status. |
| **Colour** | Blue `#1565c0`, Orange `#ef7d00`, Red `#d32f2f`, Black `#111111`. Every icon has one file per colour (296 icons x 4 = 1,184 files). |
| **Category** | Both the library's group and what the map draws with an icon. Five: Weather, Assets, Alerts (key `asset_alert`, the badge), Road/HOS & other and Map controls & app. The first three are drawn on the map (assets 32 px, alerts 24 px, weather 32 px, with an anchor); the last two have no size, only group the library, and take no assignments. |
| **Kind** | What the thing is, per category. Assets: phone, car, pickup, truck, van, bus, motorcycle, trailer, equipment, other. Asset alert: low_battery, engine_fault. |
| **State** | What the thing is doing, per category. Assets: moving, idle, parked, offline. (Alerts and weather have none yet.) |
| **Slot** | `category + kind (optional) + state (optional)`. |
| **Assignment** | A row that says "this slot draws this icon in this colour", for the platform (company empty) or for one company. |
| **Scope** | `platform` (defaults for everybody) or `company` (one company's own choices). |
| **Portal owner** | A user listed in `Menu:SuperUserIds`. Only owners change the library or the platform's defaults. |

---

## 3. Database

Eleven tables, all named `map_icon...`, created by one migration (`20261213131054_MapIcons`; the shared `CompanyMapContextIndexes` comes before it). Dates are `timestamp`; the API sends them as Unix seconds.

### 3.1 Reference (catalog) tables, seeded by the migration, never edited at run time

| Table | Rows | Columns |
|---|---|---|
| `map_icon_color` | 4 | Id (1 Blue, 2 Orange, 3 Red, 4 Black), Key, Name, Hex, SortOrder. Unique Key. |
| `map_icon_category` | 5 | Id (1 assets, 2 asset_alert, 3 weather, 4 road, 5 controls), Key, Name, **SortOrder**, **IconSize**, **AnchorX**, **AnchorY** (the last three are empty for road and controls). Unique Key. |
| `map_icon_kind` | 12 | Id, **CategoryId**, Key, Name, SortOrder. Ids 1 to 10 assets, 101 low_battery, 102 engine_fault. Unique (CategoryId, Key). |
| `map_icon_state` | 4 | Id (1 moving, 2 idle, 3 parked, 4 offline), CategoryId, Key, Name, SortOrder. Unique (CategoryId, Key). |
| `map_icon_status` | 2 | 1 Active, 2 Hidden. |
| `map_icon_change_action` | 11 | ImportPack, IconCreated, Renamed, Retagged, MovedCategory, Hidden, Unhidden, FileReplaced, AssignmentSet, AssignmentReset, FilesReset. |

Seeded sizes: assets and weather 32 px with the anchor in the centre (0.5, 0.5); asset_alert 24 px, centre anchor.

### 3.2 Working tables

**`map_icon`**: the library entry.

| Column | Notes |
|---|---|
| Id | PK |
| Code | Unique, max 100, lower-case `[a-z0-9_-]`. The pack's own id (for example `cc-car`), never changed by an edit. The platform-defaults seed finds icons by it. |
| Name | Max 200. Unique per category, case-insensitive (column collation `case_insensitive`). |
| CategoryId | FK to the category. Index with Name. |
| Tags | Max 500, space-separated search words. |
| StatusId | FK. Indexed. |
| CreationDate, EditedDate, LatestUpdate | `EditedDate` is set only by a real edit; it feeds the "Edited or replaced" tile. |

**`map_icon_file`**: one colour of one icon.

| Column | Notes |
|---|---|
| IconId, ColorId | Unique together: exactly one file per colour. Cascade delete with the icon. |
| FileKey | The stored cleaned SVG, named by its content hash: `{sha256}.svg`. Indexed. |
| PreviewKey | The pack's PNG preview `{sha256}.png`, or null. Used by the admin grid only, never by the map. |
| OriginalFileName | Max 260. Shown in the editor and used to name downloads. |
| Version | Starts at 1, plus 1 on every replacement or reset. |
| LibraryFileKey, LibraryPreviewKey, LibraryOriginalFileName | What the colour was when the library brought it in (a pack import or the icon's creation); "Reset to library" puts them back. A pack import moves them to the pack's files. Null where unknown, and such a colour cannot be reset. A colour is *replaced* when the library key is set and differs from `FileKey`. |
| UploadDate, UploadedByUserId | Who and when. |

**`map_icon_assignment`**: the choice.

| Column | Notes |
|---|---|
| CompanyId | Null = a platform default. FK to company, cascade delete. |
| CategoryId, KindId, StateId | Kind and state are null for "any". Composite FKs make sure a kind and a state belong to the category. |
| IconId, ColorId | What to draw. |
| ParamsJson | Reserved for per-slot overrides (size, anchor). The column exists; **the API does not accept or use it yet**. |
| UpdatedByUserId, LatestUpdate | Audit. |

One slot is unique per scope. The tables cannot say that with a plain unique index (null must count as a value), so the migration
creates an expression index by hand: `UX_map_icon_assignment_slot` on
`(COALESCE("CompanyId",0), "CategoryId", COALESCE("KindId",0), COALESCE("StateId",0))`. It works on every PostgreSQL version
(a `NULLS NOT DISTINCT` index needs version 15, which the dev database does not have). The test fixture creates the same index.

**`map_icon_config_version`**: one counter per scope (company empty = platform).

| Column | Notes |
|---|---|
| CompanyId | Unique through `UX_map_icon_config_version_company` (also a `COALESCE` expression index). |
| Version | A write that changes what a scope would draw adds 1 in the same transaction (one `UPDATE`, so two writers both count). |

A company sees the version as the text `{platform}.{company}`, for example `2.1`; a scope with no row counts as 0.

**`map_icon_change_log`**: who changed what, for the Changes tab.

| Column | Notes |
|---|---|
| CreationDate, UserId, CompanyId | Company is empty for platform and library actions. |
| ActionId | One of the ten actions. |
| IconId, ColorId, AssignmentId | What it touched. AssignmentId is empty after a reset, because the row is gone. |
| Details | A JSON text with the specifics (old and new name, counts of an import, the slot of a reset). Sent to the client as a JSON value. |

---

## 4. Files on disk and how they are served

- **Folder.** `MapIcons:Folder` if set, otherwise `{Media:UploadFolder}/map-icons`. The icons live beside the other media, so there
  is one folder to back up. On this machine `machine.local.json` overrides the media folder to `C:\work\web_uploads\base-server-side\`.
- **Names.** `{sha256 of the stored bytes}.svg` and `{sha256}.png`. A name never changes its content, so a file is written once, can
  be cached for ever, and the same bytes shared by two colours are stored once. A replacement is a new name; the old file is left
  for a cleanup job (not built).
- **Writes** are atomic (a temporary file, then a rename), after the sanitizer and before the database rows that name the file, so a
  row never points at a missing file.
- **URL.** `Media:BaseUrl` + `map-icons/{name}`, built by `MapIconFileUrls` with the same rule as the other media. Anything that is not
  a valid file name produces no URL (so `../x` or `a/b.svg` never leave the server). `Media:BaseUrl` must be an address the browser
  can reach: on this machine `https://localhost:7225/media/`.
- **Headers (CORS).** The map reads each icon into a canvas, which a browser allows only for a file whose server sends
  `Access-Control-Allow-Origin` for the page's origin. `Program.cs` passes `OnPrepareResponse` to the `/media` static files, which calls
  `MapIconMediaHeaders.Apply`. For paths under `/media/map-icons` it sets `Cache-Control: public, max-age=31536000, immutable`,
  `X-Content-Type-Options: nosniff`, a sandboxing `Content-Security-Policy` and `Vary: Origin`, and echoes the request's `Origin` back as
  `Access-Control-Allow-Origin` only when it equals one of `Cors:AllowedOrigins` (exact text, no pattern, no wildcard). This is
  Development-only code (where Kestrel serves `/media`); **in production whoever serves `/media` must send the same headers for that
  path.** Verified live with `curl` on 13 Dec.

---

## 5. Server components

All under `api-server/Controllers/migration/MapIcons/` (services in `Services/`).

| Component | What it does |
|---|---|
| **SvgIconSanitizer** | An uploaded SVG is never stored as received. It is parsed (no DTD, no external entity), checked against an allow list of elements and attributes, and written out again from the checked tree. Root must be `svg`, 65 x 65, roughly square `viewBox`. At most 1 MB, depth 100, 50,000 elements, 2,000 characters per attribute (longer for `d`, `points`, `values`). Dangerous or foreign things (scripts, event handlers, links, animation, other namespaces, external references) are **removed and reported**; an `image` is allowed only as an embedded PNG, JPEG or WebP whose bytes match; `url(...)` may point only inside the file. The result is deterministic and idempotent. A file that cannot be made safe is refused with the reason. |
| **FolderMapIconFileStore** | Writes and reads the hash-named files atomically; validates names against `^[0-9a-f]{64}\.(svg\|png)$`. |
| **MapIconPackReader** | Reads an icon pack zip **in memory** and never writes. The manifest `index.csv` lists the icons. Limits: zip 64 MB, 5,000 entries, 256 MB expanded, 256 KB per PNG, 4 MB manifest, 5,000 rows. It checks these limits and the shape of the zip's directory before reading any entry. An icon is imported only with all four colours; a bad icon is left out with the reason, the rest go on. |
| **MapIconPackImporter** | Stores the files, then the icon, file and log rows. **Idempotent**: running the same pack again changes nothing; an existing icon is changed only where its cleaned file differs. `DryRun` reports what would happen and writes nothing. One import = one log entry with counts. |
| **MapIconLibraryService** | Catalog, list, create, edit (name, category, tags, status), replace one colour, download, import. Name rule is checked only when the name or category changes (the pack has same-category duplicates such as "Lightening"). |
| **MapIconAssignmentService** | List, set (create or change), reset, resolve. Platform scope: owner only. Company scope: an Active user of the company in the token. Another company's row is 404 for everybody. |
| **MapIconResolver** | The 8-step chain (section 6) as a pure function; the fixture `tests/MapIconResolution.fixture.json` (16 cases) is shared with the portal. |
| **MapIconConfigService / MapIconConfigVersions** | Build the configuration for a company and keep the version counters. |
| **MapIconDefaults** | The 38 approved platform rows (section 6.2) and the idempotent seeder. |
| **MapIconChangeLogService** | Writes and reads the log; turns `Details` into JSON. |
| **MapIconPortalOwner** | `Menu:SuperUserIds`, read once at start (a restart is needed after a change). |
| **MapIconMediaHeaders** | The static-file headers of section 4. |

### 5.1 Endpoints

All need a signed-in user. "Owner" = a user of `Menu:SuperUserIds`; anyone else gets 403 `NotAllowed`.

| Method and path | Who | What |
|---|---|---|
| `GET /api/company/map-icons/config` | Active user of the token's company | The configuration the map draws with (section 7). `ETag`, `Cache-Control: private, no-cache`, 304 when current. |
| `GET /api/map-icons/catalog` | any | Colours, categories, kinds, states. Stable. |
| `GET /api/map-icons?includeHidden=` | any | The whole library, with each icon's four files (URLs, original names, versions). |
| `GET /api/map-icons/{id}` | any | One icon. |
| `POST /api/map-icons` | owner | New icon: multipart `Name, CategoryId, Tags?, FileBlue, FileOrange, FileRed, FileBlack`. 201. |
| `PATCH /api/map-icons/{id}` | owner | JSON, only the fields present: name, category, tags, status. 409 `NameTaken` (field `Name`). |
| `PUT /api/map-icons/{id}/files/{color}` | owner | Replace one colour: multipart `File`. A sanitizer refusal is a 400 with `errors.File`. |
| `POST /api/map-icons/{id}/files/reset` | owner | Reset to library: every replaced colour goes back to the file the library brought in, one log entry per colour, one config bump, "edited" mark cleared. Nothing to reset is a 200 with the icon unchanged; a library file missing from the folder is a 409 and nothing changes. |
| `GET /api/map-icons/{id}/files/{color}/download` | owner | The stored cleaned SVG, as a download. |
| `POST /api/map-icons/import` | owner | Multipart `File` (zip) and `DryRun`. 400 `MapIconPackRefused`, 503 `MapIconStorageUnavailable`. Slow (about 1,200 SVGs are cleaned). |
| `GET /api/map-icons/assignments?scope=` | owner (platform) / company member (company) | The scope's own rows. |
| `PUT /api/map-icons/assignments` | same | Set a slot. 200 for a new and for a changed row; choosing what the slot already has changes nothing. |
| `DELETE /api/map-icons/assignments/{id}` | same | Reset to default (204). |
| `GET /api/map-icons/resolve` | company member | Which row a slot resolves to (for tests and tools). |
| `POST /api/map-icons/defaults/seed` | owner | Adds the missing platform defaults (section 6.2). Has no button in the portal. |
| `GET /api/map-icons/change-log?skip=&take=&iconId=` | owner (everything) / company member (own company's entries) | Newest first, with names and a total for paging. |
| `POST /api/company/map-context` | company member | The map's poll. Carries `IconConfigVersion` (section 7) and per device `WarningFlags`. |

Other error answers: 404 not found, 400 `Invalid` with the failing field, 409 `MapIconChanged`, 503 when the icon folder is not configured.

---

## 6. Which icon is drawn: the resolution chain

For a thing with a kind and a state the resolver tries, in order, and **the first hit wins**:

| Step | Scope | Slot |
|---|---|---|
| 1 | company | exact kind and state |
| 2 | company | the kind, any state |
| 3 | company | the state, any kind |
| 4 | company | the category alone |
| 5 to 8 | platform | the same four, in the same order |

So any company row, however general, beats every platform row. A thing without a kind or a state skips the steps that need one (the step
numbers do not shift). A kind or state that no row names finds nothing in those steps, so it resolves exactly like none; the map may
ask about a kind the catalog does not know. If nothing resolves, the map draws its plain coloured dot.

Example: the company has a row "Assets, any kind, parked = red bus". A parked truck resolves at step 3 to the red bus, even though the
platform has a row for "truck, parked". Choosing "Truck, parked" in the company's assignment grid adds a step-1 row for that slot.

### 6.1 How the map works out kind and state

- **Kind:** `phone` for a phone item; for a device its asset type (phone, car, pickup, truck, van, bus, motorcycle, trailer, equipment, other);
  null when it has none or one the client does not know.
- **State:** from the activity status: moving, idle or parked; **offline** when there is no position for longer than `offlineAfterSec`
  (900 s by default). The state is recomputed every 30 s without new data, so a device that falls silent turns offline by itself.
- **Alert kind:** from `WarningFlags` (bit 1 low battery, bit 2 engine fault, bit 4 "no recent position", which is ignored because the
  state already shows it). Engine fault wins over low battery.

### 6.2 Platform defaults (the seed)

38 rows, approved by the customer's team, applied by `POST /api/map-icons/defaults/seed`:

- **State rows (kind empty), 4:** moving = ASSET LOC MOV in blue, idle = IDLE in orange, parked = Stopped Asset in red, offline = NOT REPORTING in black.
- **Kind rows, 8 kinds x 4 states = 32:** Car, Pickup, Truck (Box Truck), Van, Bus, Trailer, Equipment (Forklift), Phone (App - General - Driver); the glyph
  by kind, the colour by state with the same four colours.
- **Alert rows, 2:** low battery in orange, engine fault in red (category `asset_alert`, state empty).
- Motorcycle and Other have no icon in the pack, so they fall back to the state rows.

The seed looks icons up by `Code`, skips rows that already exist (an owner's edit stays, a deleted default comes back), reports problems for
icons or colour files that are missing, and bumps the platform version once per run that adds anything.

---

## 7. How a change reaches the map

```
 owner or company changes an assignment / replaces a file / imports
        |
        v   (same transaction)
 rows written + map_icon_config_version row +1 + change-log row
        |
 ...later, the map's regular poll (every ~5 s):
        |
 portal -> POST /api/company/map-context   { ..., IconConfigVersion: "2.1" }   (the version the portal holds)
 server -> compares with the current "2.2"; they differ, so it answers even with nothing else new:
           { IconConfigVersion: "2.2", cursor }
        |
 portal's config service sees the announcement -> GET /api/company/map-icons/config   (ETag)
        |
 resolver rebuilt, bitmaps for files no longer used removed, markers redrawn (no page reload)
```

- **Config answer:** `{ ConfigVersion, Categories[{Key, IconSize, AnchorX, AnchorY}], Rows[{Scope, Category, Kind, State, IconId, ColorKey, FileUrl, FileVersion}] }`
  - the company's rows and all platform rows, no other company's. A row whose file is missing is left out; a Hidden icon stays (hiding only
  stops it from being offered, it keeps drawing where assigned).
- **What bumps a version:** a file replacement, an import, and every assignment change (set, reset, seed). A rename, retag, category move or hide does **not**:
  nothing that is drawn changes.
- **A platform change** moves the platform part of every company's version, so all open maps refresh within one poll.
- **A client that sends no version** is never forced into an answer, so older clients are unaffected.
- **Failure is quiet:** a failed load keeps what the portal holds and retries by itself after 15 s, 30 s, and so on up to 5 min; a new announcement
  cuts the wait short. A 403 or 410 stops until the next Start.

---

## 8. The map (portal)

Code: `src/pages-components/company-map/` and the services in `src/client-side.Commons/services/map-icons/`.

### 8.1 Data layer

| Piece | Job |
|---|---|
| `mapIconConfigService` | Loads and holds the configuration, retries, reacts to `IconConfigVersion`; hooks `useMapIconConfig` and `useMapIconResolver`. |
| `map-icon-resolver` | The chain of section 6, indexing the rows once so each answer is at most eight map reads (500 markers per refresh do not scan the rows). Must pass `MapIconResolution.fixture.json`, a byte-for-byte copy of the server's file. |
| `map-icon-keys` | Item to category, kind, state and alert kinds (section 6.1). |
| `mapIconsApi` | RTK Query endpoints for the admin screens and the config. |

### 8.2 Drawing an item (MapLibre layers)

MapLibre's symbol layers accept only bitmaps (WebGL), so each SVG is **rasterized** once in the browser: loaded into an `Image` with
`crossOrigin = 'anonymous'`, drawn onto a canvas at the configured size times the screen pixel ratio, and registered with `map.addImage`
(`item-icon-images.ts`). Bitmaps are cached per file and size, and removed when a new configuration no longer uses them. A file that
fails (missing, CORS refused) is logged once to the console and the item is drawn as the plain dot instead.

Layers, bottom to top:

| Layer | Draws |
|---|---|
| `items-arrow` | A small triangle next to the icon, rotated to the heading, **only while the item is moving**. |
| `items-marker` | The icon at its anchor (the map position is the icon's anchor, by default the centre). |
| `items-marker-selected` | For the selected item, a blue ring that follows the icon's outline (a second "twin" bitmap rasterized together with each icon). |
| `items-label` / `items-selected` | The name pill above the marker (pill height and offsets come from `item-marker-geometry.ts`; the pill lifts above the arrow when moving) and the selected item's pill with its ring. A toolbar eye button switches the pills on and off. |
| `items-badge` | The **alert badge** above the pill (or above the marker when the pill is hidden): the item's top alert resolved as category `asset_alert`; until its bitmap loads, or when no row matches, a red fallback badge stands in so an alert is never silently invisible. |

### 8.3 Clusters

Done with Supercluster (radius 40 px, up to zoom 16). A cluster is a **core and a ring** (`cluster-ring.ts`, `ClusterIconBuilder.BuildMixIcon`):

- Each item counts in the colour of the icon it is drawn with (its resolved `ColorKey`; with no configured icon, the colour the seeded defaults
  give its state). Each cluster carries how many members have each of the four colours.
- **Core:** the most common colour (a tie goes to the more urgent: red, orange, blue, black).
- **Ring:** one sector per colour present, as wide as its share of the members, but never less than 8% so one red truck among sixty blue ones is
  still visible. A single colour is a whole ring. The count is written in white.
- Alerts do not colour a cluster; the badge shows them once you zoom in.

### 8.4 The icon on the item card

The popup and the side list share one card summary, which starts with the item's icon, the same file the map resolves for it
(`ItemIcon`, `itemIconFileOf`), at 36 px. It is an ordinary image (no CORS needed). With no row, or a file that fails, it shows the plain dot.

---

## 9. The admin screens (the editor)

One screen, `MapIconsScreen`, in two places. Neither page is in a menu yet: run "Sync pages" in Portal Admin and add a menu item for each.

| Page | Scope | For |
|---|---|---|
| `/portal-admin/developer/map-icons` | platform | The portal owner: the library and the platform's defaults. The server refuses anyone else. |
| `/admin/map-icons` | company | A company's own choices. Any Active user of the company can set them (no role check yet, like the other company admin pages). |

### 9.1 Platform page

A collapsible summary row (Icons / 5 categories, Map files / SVG 65x65 4 colours each, Edited or replaced, Map slots), then three tabs:

- **Library.** Owner controls (Show hidden icons, Import pack, New icon); category pills with counts, in the categories' own order (counts ignore the search); a search box (every word must match
  the name, code, tags or category); an "All 4 colors" selector; a grid of icon cards, each showing the four colours side by side (or one, larger).
  Click a card to edit.
- **Find & replace** (portal-only tab, second). The owner drops pictures or a zip; the browser matches each to the library icon it looks most like (24x24 shape, colour and file name) and the
  owner reviews the pairs, then confirms. Replacement is a loop over the one-colour replace endpoint, so it is not atomic; rows that fail stay with the server's reason and a retry does only
  the colours not yet done. It needs no server change. The matcher crops each drawing to its ink before comparing, so how much of its picture a drawing fills does not matter; each pair still
  has to be checked before replacing.
- **Map defaults.** The assignments grid for the platform: a tab per category (Assets, Asset alert, Weather) and a grid with a row per kind and a column per state ("All kinds" and
  "All states" for a default that covers the rest).
- **Change log (n).** Newest first, 25 to a page.

### 9.2 Company page

Tabs **Assignments**, **Library** (browse only) and **Change log**, with no summary. The assignment grid marks each cell:
**solid with a ring** = the company's own row for exactly that slot; **dashed and faded** = inherited (found by the resolver over the config, so a company's broader
row shows before any platform row); **none** = nothing applies, the map draws the dot.

### 9.3 The dialogs

- **Slot dialog** (click a cell): the chosen icon at full size, four colour swatches, and the searchable library. Save is enabled only when something differs from what the
  slot has and the icon has a file in that colour. "Reset to default" removes the company's own row. A server refusal shows inside the dialog and changes nothing.
- **Edit icon** (owner): title "Edit icon - {name}" and a Hidden badge when hidden; a line saying where the icon came from ("From your upload - file.svg - map file is SVG 65x65, preview PNG");
  Name and Category side by side, Search tags; four **colour cards**, each with the colour name in that colour, the icon at 64 px, **Download** and **Replace file**.
  Footer: **Hide from library** / **Show in library** (saves at once with any other typed change), Cancel, and a dark Save (enabled only when something changed).
  - *Replace file* uploads straight away; a wrong extension is stopped in the browser; a sanitizer refusal appears under that colour only.
  - *Download* asks the server's authenticated download endpoint for the cleaned SVG and saves it from the page as `{original name}-{colour}.svg` (a plain link would only open it in a tab, because
    the media server is another origin and a login is needed).
- **New icon** (owner): Name and Category, Search tags, four colour cards each with a "Choose file" link and a live preview; creating sends the multipart form. Empty fields show their problems inline.
- **Import pack** (owner): choose the zip, **Check pack** (a dry run: counts of new, changed, unchanged and left-out icons, with reasons, and the first warnings), then **Import**. While it runs the dialog
  cannot be closed and the page warns on exit. The import has its own 10-minute limit and is never retried automatically; if the connection is lost the screen says the import may have finished, drops the
  old report (so Import is not offered on stale data) and refreshes the library.
- **Change log view:** one sentence per entry ("Replaced the blue file of Bus 5", "Imported a pack: 3 new, 12 changed"), with company, user and date, and the stored `Details`; paging with a total; a failed page shows
  an error and "Try again" without losing the pager.

Only the controls are hidden for non-owners; **the server is the boundary** (403 `NotAllowed`), and its message is shown in the dialog.

---

## 10. Who may do what

| Action | Portal owner | Company member | Anyone else |
|---|---|---|---|
| Browse the library, read the catalog | yes | yes | signed-in only |
| Create, edit, hide, replace a file, import, download | yes | no (403) | no |
| Set or reset platform defaults, run the seed | yes | no (403) | no |
| Set or reset the company's own slots | (only if also an Active member) | yes, any Active user of that company | no |
| Read the change log | everything | only their company's entries | no |
| See another company's rows | never (404) | never | never |

"Active member" means a real, Active user of the company in the token; a suspended user is refused even with a valid token.

---

## 11. Putting it into service

1. **Migrations** (by hand on the dev database): `CompanyMapContextIndexes`, then `MapIcons` (one migration, 11 tables). If the first-version tables are already there, run `map-icons-reset.sql` first (it drops the old 13 tables and their two history rows). The generated script is `map-icons-migrations.sql`; `map-icons-owner.sql` then sets the owner of the 11 tables.
2. **Config.** `Menu:SuperUserIds` (the owner's user id), `Media:UploadFolder`, a reachable `Media:BaseUrl`, and `Cors:AllowedOrigins` listing the portal's origin. Restart after changing them.
3. **Run the API in Release** (a Debug build generates migrations by itself).
4. **Pages.** Sync pages in Portal Admin and add a menu item for the two pages.
5. **Import** `Map Icons.zip` from the platform page (Check pack, then Import), then run `POST /api/map-icons/defaults/seed` once.
6. **Production serving.** Whoever serves `/media` must send the CORS, cache and safety headers of section 4 for the `map-icons` path.
7. **Check.** Hard-reload the map (the browser may have cached failed icon requests); the dots should be icons.

---

## 12. Tests and what was verified

- **Server** (an integration suite against a real PostgreSQL in Docker, run through a scratch project): the schema, the sanitizer, the file store, the importer, library, assignment, config, change-log, defaults and
  media-header tests, and the resolver fixture. 212 tests in the last full run on 13 Dec (one failed, a catalog test, and was fixed; the library test class was then rerun alone and passed, 23 of 23, but the whole suite was not rerun), with mutation checks (a deliberate break
  to prove a test fails) for the rules that matter: owner checks, name rules, company isolation, the chain order, the 304 answer, header origins. The rules added by the category change (a category with no size refuses
  assignments, the library order follows the categories, the config leaves out categories with no size) have tests but were not mutation-checked.
- **Portal** (vitest in a scratch project; the portal has no test runner of its own): resolver and fixture, key mapping, config service retry, the API, the rasterizer registry, marker geometry, cluster colours,
  admin helpers, import and change-log logic. 196 tests passing after the category change, with mutation checks for the rules built earlier. The category pills, the category selector and the change-log sentence for a move were not mutation-checked.
- **In a browser**, against fake APIs and a harness: every admin screen and dialog, the markers, badge, selection ring, clusters and the card icon.
- **Live on the dev setup:** before the category change the migrations ran, the real pack (296 icons, 1,184 files) was imported, the thumbnails and the map icons showed, and the media headers were confirmed with `curl`.
  After the change the reset, the new migration and the owner script were run, the pack was imported again and the defaults were seeded (reported by the user), and the client types were regenerated against the
  restarted API. The admin screens and the map were not looked at again in a browser after that, so the category pills, the dialogs and the map icons on the new schema are unchecked.

---

## 13. Known gaps and open points

- **Production headers for `/media`** are not in this repo's control (section 4).
- **`ParamsJson`** (per-slot size and anchor) is stored but not accepted or used.
- **No role check** for company edits: any Active user of the company can set its icons. One place to add it (`MayAsync`).
- **Weather** has a category but no kinds or states yet (so nothing to assign); the weather layers are parked (`companyMapWeather_notes.md`).
- **Alerts** are one badge for the top alert; there is no count for several, and a cluster does not show alerts.
- **Pack icons with text** use the viewer's fonts when drawn (converting the text to paths would fix it); 18 pack icons are raster images wrapped in SVG and do not scale like vectors.
- **Old files** are never deleted (a replacement or a reset leaves the previous hash-named file); a cleanup job is not built. Reset relies on this: the library's original files must stay in the folder.
- **Reset to library** restores picture files only. A rename, tag change or category move is not undone (it stays in the change log), and the reset clears the icon's "edited" mark. A colour replaced before the reset feature existed has no recorded original and cannot be reset until a pack import brings the library's file in again.
- **Mobile apps** are not built; they can draw the same SVGs (the pack's PNG previews are stored too).
- **"Find & replace"** appeared in one design mock but is not defined or built.
- **Not verified here:** a very small screen, keyboard-only use of the dialogs, load with a very large library (the grid is not virtualized: all 296 cards are drawn), other browsers than the one used, and a production deployment.
- **Nothing is committed**: the work is spread over the server repo, the portal repo and the `client-side.Commons` submodule (commit and push the submodule first).
