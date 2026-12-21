# Weather Pro saved places: server plan for review

Status: **plan only** (21 Dec 2026). No code, migration or database was touched. Nothing is built until the user has read this and answered section 5.

Related: `companyMapWeather_v2_plan.md` (map weather API), `companyMapWeatherIcons_plan.md` (format and branch rules), the portal's `companyMapWeatherPlaces_client_plan.md` (the other half).

## 0. In one page

- A Weather Pro user can **save a named place** (a name and a point on the map) and open it again later. Saved places belong to **one user in one company** and follow the person across browsers.
- One new table, `map_weather_place`, and four small endpoints under `/api/map-weather/places`.
- **No provider calls.** Saving, listing and deleting never touch geocoding or One Call.
- **No geocoder text is stored.** A place is the user's own name plus coordinates. Reason: the geocoding service (`exs.geocoding`, MapTiler first) has an open question about storing its results (the Step B note: "no write-back until the MapTiler storage terms are confirmed"). A name the user types is the user's data. The portal may prefill the name from a search result, but the server stores only what it is sent as the name.
- Because this is a new table there **is** an owner script (`map-weather-places-owner.sql`), as for the other new tables.

## 1. What to read first

`MapWeatherController.cs` (conventions: `AuthAPIController`, `UserId`, `CompanyId`, `Fail(...)`, `weatherOff()`), the `MapIcons` entities and `MainDatabaseContext.MapIcons.cs` (table and index style, snake_case names), `map-icons-migrations.sql` and `map-icons-owner.sql` (how the idempotent script and the owner script look), and how another per-user table references the user and company tables (foreign keys and delete behaviour). Do not guess these; copy the closest existing table.

## 2. Table `map_weather_place`

| Column | Type | Rule |
|---|---|---|
| `Id` | int, identity | key |
| `UserId` | int | required, foreign key to the user table |
| `CompanyId` | int | required, foreign key to the company table; the company of the caller's token |
| `Name` | text, max 60 | required, trimmed, not empty |
| `Latitude` | double | -90 to 90 |
| `Longitude` | double | -180 to 180 |
| `Zoom` | real, null | 0 to 22; the map zoom to restore, null = keep the current zoom |
| `CreatedDate` | timestamptz | server `now()` |

- **Unique index** on `(UserId, CompanyId, lower(Name))`: no two places with the same name for one person in one company, ignoring case.
- **Foreign keys:** follow the rule the other per-user tables use (read first). If there is none, cascade on delete of the user and the company, so nothing is left behind.
- Entity in `db-model/migration/MapWeather/MapWeatherPlace.cs` (new folder), mapped in a `MainDatabaseContext.MapWeather.cs` partial like the other features.
- One EF migration from a **Release** build only (a Debug build generates its own migrations). Stage files by explicit path.
- Scripts at the repo root, idempotent like the others: `map-weather-places-migration.sql` and `map-weather-places-owner.sql`.

## 3. Endpoints (all need the bearer token; scoped to `UserId` and `CompanyId` of the token)

| Call | Behaviour |
|---|---|
| `GET /api/map-weather/places` | The caller's places, sorted by name (case-insensitive). `Cache-Control: no-store`. |
| `POST /api/map-weather/places` | Body `{ Name, Latitude, Longitude, Zoom? }`. 201 with the new place. 400 `PlaceInvalid` (empty or too long name, coordinates or zoom out of range, NaN). 409 `PlaceNameTaken`. 409 `PlaceLimitReached` at **20** places. |
| `PUT /api/map-weather/places/{id}` | Rename only: body `{ Name }`. Same name rules. 404 for a place that is not the caller's. Optional; build it last and drop it if it grows. |
| `DELETE /api/map-weather/places/{id}` | 204. 404 when the place does not exist or is somebody else's (the same answer for both, so ids cannot be probed). |

- Wire format: dates as Unix seconds, null properties omitted, like the rest of the API. The DTO is `MapWeatherPlaceDto { Id, Name, Latitude, Longitude, Zoom?, CreatedDate }`.
- Enabled switch: answer like the other `/api/map-weather` endpoints when `MapWeather:Enabled` is off (404 `weatherOff()`), so a switched-off feature has one behaviour.
- The 20-place cap is a constant next to the endpoints (`MapWeatherPlaceLimits`), not a setting, until someone asks.
- A place's company must be the token's company; never accept a company id from the body.

## 4. Tests (Testcontainers, like `WeatherAlertsApiTests`)

