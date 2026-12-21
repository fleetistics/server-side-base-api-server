# Map weather v2 (Weather and Weather Pro): server plan

Status: plan for review, 18 Dec 2026. Nothing is built. It extends `companyMapWeather_spec.md` (v1, merged into `main`, see its "As built" section) and is written for the session that built v1.

## 1. What changes and why

The portal map is moving to the designer's prototype (`C:\Users\kav_7\Downloads\handoff_weather_map.zip`, README and `reference/map-notes.md`). It has two views on one map:

- **Weather** (free): OpenWeather radar only, on or off, and a forecast and the alerts for one picked vehicle.
- **Weather Pro**: mixed layer chips, a 24-hour timeline, alert areas on the map with storm rings on vehicles, an alert list and a forecast for a point.

There are no services yet. The portal chooses the view with a switch, so the server does not gate anything in this version.

The user's decisions (18 Dec):
- radar only in the free view, from OpenWeather
- the v1 dropdown goes; mixed layers are allowed; add Clouds
- alerts come from our feeder, not One Call
- One Call 3.0 is used for the forecast; ignore the 1,000 free calls a day for now
- the 40 km "near a severe storm" rule is built in the feeder by another session
- geocoding (place search) is discussed in another session and is out of scope here

## 2. Facts checked on 18 Dec

All with the keys in `local_configs/local_server.json`. Only status codes and sizes were printed.

- **Radar has a forecast model.** The path is `.../maps/3.0/radars/forecast/{yyyy}/{MM}/{dd}/{HH}/{mm}/{level}/{col}/{row}.webp`, the same scheme as `nowcast`. It has the same 2048 px WebP pictures in 10-minute steps.
  - At 10:20 UTC, frames existed from at least 24 hours back up to 16:00 UTC (+340 min); +350 min was 404. So the edge moves, about 6 hours after a model run.
  - Observed `nowcast` frames stop at the last published time; future times are 404.
  - The forecast values are weaker (red channel max 170 against 253 observed). At the same time, the forecast's wet area was about a third of the observed one (2.1 % against 6.2 % of pixels, overlap 0.21). It is a model, not an observation, and must be labelled as forecast.
- **One Call 3.0** (`api.openweathermap.org/data/3.0/onecall`): key A (the maps key) answers 200; key B (Road Risk) and a fake key answer 401. Re-checked 18 Dec after the user's decision: key B still gets 401, with OpenWeather's message that One Call 3.0 needs a separate "One Call by Call" subscription on that account.
- **Clouds** is a 3.0 frame (`clouds`, percent), marked "new data, beta" in MF5's layer table. Not yet live-checked: check it first.
- **Alerts:** the feeder tables are in `main` (`weather_alert`, `weather_alert_device`, the `weather_alert_*` references). `weather_alert` has `Area`, `AreaSimplified`, `IconPoint`, a bounding box, `AreaVersion`, `LevelId`, `EventKindId`, `IsMarine`, `EndedDate` and `LatestUpdate`. `weather_alert_device` has `WeatherAlertId`, `GpsDeviceId`, `CompanyId`, `EnteredDate`, `LeftDate` and `LatestUpdate`.

## 3. Work, in order

Work on a new branch `map-weather-v2` from `main` (user decision 18 Dec: work in a branch). Do not commit or push without the user's OK. New code goes in `api-server/Controllers/migration/MapWeather/` as in v1, and alert endpoints in `api-server/Controllers/migration/WeatherAlerts/`.

### S1. Clouds layer
- Live-check the `clouds` frame (one call, status and EXIF range only).
- Add `owm3.clouds` to `WeatherLayerRegistry`: percent, grey ramp (transparent under 50 %, as the prototype), opacity 0.42.
- Add `Tier` to the layer DTO: `free` for radar, `pro` for the rest. The portal uses it to build the free view; later a service check can use it on the server.

