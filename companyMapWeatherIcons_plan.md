# Weather alert icons: plan for review

Status: **plan only** (21 Dec 2026). No code, no migration, no database was touched, and the feeder is untouched. Nothing is built until you have read this and answered section 6.

Related: `companyMapIcons_spec.md` and `companyMapIcons_report.md` (the icon library, assignments and resolver this builds on), `companyMapWeather_v2_plan.md` (alerts API, "As built"), the portal's `companyMapWeather_v2_client_plan.md` (line 95: the alert marker "uses the map icons config, Weather category, kind + level, otherwise a round marker in the level colour").

## 0. In one page

- Each of the **23 weather alert kinds** gets a map icon **kind** (category 3, ids **201 to 223**, which is `200 + the alert kind id`). The six alert **levels** become map icon **states** (ids **201 to 206**, `200 + the level id`), one to one.
- The default icon of a (kind, level) pair is a **row of its own**. That is 23 x 6 = **138 exact rows**, plus 6 level rows and 1 category row as fallbacks: **145 platform rows**. Reason: the resolver ranks "kind only" above "state only", so one generic row per kind could never be coloured by level (section 2.3). Level-specific drawings are used where the pack has them (section 2.4).
- **The default assignments are not a migration.** An assignment points at an icon id, and icon ids exist only after the pack is imported. They go through the existing owner endpoint `POST /api/map-icons/defaults/seed` (which is idempotent and never overwrites an owner's choice). The **migration** only adds the 23 kinds and 6 states and fills `weather_alert_event_kind.MapIconKindId`. This corrects point 5 of the proposal.
- **No new tables, so no owner script** (it exists to hand ownership of new tables to the database role).
- `GET /api/weather-alerts/refs` gets the map icon **keys** next to the ids, because the portal's resolver works on keys, not ids.
- The portal needs no new resolver: `createMapIconResolver` already takes category, kind and state keys. The Weather tab of the admin grid works as it is but becomes 24 rows x 7 columns, so it needs a row filter and two "apply to all levels" helpers (section 3.5).

## 1. What I read, and where the proposal needed a correction

Read: `companyMapIcons_spec.md` (all) and the report's weather lines, `db-model/migration/MapIcons/*` and `refs/*`, `MainDatabaseContext.MapIcons.cs`, `MapIconDefaults.cs` with `MapIconDefaultsSeeder`, `MapIconResolver.cs`, the weather alert kind and level models and their seeds, the portal's `AssignmentsGrid.tsx`, `map-icons-admin.ts`, `map-icon-keys.ts`, and the pack's `index.csv` (in memory with `python -I`; the zip was never extracted, and I did **not** look at any drawing, so every icon choice below is from names only).

| Proposal point | Finding |
|---|---|
| 1. Kinds, ids 201 and up | Right. `MapIconCategory.Weather = 3` exists (size 32, centre anchor). Kind and state ids are `ValueGeneratedNever`, hand-assigned, unique across categories; 1 to 10 are assets, 101 and 102 the badges. `weather_alert_event_kind.MapIconKindId` is a plain nullable column, as the comment says. |
| 2. States per level | Right; section 2.2 weighs tiers against six. |
| 3. "A generic default per kind plus level slots" | **Does not give colour by level.** Kind-only beats state-only in the resolver, so a generic kind row would hide every level row. Use exact rows (section 2.3), as the assets already do (8 kinds x 4 states). |
| 4. State id in refs | Yes, plus the **keys**: the config and the portal resolver are keyed by `Category`, `Kind` and `State` keys, not ids. |
| 5. One migration for the seed rows, SQL and owner script | The **catalog** is a migration (rows, no pack needed). The **assignments** are the seeder, because icon ids exist only after the import (spec section 9, "a step and not a fixed-id migration"). No owner script: no new tables. |
| 6. Portal | Section 3. |

## 2. Server

### 2.1 Kinds

One `map_icon_kind` row per alert kind, `CategoryId = 3`, **`Id = 200 + WeatherAlertEventKind.Id`**, key = a stable snake_case slug of the alert kind, name = the alert kind's name. The arithmetic keeps the two ids tied without a join: the weather feed still never touches the icon tables.

| Id | Key | Name | | Id | Key | Name |
|---|---|---|---|---|---|---|
| 201 | `tornado` | Tornado | | 213 | `smoke` | Smoke / Air Quality |
| 202 | `severe_thunderstorm` | Severe Thunderstorm | | 214 | `fire` | Fire |
| 203 | `lightning` | Lightning | | 215 | `hurricane` | Hurricane / Tropical |
| 204 | `rain` | Rain | | 216 | `storm_surge` | Storm Surge |
| 205 | `flood` | Flood | | 217 | `tsunami` | Tsunami |
| 206 | `winter_storm` | Winter Storm / Snow & Ice | | 218 | `high_surf` | High Surf / Rip Current |
| 207 | `freeze` | Freeze / Frost | | 219 | `marine` | Marine |
| 208 | `cold` | Cold | | 220 | `avalanche` | Avalanche |
| 209 | `heat` | Heat | | 221 | `civil_emergency` | Civil Emergency |
| 210 | `wind` | Wind | | 222 | `test` | Test |
| 211 | `fog` | Fog | | 223 | `general` | General |
| 212 | `dust` | Dust | | | | |

`SortOrder` follows the alert kind id. The migration also sets `weather_alert_event_kind.MapIconKindId = 200 + Id` for the 23 rows.

**A kind added later** (an administrator can add alert kinds; they pick "the next free number by hand"): the same script must add the map icon kind `200 + that id`. Until then its `MapIconKindId` is null and the alert resolves through the level row (section 2.3), so nothing breaks; it just looks generic.

### 2.2 States: six levels, or grouped tiers

**Recommendation: six states, one per level** (`emergency` 201, `warning` 202, `watch` 203, `advisory` 204, `statement` 205, `other` 206; names as the level names). Reasons:

- The level ids are fixed enums (`WeatherAlertLevel` 1 to 6, not extendable like kinds), so the mapping is the constant `200 + level id`, no join.
- Tiers (for example Warning-class, Watch, Advisory-class, Other) would lose a distinction the customer can already see in the alert text (a Tornado **Emergency** is not a Tornado Warning) and the mapping would need a table.
- The cost is the grid: **23 kinds + "All kinds" = 24 rows x (6 + "All states") = 7 columns = 168 cells** against 40 for the assets. Width is fine (7 columns of 80 px). Height is about 1,700 px, which section 3.5 handles with a filter and a sticky header, not with fewer states.
- Emergency and Warning have the same default colour and, nearly everywhere, the same drawing. They are separate rows so an owner or a customer can set them apart later, and the seed costs nothing extra.

### 2.3 Does the resolver give the result you want?

The chain is, for company rows then platform rows: exact (kind and state), kind only, state only, category only; a company row of any kind beats every platform row. Worked through for the seeded platform rows (company has none):

| Alert | Input | Step | Result |
|---|---|---|---|
| Tornado, Warning | 3, 201, 202 | 5 exact | `wx-tornado-warning`, red |
| Flood, Advisory | 3, 205, 204 | 5 exact | `wx-flood-possible`, blue |
| A kind with no map kind (new, `MapIconKindId` null) at Watch | 3, null, 203 | 7 state only | generic `wx-weather`, orange |
| Anything else | 3, null, null | 8 category | generic `wx-weather`, black |

Why exact rows and not "one generic row per kind": a platform (kind, null) row would match at step 6 for every level of that kind and win over the level rows at step 7, so the colour could not follow the level. Hence **no platform kind-only rows**.

What a customer gets, which the admin screen must explain (section 3.5):

- A company **kind-only** row ("Tornado, all levels") beats every platform row of that kind, so it is the natural "same for all levels". It fixes icon **and colour** for all levels.
- A company **state-only** row ("All kinds, Warning") beats every platform row, including every kind-specific icon at that level. It is powerful and can surprise; the existing "All kinds" row of the grid already works this way for the assets.

The shared fixture `tests/MapIconResolution.fixture.json` already covers each step with neutral ids. I would add two weather cases (unknown kind falls to the level row; company kind-only beats platform exact) as documentation, not because the rules change.

### 2.4 Defaults: which drawing for which kind and level

Colour by level, as asked: **Emergency and Warning red, Watch orange, Advisory and Statement blue, Other black.** (The icon palette is the library's four colours; there is no yellow.) Codes are the pack's `wx-` ids, written here without the prefix; **spellings are the pack's and stay** (`adivisory`, `lightening`, `warnming`): the code is the key, never fix it.

| Kind | Emergency | Warning | Watch | Advisory | Statement | Other |
|---|---|---|---|---|---|---|
| Tornado | tornado-warning | tornado-warning | tornado-watch | tornado | tornado | tornado |
| Severe Thunderstorm | severe-thunderstorm-warning | severe-thunderstorm-warning | severe-thunderstorm-watch | storm-lightening | storm-lightening | storm-lightening |
| Lightning | lightening-warnming | lightening-warnming | lightening-watch | lightening | lightening | lightening |
| Rain | rain-severe | rain-severe | rain | rain | rain | rain |
| Flood | flash-flood-warning | flash-flood-warning | flood-watch | flood-possible | flood-possible | flood-water |
| Winter Storm / Snow & Ice | snow-ice-warning | snow-ice-warning | snow-ice-watch | snow-ice | snow-ice | snow-ice |
| Freeze / Frost | freeze-watch | freeze-watch | freeze-watch | freeze-advisory | freeze-advisory | freeze-advisory |
| Cold | freeze-advisory | freeze-advisory | freeze-advisory | freeze-advisory | freeze-advisory | freeze-advisory |
| Heat | heat-warning | heat-warning | heat | heat-advisory | heat-advisory | heat |
| Wind | wind-warning | wind-warning | wind-watch | wind-watch | wind-watch | wind-watch |
| Fog | fog | fog | fog | fog | fog | fog |
| Dust | dust | dust | dust | dust | dust | dust |
| Smoke / Air Quality | smoke | smoke | smoke | air-quality | air-quality | air-quality |
| Fire | fire-warning | fire-warning | fire-watch | fire-watch | fire-watch | fire-watch |
| Hurricane / Tropical | hurricane-warning | hurricane-warning | hurricane-watch | tropical-storm | tropical-storm-statement | tropical-cyclone |
| Storm Surge | storm-surge-warning | storm-surge-warning | storm-surge-watch | storm-surge-advisory | storm-surge-advisory | storm-surge-advisory |
| Tsunami | tsunami-warning | tsunami-warning | tsunami-watch | tsunami-advisory | tsunami-advisory | tsunami-advisory |
| High Surf / Rip Current | high-surf-warning | high-surf-warning | high-surf-watch | high-surf-advisory | rip-current | rip-current |
| Marine | storm-warning | storm-warning | storm-watch | small-craft-advisory | high-seas | high-seas |
| Avalanche | avalanche-warning | avalanche-warning | avalanche-warning | avalanche-warning | avalanche-warning | avalanche-warning |
| Civil Emergency | civil-emergency | civil-emergency | civil-emergency | civil-emergency | civil-emergency | civil-emergency |
| Test | test | test | test | test | test | test |
| General | general | general | general | general-adivisory | general | general |

Fallback rows: **six level rows** (kind empty): `weather` in the level's colour; **one category row** (kind and state empty): `weather`, black. (`weather` is the pack's "Weather" design, `wx-weather`.)

All 56 codes used (55 above plus `wx-weather`) exist in the pack's index, in the Weather section, with all four colours (checked in memory against `index.csv`). 32 of the 88 weather designs are unused (listed in open point 8).

**Kinds with no good icon (flagged):**

| Kind | Problem | Default used |
|---|---|---|
| Cold | no cold drawing | the Freeze advisory drawing, all levels |
| Freeze / Frost, Emergency and Warning | no warning drawing | the Freeze watch drawing in red |
| Wind, Advisory/Statement/Other | no advisory drawing | the Wind watch drawing |
| Avalanche | one drawing only (warning) | used for every level; colour carries the level |
| Civil Emergency | one kind covers evacuation, hazmat, child abduction, shelter in place; the pack has separate drawings for these (`evacuation-immediately`, `evacuation-lifted`, `hazmat`, `child-abduction`, `blue-alert`, `shelter-in-place-warning`) | one Civil Emergency drawing for all; splitting needs new alert kinds in the feeder's mapping (open point 7) |
| Severe Thunderstorm below Watch, Smoke, Fire below Watch, Marine, Hurricane | no exact drawing; chosen by name | see table |

Emergency uses the Warning drawing everywhere (there is no Emergency drawing in the pack).

### 2.5 The rows that would be seeded

Platform scope (`CompanyId` null), category 3:

| Group | Kind | State | Icon | Colour | Rows |
|---|---|---|---|---|---|
| Exact | each of the 23 | each of the 6 | section 2.4 table | by level | 138 |
| Level fallback | empty | each of the 6 | `wx-weather` | by level | 6 |
| Category fallback | empty | empty | `wx-weather` | black | 1 |

Total **145** new platform rows (the 38 asset and badge rows stay as they are). Config size: the config answer holds all platform rows, so it grows from 38 to 183 rows (roughly 40 KB uncompressed, 8 KB gzipped, my estimate, not measured). It is fetched only when the version changes. Open point 11 has the alternative.

### 2.6 How the seed stays idempotent (existing behaviour, extended)

`MapIconDefaults.All` gets the 145 weather slots next to the 38 asset ones; `MapIconDefaultsSeeder` is not changed in behaviour:

- A slot that already has a **platform** row is left alone, so an owner's own choice is never overwritten, and a deleted default comes back on the next run.
- A slot whose **icon is not in the library**, or has no file in that colour, goes to `Problems` and is skipped. The run still adds every slot it can. It can be run again after the import; the missing-icon message is de-duplicated per code.
- One change-log row per added slot (so the first run writes 145) and **one platform config version bump per run that adds anything**. That is how "the config version changes when seeds change" is already met; no change needed. A dry run (`?dryRun=true`) lists what it would do and writes nothing.
- If the pack is not imported yet, the first run adds nothing and reports every code. The portal then keeps drawing the round marker in the level colour (client plan, line 95).

The seed table is data in code (kind x level -> code, and a colour per level), the same shape as `KindIcons`; a test checks it (section 2.9).

### 2.7 Refs and config

`GET /api/weather-alerts/refs` (already sends `MapIconKindId` per kind), additive:

| Where | New field | Value |
|---|---|---|
| each kind | `MapIconKindKey` | the map icon kind's key, or absent when `MapIconKindId` is null |
| each level | `MapIconStateId` | `200 + level id` |
| each level | `MapIconStateKey` | the map icon state's key |

Keys are read from `map_icon_kind` and `map_icon_state` (static, 23 + 6 rows) so the catalog stays the one source. The refs ETag is a hash of the content, so it changes by itself when these arrive; no cache key to touch.

**Why a state id on the level without a new column:** the proposal said "add the state id per level". The level table is fixed, so a constant is enough. A column on `weather_alert_level` would be a change to an existing class and a second migration; open point 3 asks.

The config endpoint and its version need **no change**: the Weather category and its icon size are already in `Categories`, and the rows arrive with the seed.

**How the portal resolves an alert marker:** category `weather`, kind = the alert kind's `MapIconKindKey` (null if absent), state = the level's `MapIconStateKey`, through the existing `createMapIconResolver`.

### 2.8 Migration, scripts, what the owner does

One migration, `MapIconsWeatherCatalog`, data only: insert 23 kinds, insert 6 states, update 23 `MapIconKindId`. It touches existing files, so it needs your approval before I build it (rules, section 0):

- `db-model/migration/MapIcons/refs/MapIconKind.cs` and `MapIconState.cs`: constants (additive).
- `MainDatabaseContext.MapIcons.cs`: the `HasData` lists (+23, +6).
- `MainDatabaseContext.WeatherAlerts.cs`: the alert kind seed gets `MapIconKindId` (kept as `HasData` so a fresh `EnsureCreated` database matches; the alternative of a `Sql` update in the migration would leave the model saying null).

Delivery, by the repo's pattern: the migration plus **`map-icons-weather-migration.sql`** generated with `dotnet ef migrations script <previous> <this>` (idempotent per migration id, like the nearby-zone script). **No owner script** (no new table). I never apply it and never use a real database; you apply it by hand, then restart the API.

Pack and missing icons: the **pack must already be imported** on the target database before the seed (section 6 asks whether it is on dev). A missing icon only costs its slots, as in 2.6.

### 2.9 Tests (server)

- **Catalog consistency:** every `WeatherAlertEventKind` seed row has `MapIconKindId = 200 + Id` and a map icon kind with that id in category 3; kind keys are unique; the six states are `200 + level id`.
- **Seed table:** 145 slots, no duplicate (category, kind, state), each kind has six exact rows, colours by level, every level and the category have a fallback row, no platform kind-only row exists.
- **Pack check (runs only when the zip is available, like the existing pack tests):** every code in the seed exists in the pack's Weather section with four colours.
- **Seeder** (existing integration fixture): a first run adds 145 and bumps the version once; a second run adds 0 and does not bump; an owner's changed slot is not overwritten; with `wx-tornado-warning` missing only its slots are reported and the rest added; a dry run writes nothing.
- **Resolver:** the two weather cases added to the shared fixture; a test that resolves (3, kind, level) for all 138 pairs through the seeded rows and finds step 5 every time; an unknown kind gets the level row.
- **Refs:** kinds carry `MapIconKindKey`, levels `MapIconStateId` and key; the existing refs test still passes (additive).

## 3. Portal (for the portal session)

### 3.1 What the server gives you

- `GET /api/weather-alerts/refs`: kinds with `MapIconKindId` and `MapIconKindKey`, levels with `MapIconStateId` and `MapIconStateKey` and the outline `Color`.
- `GET /api/company/map-icons/config`: category `weather` (32 px, centre anchor) and the rows.
- Alerts in the map context carry `EventKindId`, `LevelId`, `IconLat`/`IconLon`, `StartDate`, `HasArea`. Map them with refs to the keys, then `resolver('weather', kindKey, levelKey)`. No new resolver and no new fixture: the existing one passes.
- `MapIconCategoryKey.Weather` already exists in `map-icon-keys.ts`. Add `weatherIconKeys(alert, refs)` next to `assetIconKeys`: the kind key or null, the state key, and a small test.

### 3.2 Where the icon is used

| Place | What |
|---|---|
| Map marker | at the alert's icon point; 32 px; an alert with no shape shows the icon alone |
| Alert list rows | the icon at 20 px next to the headline (same resolver, scaled) |
| Vehicle card line | "Inside tornado warning" or "Near flood watch, 12 km" (from the stay's proximity and distance): a 16 px icon, kind name and level name from refs |
| Legend | one row per level present: the **outline** swatch and the level name, plus a "Starts later" row for upcoming alerts. Not one row per kind |
| Details panel | the icon beside the title |

When the resolver finds nothing (pack not imported, or the seed not run) every place falls back to the round marker in the level colour.

### 3.3 Which alerts get a marker

My refinement of the proposal (the alert list and its "My fleet" and "On this map" views are planned separately):

1. **Always** an alert that has a stay for the company's vehicles (inside or nearby), at any level.
2. **Otherwise** only Emergency, Warning and Watch (Watch is included so a forecast of a tornado watch shows), only when the icon point is inside the view, and at most **150 per view**, ordered by level, then start time. Advisory, Statement and Other appear in the list, not as markers.
3. **Upcoming** (StartDate more than 5 minutes ahead of the portal's clock): same icon at about 60 % opacity, a dashed outline, and "Starts in 3 h" on the card. Not hidden, and its stays are kept.
4. **Test** alerts get no marker unless they have a stay (rare; open point 9).

### 3.4 Palette against outline colours

Keep them **separate**. The outline colour (refs `Color`, drawn on the area) must read on the map layers and has six values, including yellow for Advisory; the icon colour is one of the library's four, a customer's choice. They already differ (default Advisory icon is blue, its outline is yellow) and the pack has no yellow variant, so one cannot be derived from the other. The legend shows the outline colours.

### 3.5 Admin screen

The Weather tab already exists in `AssignmentsGrid` and works as is, since it builds rows and columns from the catalog. With 24 x 7 cells it needs:

- A **sticky header and first column**, and a **search box** over the kind names. For a company, a "Only what I changed" toggle.
- Column headers tinted by the level's default colour.
- Two helpers in the slot dialog, using the existing `PUT /assignments`, no server change:
  - **"Same icon for all levels"**: writes one company row (kind, no state). It fixes icon and colour for every level, and beats the platform rows (section 2.3). The dialog says so.
  - **"Same icon, colour by level"**: writes six exact rows (kind, each level) with the chosen icon and the default level colours.
- A one-line note under the grid: "A row of your own for All kinds at one level overrides every kind at that level" (the existing hint already says a company's choice wins over every default).

### 3.6 Tests (portal)

`weatherIconKeys` (kind present, kind null, unknown level); marker selection (stay always, Warning/Watch/Emergency in view, cap 150, Advisory only in the list, upcoming dimming at the 5-minute edge, Test); the fallback to the round marker; the grid with 24 kinds (filter, the two helpers writing the expected rows); the resolver against the shared fixture again.

## 4. Order of work, and what each step needs from you

| Step | Work | Needs from you |
|---|---|---|
| 1 | Server: constants, `HasData` for kinds and states, the alert kind seed, refs fields, migration `MapIconsWeatherCatalog`, `map-icons-weather-migration.sql`, tests (2.1, 2.7, 2.8, catalog tests) | your OK to touch the existing files listed in 2.8; then you **apply the SQL by hand** and **restart the API**; the portal's API types are regenerated |
| 2 | Server: the weather slots in `MapIconDefaults`, seed tests | the **pack imported** on the target database; then you run `POST /api/map-icons/defaults/seed?dryRun=true`, read `Problems`, and run it for real (owner account). Look at the platform Weather tab afterwards; changes there never get overwritten |
| 3 | Portal: keys helper, markers, list rows, vehicle card, legend | step 1 applied; step 2 for real icons (until then: round markers) |
| 4 | Portal: admin filter, sticky header, the two helpers | steps 1 to 2 |

Steps 1 and 2 can be built together but are applied separately. Each is independently deployable: until step 2 is run nothing visible changes.

## 5. Not in this plan

Mobile maps (they draw their own markers), per-company icon sizes, changing the feeder's alert kinds (including splitting Civil Emergency), the alert list views, and any change to the area outlines or the layer colours.

## 6. Open points for you (each with my default)

1. **Six level states or grouped tiers.** Default: six (2.2).
2. **Defaults by seed endpoint, not migration.** Default: seed endpoint, because icon ids exist only after the import (the existing decision for the asset defaults).
3. **State id per level as a constant `200 + level id`, or a column on `weather_alert_level`.** Default: constant, no new column.
4. **Kind id = `200 + alert kind id`**, and a new alert kind must get its map icon kind in the same script. Default: yes.
5. **Emergency uses the Warning drawing and colour.** Default: yes; a distinct Emergency look can come later through the admin grid.
6. **Generic fallback is `wx-weather`** for the six level rows and the category row. Default: yes.
7. **Gaps (2.4):** Cold, Freeze warning, Wind advisory, Avalanche levels, and splitting Civil Emergency into evacuation, hazmat, child abduction and so on. Default: reuse as in the table; ask the portal owner for the missing drawings; splitting Civil Emergency is a feeder mapping decision I have not touched.
8. **The 32 unused designs:** `app-general-weather`, `app-map-weather-menu`, `blue-alert`, `child-abduction`, `coastal-flood-watch`, `evacuation-immediately`, `evacuation-lifted`, `freeze-watch-2`, `general-2`, `general-app-general-weather`, `hazmat`, `high-seas-warning`, `high-seas-watch`, `ipaws`, `lightening-2`, `other`, `rain-2`, `red-flag-warning`, `road-closure`, `severe-thunderstorm-black`, `severe-thunderstorm-yhellow`, `shelter-in-place-warning`, `special-adivisory`, `tropical-storm-watch`, `weather-2` to `weather-7`, `wind-watch-2`, `wind-watch-3`. Some look like colour variants drawn as separate designs (`yhellow`, `black`), `coastal-flood-watch` and `red-flag-warning` could replace choices above. Default: leave them in the library for the owner.
9. **Test alerts:** marker only with a stay. Default: yes.
10. **Marker policy numbers:** levels Emergency/Warning/Watch, cap 150, 5-minute "upcoming" edge. Default: as in 3.3.
11. **Config growth (38 to 183 rows).** Default: accept; if it matters, the config could later take a `categories` filter so a map with weather off does not fetch the rows.
12. **Change-log noise:** the first seed run writes 145 `AssignmentSet` rows. Default: accept (same as the asset seed).
13. **Have I chosen the right drawings?** I picked from names only. Default: you (or the owner) check the previews in the library or, after the seed, in the platform Weather tab, and change any cell there.
14. **Is the pack already imported on the dev database?** I cannot see it (no database access). Default: assume not until the seed's dry run says so.

## As built (21 Dec 2026, server side, steps 1 and 2)

Built on `main`, **uncommitted**. Steps 3 and 4 (portal) are not started. Decisions: all 14 open points took their defaults; the pack is assumed **not** imported on dev; the user has **not** checked the drawings.

**What is in:**
- `db-model/migration/MapIcons/MapIconWeatherCatalog.cs` (new): the 23 kinds and 6 levels with keys, `KindId(alertKind) = 200 + id`, `StateId(level) = 200 + id`.
- `MainDatabaseContext.MapIcons.cs`: `HasData` for the 23 weather kinds and 6 states. `MainDatabaseContext.WeatherAlerts.cs` and `WeatherAlertEventKind.cs`: the seeded alert kinds carry `MapIconKindId = 200 + Id`.
- Migration `20261221093744_MapIconsWeatherCatalog` (data only: 23 + 6 inserts, 23 updates; Down empty by convention) and `map-icons-weather-migration.sql` (idempotent, from `20261220103307_UpdateCompanyLocationAddCoordinates`). `has-pending-model-changes`: none. No new table, so no owner script.
- `GET /api/weather-alerts/refs`: kinds gain `MapIconKindKey`; levels gain `MapIconStateId` and `MapIconStateKey`. The keys are read from the catalog tables, so a database without the migration sends the ids it has and no keys.
- `MapIconDefaults`: 145 weather slots (138 exact rows, 6 level rows, 1 category row; 183 slots in all). Colour by level as in 2.4. The dry run on an empty library reports **one** line ("The icon pack is not imported: none of the 70 icons ...") instead of one per icon; a partly filled library still reports each missing code once.

**Differences from the plan:** the level's `MapIconStateId` in refs is read from the catalog (null when the state is not there) instead of being a bare constant; the two weather resolver cases are in `MapIconWeatherCatalogTests` and **not** in the shared `MapIconResolution.fixture.json`, because the portal copies of that fixture would have to change in step.

**Tests:** 525 ran (map-icons, weather-alerts, company-map, map-weather): 524 passed, 1 failed. The failure was `MapIconLibraryApiTests.TheCatalogIsOpenToAnySignedInUser` expecting 12 kinds and 4 states (now 35 and 10); fixed, and the map-icons set (55 tests) passes. The whole set was not run again after that fix. The real-pack check ran against the zip on this machine and passed. No mutation checks (skipped on request).

**Drawings that are guesses** (chosen from names only; nobody has looked at them): every cell of section 2.4, most of all Cold, Freeze at Emergency/Warning, Wind at Advisory/Statement/Other, Avalanche, Civil Emergency, and the use of the Warning drawing for Emergency.

**What you do next:**
1. Apply `map-icons-weather-migration.sql` by hand, then restart the API.
2. Make sure the icon pack is imported (the library holds the `wx-` icons).
3. `POST /api/map-icons/defaults/seed?dryRun=true` as portal owner and read `Problems`; then the real run.
4. Look at the platform Weather tab and change any drawing you dislike (changes are never overwritten by the seed).
5. Regenerate the portal's API types (the refs DTOs changed).