- Create, list (sorted, only mine), rename, delete; a second delete answers 404.
- **Isolation:** user B and a user of another company cannot list, rename or delete user A's place (404 for the id calls, an empty list).
- Same name twice: 409, also with different letter case or surrounding spaces; the same name for a different user is fine.
- The 21st place: 409 `PlaceLimitReached`; after a delete the next create works.
- Validation: empty name, 61 characters, latitude 91, longitude -181, zoom 23, NaN: all 400 with the code.
- No token: 401. Feature switch off: 404.
- Schema test: the unique index and the foreign keys exist after the migration; running the SQL script twice changes nothing.

## 5. Work order, rules and open points

1. Entity, context, Release migration, the two SQL scripts. 2. Endpoints and DTOs. 3. Tests. 4. A short "As built" section at the end of this file.

- Work on a **branch** (`weather-places`, from `main`), not on `main`. Commit nothing and push nothing without the user's OK.
- Do not run the full api-server against `local_server.json` (it points at a real remote database and a Development start migrates it). Tests use Testcontainers; the SQL scripts are for the user to apply.
- Never print keys or connection strings.

Open points for the user:
1. Cap of 20 and name length of 60: fine?
2. Should a place ever be shared with the whole company? This plan says no (per user only).
3. Is the rename call wanted in the first version, or only create and delete?

## 6. As built (21 Dec 2026)

Built on branch `weather-places` (from `main` 26d024e), uncommitted. The three open points took the plan defaults: cap 20, name 60, per user only, rename included.

**Files**
- New: `db-model/migration/MapWeather/MapWeatherPlace.cs` (entity and `MapWeatherPlaceLimits`), `main-database/DatabaseContext/migration/MainDatabaseContext.MapWeather.cs`, `api-server/Controllers/migration/MapWeather/MapWeatherPlacesController.cs`, `.../Dto/MapWeatherPlaceDtos.cs`, `.../Services/MapWeatherPlaceService.cs`, migration `20261221133502_MapWeatherPlaces` (+ Designer), `map-weather-places-migration.sql`, `map-weather-places-owner.sql`, `tests/api-server.IntegrationTests/MapWeather/MapWeatherPlacesApiTests.cs`.
- Edited (one line each): `MainDatabaseContext.cs` (calls `createMapWeatherModel`), `DiHelper.cs` (registers `IMapWeatherPlaceService`), and the model snapshot (by `dotnet ef`).

**Differences from the plan**
- The creation time column and the DTO property are **`CreationDate`**, not `CreatedDate`: `ai-rules/db-structure.md` section 12.2 forbids the older name. On the wire it is still unix seconds. The portal types must use `CreationDate`.
- `Zoom` is `double` (database `double precision`), not `real`: the rules fix measurements as `double`.
- The unique name is not a `lower(Name)` expression index. The `Name` column uses the existing `case_insensitive` collation (as `User.UserName`), so a plain unique index on (UserId, CompanyId, Name) ignores case, and a list sorted by name is case-insensitive too. The collation already exists in every database, so the script does not create it.
- The request fields `Latitude` and `Longitude` are nullable in the request class, so a missing one is 400 `PlaceInvalid` and never a silent 0.
- A place is found by id, user **and** company: another user's place and another company's place are both 404 `PlaceNotFound`.
- Two saves of the same name at the same moment: the unique index decides, and the loser gets 409 `PlaceNameTaken`, not a 500.
- Both foreign keys are `Cascade` (the owner or the company is deleted, the places go), as for the other rows owned by a user.

**Endpoints** (all under `/api/map-weather/places`, token user and company, `MapWeather:Enabled` off = 404 `MapWeatherOff`): GET list (`Cache-Control: no-store`), POST 201 (400 `PlaceInvalid`, 409 `PlaceNameTaken`, 409 `PlaceLimitReached`), PUT `/{id}` rename 200, DELETE `/{id}` 204; 404 `PlaceNotFound`.

**Tests** (`MapWeatherPlacesApiTests`, 30 cases, all pass): no token 401, switch off 404, create/list/rename/delete with shapes and sort order, isolation (another user, another company), name clash with case and spaces, rename clash, the 21st place and room after a delete, the limit per company, 12 invalid bodies and NaN/Infinity, the limits of the values themselves, a bad rename, the unique index and both foreign keys with cascade, and the SQL script (recreates exactly the table the model builds, twice, history row once; no drop or delete).

**Not verified:** nothing was applied to a real database and the full api-server was never started (the script ran only against a throwaway test container). No provider, geocoder or browser was involved. No mutation checks were run.

**What you do next:** apply `map-weather-places-migration.sql`, then `map-weather-places-owner.sql`, restart the API, regenerate the portal's API types (`CreationDate`).