### S2. Radar forecast frames
- `GET /api/map-weather/radar/frames` returns `LatestObserved` (unix s, as `latest` today), `ForecastFrom` and `ForecastUntil` (the newest forecast frame that exists, found by looking forward in 10-minute steps from now, remembered for 5 minutes, single-flight), and `StepSeconds` 600.
- The tile route stays `/radar/{time}/{z}/{x}/{y}.png`. The server picks the model: `nowcast` up to `LatestObserved`, `forecast` after it, up to `ForecastUntil`. Times outside the window answer 404. Keep the old `latest` endpoint until the portal no longer uses it.
- Same renderer and colours. Check on one real forecast picture that the red channel uses the same dBZ scale. If not, add a per-model scale.
- The PNG cache key gets the model.
- Tests: model choice at the edges, the forecast edge search (fake picture source), validation, cache key.

### S3. Forecast for a point (One Call 3.0)
- `IWeatherForecastSource` with an OpenWeather implementation, so a provider swap stays possible.
- `GET /api/map-weather/forecast?deviceId=` reads the device's position on the server: company check, privacy rules and hidden devices as `CompanyMapDeviceSetReader`. A hidden or foreign device answers 404.
- `GET /api/map-weather/forecast?lat=&lon=` is for a search result or the map centre.
- `GET /api/map-weather/forecast?company=true` is for Pro's "All assets" (user decision 18 Dec): use the caller's company's stored address coordinates. Find where the company address and its coordinates are stored. If the company has no coordinates, answer 404 with a reason code (for example `NoCompanyLocation`); the portal then asks again with the map centre. If no coordinates are stored anywhere in the schema, stop and ask the user before adding a column.
- **Answer:** our own trimmed DTO, metric units (the client converts as for layers):
  - `Current`: temperature, feels like, humidity, wind speed, gust, direction, clouds, visibility, UV, condition id and icon
  - `Minutely`: 60 minutes of precipitation, when present
  - `Hourly`: 48 hours (time, temperature, feels like, precipitation probability, rain and snow mm, wind, gust, direction, clouds, condition)
  - `Daily`: 8 days (min and max, probability, rain and snow, wind, gust, summary, condition)
  - `Timezone`, `Time`, `Attribution`
- Call with `exclude=alerts`, since alerts come from the feeder.
- **Cache:** per location rounded to 0.05° (about 5 km), 10 minutes, single-flight, failures remembered for 60 s. No daily call limit in this version.
- **Key (user decision 18 Dec): One Call uses the Road Risk key.** Read it as `RoadRiskApiKey` (environment `OPENWEATHER_ROADRISK_API_KEY` wins). Keep an optional override `MapWeather:OpenWeather:OneCallApiKey` / `OPENWEATHER_ONECALL_API_KEY`, used only when set, so the key can move without code. Never log it; the startup "where the key came from" line shows which one One Call uses.
  - Today that key gets 401 from One Call (subscription missing; see section 2). Map OpenWeather's 401 to our 503 with a reason code (for example `ForecastNotSubscribed`) and one log line without the key, so the portal can show "Forecast not available".
  - Build and test S3 against the fake upstream. The live check of S3 waits until the user says the subscription is active. Do not switch to the maps key on your own.
- Tests as in v1: fake upstream, mapping, rounding, cache, privacy, key leak search.

### S4. Alerts in the company map context
Add two optional sections to `CompanyMapContextDelta`, using the same cursor protocol (the database time read first, rows with `LatestUpdate` after the cursor).

- **`WeatherAlerts`**: light rows of the active alerts, the same for every company:
  - identity and kind: `Id`, `ProviderId`, `EventKindId`, `LevelId`, `SeverityId`, `IsMarine`
  - text and times: `Headline`, `AreaDescription`, `EffectiveDate`, `OnsetDate`, `EndDate`, `ExpirationDate`
  - geometry: `IconLat`/`IconLon`, the bounding box, `AreaVersion`, `HasArea`

  The description and instructions are not included; they load on demand (S5). An alert that ended or was cancelled since the cursor goes in `RemovedWeatherAlertIds`. A full reload sends all active alerts.
- **`WeatherAlertDevices`**: the company's `weather_alert_device` rows that are open (`LeftDate` null): `Id`, `WeatherAlertId`, `GpsDeviceId`, `EnteredDate`. Rows that closed since the cursor go in `RemovedWeatherAlertDeviceIds`.
  - Hidden devices are left out, because membership would reveal where they are.
  - When the feeder session adds the 40 km "near" rows, carry their kind and distance as well. Agree the column names with that session or the user; do not change feeder tables here.
- **Measure the full-reload size** with today's alerts (about 140 land and 430 marine). Marine alerts are included by default (user decision 18 Dec), with a request flag `includeMarine=false` to leave them out when the user switches them off.
- **Check indexes** on `weather_alert.LatestUpdate` and `weather_alert_device (CompanyId, LatestUpdate)`. Add a migration only if the plans need it; show the user the migration before applying it (Debug builds generate migrations, see the repo's notes).
- **References:** kinds, levels with colours, severities. First look for the repo's existing reference-data pattern. If none fits, add `GET /api/weather-alerts/refs` with an ETag.

### S5. Alert shapes and details
- `GET /api/weather-alerts/areas` returns a GeoJSON FeatureCollection of every active alert's `AreaSimplified`, with properties `id` and `areaVersion` only (styling is the client's).
  - The ETag is a hash of the ids and versions. It is built once per feeder change and kept in memory, and served gzip.
  - Measure its size today and report it. If it is too big, propose vector tiles (`ST_AsMVT`) as a later step; don't build them now.
- `GET /api/weather-alerts/{id}/area?v={AreaVersion}` returns the full `Area`. Simplify it to about 0.001° if it is over a size limit (report the sizes). `Cache-Control: public, max-age=31536000, immutable`.
- `GET /api/weather-alerts/{id}` returns the details:
  - the description and instructions (English, plus French when present), sender, level, severity, urgency, certainty and all times
  - the caller's company's devices in it: current, plus those that left in the last 24 hours with their left time, hidden devices excluded
- All are `AuthAPIController`, any signed-in user of an active company. The device part is filtered by company as the map context is.

## 4. Not in this plan
- Geocoding and place search: another session.
- The 40 km rule: the feeder session.
- History (One Call "timemachine" for accident reconstruction): later.
- Server-side saved views and preferences: the portal keeps them in local storage for now.
- Service gating (who gets Pro): later; `Tier` is there for it.
- Notifications on alert entry: the feeder's v2.

## 5. Tests and checks
- Unit and integration tests as in v1, with no live OpenWeather calls. The test project's 14 stale files on `main` are still the user's call. Use the same temporary exclusion as before and delete it afterwards.
- **One live check at the end**, with a harness outside the repo that does not start the full server (the remote database). It covers:
  - the clouds frame
  - the radar forecast edge and one rendered forecast tile
  - One Call for a fixed point
  - one fake key
- The alert queries run against a local throwaway PostGIS with the migration applied, never the remote database.

## 6. Rules carried over
- Never print, log or write a key; check that the OpenTelemetry tags hold no key.
- Don't start the full api-server with `local_server.json` without the user's OK.
- No commit or push without the user's OK.
- At the end, add an "As built" section to this file.

## 7. Open points for the user
Decided 18 Dec: branch `map-weather-v2`; One Call uses the Road Risk key; marine on by default with a switch; "All assets" uses the stored company coordinates, else the map centre.

Still open:
1. One Call by Call subscription on the Road Risk key's account (the user). The S3 live check waits for it.
2. Hidden devices: left out of alert membership by default. The user did not object; keep it.

## 8. As built (server, 18 Dec 2026)

Branch `map-weather-v2`, nothing committed. DTO names are as written in sections 2 to 5 except where listed here.

**S1 clouds + Tier.** Layer `owm3.clouds` (provider value `clouds`, quantity `cloud-cover`) is appended last (9th). `MapWeatherLayerDto.Tier` is `free` for radar only, `pro` for the rest. `Tiles.FramesUrl` is new. Live: the `clouds` frame answers 200, 1440x1440, EXIF 0 to 100.

**S2 radar forecast.** `GET /api/map-weather/radar/frames` returns `MapWeatherRadarFramesDto { LatestObserved, ForecastFrom?, ForecastUntil?, StepSeconds }` (private, 60 s). `radar/tiles/{frame}/{z}/{x}/{y}.png` now takes a forecast frame: after the observed time and not after the forecast edge, else 404 `RadarFrameNotFound`. Forecast tiles are `private, max-age=600`, not immutable. The edge is found by doubling probes plus a binary search (capped at 24 h), kept 5 minutes. Live 18 Dec: edge 350 min after the latest observed frame; tiles at the edge and 1 h before it render; 10 min past the edge the provider still answers a 350-byte empty tile, which our window check never serves.

**S3 forecast.** `GET /api/map-weather/forecast?deviceId=|lat=&lon=|company=true`: exactly one mode, else 400 `ForecastRequestInvalid`. DTOs `MapWeatherForecastDto` (+ current, minute, hour, day) as designed; no latitude or longitude in the answer. Coordinates round to 0.05 degrees (cache and provider call both), kept 10 min. Errors: 403 `CompanyMapForbidden`, 410 `CompanyMapGone`, 404 `ForecastDeviceNotFound` (foreign, inactive, hidden, no position: all the same), 404 `NoCompanyLocation`, 503 `ForecastNotSubscribed` (One Call 401), 503 `WeatherNotConfigured`, 502 `WeatherProviderFailed`. Key: `OneCallApiKey` / `OPENWEATHER_ONECALL_API_KEY`, else the Road Risk key. `company=true` reads the caller's company address coordinates (see "Company coordinates" below); a company with none answers 404 `NoCompanyLocation`. Not verified live against One Call (subscription still missing); a fake key is refused and does not leak.

**S4 alerts in the map context.** `CompanyMapContextRequest` gains `IncludeWeatherAlerts` and `IncludeMarine` (both default true). `CompanyMapContextDelta` gains `WeatherAlerts` (`WeatherAlertMapDto`: Id, ProviderId, EventKindId, LevelId, SeverityId, IsMarine, Headline, AreaDescription, Effective/Onset/End/ExpirationDate, IconLat/IconLon, Bbox*, AreaVersion, HasArea), `RemovedWeatherAlertIds`, `WeatherAlertDevices` (`WeatherAlertDeviceMapDto`: Id, WeatherAlertId, GpsDeviceId, EnteredDate, **ProximityId, InsideEnteredDate, DistanceM, IsApproaching**: see "Nearby rows" below) and `RemovedWeatherAlertDeviceIds`. Same cursor and overlap as the other sections. Hidden devices are never listed; a stay of a device that became private is removed, and comes back if it turns visible again. A change of the two flags applies from the next change on: ask for a full reload (omit the cursor) to get the new setting at once. Read by `WeatherAlertMapReader`; the device set and privacy rules were extracted into `CompanyMapDeviceSetReader` earlier. Indexes: no migration needed (`IX_weather_alert_active`, `IX_weather_alert_device_company_open`, `EndedDate`, `LeftDate` cover every query). Size: a full reload with 570 alerts (140 land, 430 marine, long synthetic headlines and 12-county area text) is 350 KB uncompressed, so about 600 bytes an alert; real headlines are shorter, gzip cuts it a lot. `GET /api/weather-alerts/refs`: kinds, levels with colours, severities, ETag. **Level colours are fixed in server code** (the level table has no colour column); severity colours come from the table.

**S5 shapes and details.** All `AuthAPIController`, 403/410 as the map context.
- `GET /api/weather-alerts/areas?includeMarine=`: GeoJSON FeatureCollection of `AreaSimplified`, properties `id` and `areaVersion`, geometry always MultiPolygon, 4 decimals. ETag from the ids and versions (a client that holds it gets 304 without any geometry read; the marine switch is part of the tag). Gzip by hand when the client accepts it: a 3000-vertex shape is 55 KB plain, 22 KB gzip.
- `GET /api/weather-alerts/{id}/area?v=`: full `Area`, simplified to 0.001 degrees above 20000 vertices (30000 stored became 138 points, 2.9 KB). `public, max-age=31536000, immutable` only when `v` equals the current `areaVersion`; otherwise `private, no-cache`.
- `GET /api/weather-alerts/{id}`: `WeatherAlertDetailsDto`: texts in English and French, Sender, level, severity, urgency, certainty (ids and names), times, EndedDate, and `Devices` (`WeatherAlertDetailsDeviceDto`: Id, GpsDeviceId, EnteredDate, LeftDate, ProximityId, InsideEnteredDate, DistanceM, IsApproaching): the company's visible vehicles in reach now (inside or nearby), or left in the last 24 h. An alert that ended more than 24 h ago is 404. **Sender is the provider's name** (NWS, ECCC, ...): the alert tables keep no sender name.

**Nearby rows (20 Dec 2026, after merging the weather alerts nearby zone).** `WeatherAlertDevice` rows now mean "in reach": inside the alert's area (`ProximityId` 1) or nearby (2: outside the area, inside its nearby zone). Inside and nearby are the same row: a vehicle driving in keeps its row id and the row comes again in a later delta with the new values (a client replaces by `Id`). The reader and the details query keep nearby rows (the portal shows "N km away") and carry `ProximityId`, `InsideEnteredDate` (null while only ever nearby), `DistanceM` (metres to the area, about 1 km accurate, null while inside) and `IsApproaching` (false while inside) on the map DTO and the details devices. A client that wants only "inside" filters on `ProximityId == 1`. Hidden vehicles are left out for both kinds, a nearby stay of a vehicle that turns private is removed like an inside one, and the marine switch applies to nearby stays too. A nearby vehicle's row changes whenever its distance changes, so it comes again in nearly every delta while the feeder updates it.

**Active alerts, start date, feeder status (21 Dec 2026; replaces the 2-minute grace of 20 Dec).** Source: the feeder session found that OpenWeather alerts often reach the database already past their end (the sender is capped at 500 rows per 10 minutes and backs up, and the feeder's sweep ends them within about a minute), and that the feeder keeps forecast alerts that start up to 2 days ahead, active from creation, and matches vehicles against them early.

- **One rule for "active"** (`WeatherAlertActivity`): `EndedDate IS NULL AND coalesce(EndDate, ExpirationDate) > now`. It is the feeder's own sweep rule (`EndExpiredAsync`). An alert with both dates null is **inactive** (the sweep never ends those). No grace. Used by `WeatherAlertMapReader` (context rows and the stays join), `areas` and `details`. `ReadAsync` takes the request's database time (`now`).
- **Delta removals by time.** Time passing changes no row, so a delta also puts into `RemovedWeatherAlertIds` every alert not ended by the feeder whose `coalesce(EndDate, ExpirationDate)` is in `(since, now]`, merged with the ones the feeder ended after the cursor (an id is listed once; a client ignores ids it does not know), and the company's open stays of those alerts into `RemovedWeatherAlertDeviceIds` (hidden vehicles left out, as for closed stays). A renewal moves the end forward, the alert changes (`LatestUpdate`) and comes back; a delta sends the open stays of every alert it carries, because their own rows did not change.
- **`areas`.** The set of alerts and the ETag are computed per request with `now` from the clock and are made from the active set, so an alert that expires leaves the shapes and the ETag changes with no feeder write. Nothing is cached on the server (the response is `private, no-cache`), so there is no cache to keep short. `details`: an alert that is not active is history, readable for 24 hours after its end (`EndedDate`, else its end time, else the last message time when it has no end time), then 404.
- **`StartDate`** (`DateTime?`, Unix seconds like every date) on `WeatherAlertMapDto` and `WeatherAlertDetailsDto`: `coalesce(OnsetDate, EffectiveDate, FirstSentDate)`. There is no `IsUpcoming` flag: it would go stale in rows the delta does not resend. The portal compares `StartDate` with its clock and treats a start more than 5 minutes ahead as upcoming. Upcoming alerts and their stays are not filtered out.
- **`GET /api/weather-alerts/status`** (signed-in active member of the company; 403 / 410 as the other alert endpoints; no company data in the answer): `{ LifecycleLastSuccess, OpenWeatherInboxNewest, Stale, StaleReasons }`. It reads `weather_alert_feed_state` (job `lifecycle`) and the newest `weather_alert_inbox.ReceivedDate`. `StaleReasons` has `LifecycleStale` when the lifecycle job's `LastSuccessDate` is older than `WeatherAlerts:FeederStaleSeconds` (default 180) or the job never ran, and `OpenWeatherInboxStale` when the newest inbox row is older than `WeatherAlerts:OpenWeatherStaleMinutes` (default 30) or the inbox is empty; `Stale` is true when there is at least one. The answer is cached 30 s (`WeatherAlertStatusCache`, one copy for everyone).
- **Not done here:** trimming alerts by the company's area (a separate decision); no feeder change.

**Questions for the user about the feeder (not done, feeder untouched).** (1) Should the feeder skip an OpenWeather alert that arrives already past its end, instead of creating it and ending it a minute later? It would save the insert, the sweep and the matching run; the API no longer shows such an alert either way. (2) Should the feeder hold the vehicle matching of a forecast alert until its start time (or a short time before it)? Today vehicles are matched against alerts that start up to 2 days ahead, so a stay can exist long before the hazard; the portal shows those as upcoming by `StartDate`, and the stays are sent as they are. Holding the matching would mean fewer rows and no "inside an alert that has not started" stays, but the early warning "this vehicle is in the area of tomorrow's storm" would be gone.

**Company coordinates (20 Dec 2026).** `crm_company_location` (class `db_model.Contacts.CompanyLocation`) has nullable `Latitude` and `Longitude` (double). Migration `20261220095435_UpdateCompanyLocationAddCoordinates` (two AddColumn only; Down empty by repo rule; regenerated after merging main, so it follows `20261218132927_GeocodingCreate`): generated, NOT applied anywhere. Existing rows stay null.
- Write: `PUT/POST /api/contacts/companies` `Locations[]` (`ContactLocationDto`) accepts `Latitude`/`Longitude` and returns them. 400 when only one of the two is sent, or when latitude is outside -90..90 or longitude outside -180..180. An update that sends no coordinates for an address whose text (street, city, state, zip) did not change keeps the stored ones (an older form must not wipe them); a changed address with no coordinates clears them. Clearing coordinates without changing the address is not possible through this endpoint.
- Read: `CompanyLocationForecastLocation` (replaces `NoCompanyForecastLocation`) takes the caller's company addresses that have both values, job sites first, lowest id; out-of-range hand-filled values count as none.
- **Still open: nothing fills the columns.** By hand in the database today, or from geocoding later (a geocoding design is being discussed in another session; nothing here geocodes). The portal's address form does not send or show the two fields yet.

**Address fallback for `company=true`, step A (20 Dec 2026).** With no stored coordinates, the best address is looked up and its place is used for the forecast; the result is NOT written back to the columns (waits for MapTiler's storage terms, open point 7 of `geocoding_spec.md`).
- Port: `ICompanyAddressLocator.LocateAsync(CompanyAddress, ct)` returns coordinates or null (`CompanyAddress` = Street, City, State, PostalCode, Country: the fields of `exs.Geocoding.GeoSearchRequest`'s structured search). Registered default `NoCompanyAddressLocator` finds nothing, so behaviour is unchanged until step B. **The stored address has no country column, so `Country` is always null** (see step B).
- Best address: `ICompanyForecastLocation.ReadBestAddressAsync`: job sites first, then lowest id, skipping addresses with no text at all; an address without text never reaches the locator.
- `CompanyAddressPlaceCache` (singleton): per company and address (an edited address is looked up at once), single flight, a place kept 10 min, "nothing" or a failure 60 s, the lookup has its own 10 s limit and is not cancelled by one caller. A throw, nothing, or a place outside the valid range all answer 404 `NoCompanyLocation`. One log line per lookup: company id and outcome (exception type on failure), never the address or a key. The forecast cache then rounds to 0.05 degrees as before.
- **Step B (not started; needs `geocoding` merged into main and this branch rebased):** an adapter on `IGeocoder.SearchAsync`: structured search (`GeoSearchRequest` with Street, City, State, PostalCode, Country; `Query` null), `Usage = Interactive` (not Bulk), `Limit = 1`, first place's Latitude/Longitude; `Status != Found` is null; registered in DI only when `Geocoding:Enabled` is true (replacing the default). Open for step B: where the country comes from, since nothing stores it (a default from the company, or the geocoder's coverage guess); and that MapTiler results may not be stored (`MayStore` false), which is why nothing is written back.
- Migration order: done 20 Dec. `geocoding` was merged into this branch (merge commit `3cd3468`); `DiHelper.cs` kept both sides; the snapshot was taken from main and the coordinates migration regenerated against it. Release build and 370 tests pass (321 map weather + 49 geocoding API tests).

**Tests.** The test project does not compile on `main` (14 stale files); results were run with a temporary local exclusion that is deleted again. Alert queries ran against the test fixture's PostGIS container, not the remote database.
