# Company map weather: server specification for review (version 1)

The client half is `client-side-base-portal/companyMapWeather_client_spec.md`. The discussion, key tests and the list of decisions are in `client-side-base-portal/companyMapWeather_handoff.md` (section 8 is the decided scope).

## 1. Purpose and scope

The portal map gets a single-choice **Weather** dropdown. Each item in it is a weather layer. This service:

1. tells the portal which layers exist (the **layer list**);
2. serves the data of each layer, holding the provider keys and caching what it fetched, so the browser never sees a key and the provider sees one request per picture, not one per user;
3. does it through **providers** behind small interfaces, so that other providers (RainViewer, Environment Canada radar, a paid one) can be added later as new adapters and new list entries, without changing the portal.

**Version 1:** one provider, OpenWeather. Its parts are separate providers because they need different keys and APIs: Maps 3.0 data frames, Maps 3.0 radar, Road Risk. On for everyone, no roles, no free or paid levels.

**Not in version 1, but the design leaves room for it:** lightning, storms, other providers, per-role or per-company layer lists, history and forecast (time slider, accident reconstruction). Every data request already carries its time (section 4.4).

## 2. Facts this design rests on

Checked on 16 Dec 2026, so check them again before building:

- **Keys.** MF5 has two OpenWeather keys, both in plain text in the MF5 website source. Key A (`API_KEY`) answers the 3.0 frames and the 3.0 radar; key B (`API_KEY_1`, also `LIGHTNING_API_KEY`) answers Road Risk and the lightning stream, and gets 401 on the 3.0 frames and radar. Both keys got 200 on the 2.0 tiles. A made-up key got 401 on everything.
- **3.0 data frames.** `https://maps.openweathermap.org/maps/3.0/gfs025/{path}/{yyyy}/{mm}/{dd}/{hh}/00/0/0/0.jpg?appid=KEY`. One greyscale JPEG per layer and hour, about 1440 x 1440 px, the whole world in Web Mercator. The value range is in the picture's EXIF description: `data_min`/`data_max`, or for wind `u_min`, `u_max`, `v_min`, `v_max` (red = east-west, green = north-south). 0.25 degree data (about 28 km). Frames exist from about 30 days back to about 7 days ahead, hourly. Key A got 200 on `precipitation`, `precipitation_intensity`, `snow_depth`, `temperature` and `wind` for the current hour; sizes 27 to 160 KB.
- **3.0 radar.** `https://maps.openweathermap.org/maps/3.0/radars/{nowcast|forecast}/{yyyy}/{mm}/{dd}/{hh}/{mm}/{level}/{col}/{row}.webp?appid=KEY`: a pyramid of 2048 px grey WebP pictures every 10 minutes, red channel = dBZ with the range in the EXIF at the end of the file. The newest nowcast frame is often not published yet; look back up to 3 hours.
- **MF5 already renders radar tiles on the server**: `sources_mf5\mf5.apiServer\mf5.ApiServer\mf\WeatherRadar\` (10 files, about 790 lines; commit `832b073`) with 78 test methods in `mf5.ApiServer.Tests\WeatherRadar\`. It serves `GET api/WeatherRadar/Latest` and `GET api/WeatherRadar/Tile/{time}/{z}/{x}/{y}.png` (z 0 to 12, frames within the last 2 hours), with a picture LRU, a tile memory cache, shared in-flight work and an upstream concurrency limit. It was verified against the real radar on 19 Oct and never deployed.
- **Road Risk.** `POST https://api.openweathermap.org/data/2.5/roadrisk?appid=KEY` with `{"track":[{"lat","lon","dt"}...]}`, one answer per point: `weather` (temp, wind_speed m/s, wind_deg, precipitation_intensity mm/h, dew_point), `road` (`state`, `temp`) and `alerts` (`sender_name`, `event`, `event_level` 0 to 4). `dt` from 1 year back to 5 days ahead. The page documents only two road states, 0 (no report) and 16 (black ice warning), promises the road fields for the US and the EU only, does not say the maximum number of points, and gives no unit for `road.temp` (the values look like kelvin). It is listed under the "Expert" tier. Tested with key B: 200 for Chicago now, +1 hour and -30 days, and for Toronto (a `road.temp` came back, `state` 0); key A 401.
- **The new-gen API** already references SkiaSharp 4.155.0 (MF5's renderer was written on 3.119.4: check the API differences when porting), registers `AddMemoryCache()` and `AddHttpClient`, and reads API keys as "setting, else an environment variable", never logged (`AiModelSettings.ResolveApiKey` and `Describe`).
- **Company map rules** (`companyMapContext_spec.md`): the caller's company comes from the token, the caller must be an active user of an active Account company (403 and 410 otherwise), and a private device's position must never reach a client.

## 3. Providers

Three interfaces, one per kind of data. Version 1 has one implementation of each.

| Interface | Gives | Version 1 implementation |
|---|---|---|
| `IWeatherFieldSource` | the picture of a data layer for one hour, as bytes | `OpenWeatherFieldSource` (3.0 frames, key A) |
| `IWeatherTileSource` | the newest frame time, and a PNG tile for a frame, z, x, y | `OpenWeatherRadarTileSource` (the port of MF5's `WeatherRadar`, key A) |
| `IRoadConditionSource` | road and weather values for a list of points and times | `OpenWeatherRoadRiskSource` (key B) |

Later: RainViewer, LibreWXR and Environment Canada radar are each one more `IWeatherTileSource`; lightning and storms get their own interfaces when they are specified.

The **layer registry** (`WeatherLayerRegistry`) is the list of layers and, for each, which source and which provider value it uses (for example the frame path `temperature`). In version 1 it is code, not database rows. A per-role or per-company list later filters this registry; nothing else changes.

## 4. Endpoints

All under `/api/map-weather`, in a `MapWeatherController : AuthAPIController`, so every call needs the portal's bearer token. Every caller with a valid token may use the layer list, fields and radar (they are not company data). Road conditions are company data and apply the company map's caller and company checks (section 4.5).

When the switch `MapWeather:Enabled` is false (section 7), the layer list answers with `Enabled: false` and an empty list, and every data endpoint answers 404.

### 4.1 Layer list

`GET /api/map-weather/layers` returns `MapWeatherLayersDto`:

```text
MapWeatherLayersDto
  Enabled : bool
  Layers  : List<MapWeatherLayerDto>      in the order of the dropdown

MapWeatherLayerDto
  Key          : string     stable id, e.g. "owm3.temperature"; the client stores the user's choice by it
  Name         : string     the dropdown label
  Kind         : "field" | "tiles" | "vehicles"
  Provider     : string     "openweather"; for display and logs only
  Attribution  : string     shown on the map while the layer is on
  Quantity     : string     what the values are, which fixes the unit the client converts from (table below)
  ColorStops   : List<[number, string]>   value in the base unit of Quantity, CSS colour (alpha allowed); the client builds its colour table and legend from it
  Opacity      : number     default opacity of the layer, 0..1
  Time         : { StepSeconds, BackSeconds, AheadSeconds }   which times the layer has; version 1 asks only for "now"
  Field?       : { Variable: "scalar" | "wind-speed" | "wind-direction" }         Kind "field" only
  Tiles?       : { LatestUrl, TileUrl, TileSize, MinZoom, MaxZoom }             Kind "tiles" only; TileUrl has {time}, {z}, {x}, {y}
  Vehicles?    : { Url, RefreshSeconds }                                          Kind "vehicles" only
```

| Quantity | Base unit | Used by |
|---|---|---|
| `temperature` | °C | Temperature |
| `precipitation-amount` | mm | Accumulated Precipitation |
| `precipitation-rate` | mm/h | Precipitation Intensity |
| `snow-depth` | m | Depth of Snow |
| `wind-speed` | m/s | Wind Speed, Wind Direction |
| `radar-reflectivity` | dBZ | Radar (no value readout; the legend says "light" to "heavy") |
| `road-surface-temperature` | °C | Road Conditions |

The answer is the same for every caller in version 1. It sends `Cache-Control: private, max-age=300`.

### 4.2 The version 1 list

| Key | Name | Kind | Source | Provider value | Time |
|---|---|---|---|---|---|
| `owm3.radar` | Radar | tiles | 3.0 radar, nowcast | `radars/nowcast` | step 600 s, back 2 h, ahead 0 |
| `owm3.precipitation` | Accumulated Precipitation | field | 3.0 frame | `precipitation` | step 3600 s, back 30 d, ahead 7 d |
| `owm3.precipitation_intensity` | Precipitation Intensity | field | 3.0 frame | `precipitation_intensity` (file in mm/s, `Scale` 3600 to mm/h) | as above |
| `owm3.snow_depth` | Depth of Snow | field | 3.0 frame | `snow_depth` | as above |
| `owm3.temperature` | Temperature | field | 3.0 frame | `temperature` | as above |
| `owm.road` | Road Conditions | vehicles | Road Risk | | refresh 300 s |
| `owm3.wind_speed` | Wind Speed | field | 3.0 frame | `wind`, `Variable` wind-speed | as the frames |
| `owm3.wind_direction` | Wind Direction | field | 3.0 frame | `wind`, `Variable` wind-direction | as the frames |

The order is the one of the user's mockup, with Radar first (added after the mockup). The client adds "None" itself. The colour stops are MF5's (`owm3-frames.ts`, table `LAYERS`, and `RadarColorRamp.cs`); the wind ramp is the one commented out in MF5 (open point 6), and Wind Direction carries the same stops as Wind Speed (its arrows are coloured by speed). Each frame layer also carries the provider's `Scale` and `Offset` in the registry, which the server uses to describe the file to the client (section 4.3).

### 4.3 Field pictures

`GET /api/map-weather/fields/{key}/{hour}`, where `hour` is unix seconds, a multiple of 3600.

- **Answer:** 200 with the provider's JPEG **byte for byte** (`image/jpeg`), because the value range is in its EXIF and a re-encoding would change the values. Plus two headers that save the client from guessing: `X-Weather-Scale` and `X-Weather-Offset` (the registry's numbers; the client computes `(min + pixel / 255 * (max - min)) * scale + offset`).
- **Validation:** 404 for a key that is not a `field` layer; 400 for an hour that is not a multiple of 3600 or outside the layer's `Time` window around now.
- **Upstream failure:** 404 when the provider says the frame does not exist (a future hour not published yet); 502 when the provider fails or times out; 503 when the key is not configured.
- **Cache:** a memory cache keyed by provider value and hour, so Wind Speed and Wind Direction share one download. Size-limited (`FieldCacheMegabytes`, default 64; a frame is 27 to 160 KB). A past hour is kept for a day, the current and future hours for 15 minutes (the provider may publish a newer model run). Concurrent requests for the same picture share one download. A failure is remembered for 60 s so a broken hour is not asked again by every user.
- **Browser cache:** `Cache-Control: private, max-age=900` for the current and future hours, `private, max-age=86400` for past hours.

### 4.4 Radar tiles

The MF5 radar service, ported, behind the new routes:

- `GET /api/map-weather/radar/latest` returns `{ "Time": unixSeconds }`, the newest published nowcast frame (a multiple of 600), or 404 when none was found in the last 3 hours. `Cache-Control: private, max-age=60`.
- `GET /api/map-weather/radar/{time}/{z}/{x}/{y}.png` returns a 256 px PNG tile. 400 for a time that is not a multiple of 600 or outside the last 2 hours, or z outside 0 to 12; a transparent tile where there is no echo. `Cache-Control: private, max-age=3600, immutable` (a frame's tiles never change).

Changes from MF5: the routes, the authenticated base controller (MF5's was public), the settings section (section 7) and the switch. The decoding, geometry, colour ramp, caches and tests come over as they are. The window stays "the last 2 hours" in version 1; a slider later widens it and adds the forecast pictures.

### 4.5 Road conditions

`GET /api/map-weather/road` returns the road state at the **current position of every visible device of the caller's company**:

```text
MapWeatherRoadDto
  Items : List<MapWeatherRoadItemDto>

MapWeatherRoadItemDto
  DeviceId          : int
  Time              : long     unix seconds of the provider's answer
  Latitude, Longitude : double  the position that was asked about (so the client can tell how old it is)
  RoadState         : int      provider value: 0 no report, 16 black ice warning, others passed on as they come
  RoadTempC?        : double   road surface temperature in °C (converted from the provider's kelvin)
  AirTempC?         : double
  PrecipitationMmH? : double
  WindMs?           : double
  Alerts            : List<{ Event: string, Level: int, Sender: string }>   Level 0 unknown, 1 green, 2 yellow, 3 orange, 4 red
```

- **Callers and companies:** the same checks and answers as the company map context: 403 when the caller is not an active user of the company, 410 when the company is not an active Account company.
- **Which devices:** the device set of the company map (`companyMapContext_spec.md` section 6.3) with a Visible map state and a position. **A hidden (private) device is left out completely**: its road state would reveal where it is.
- **The server reads the positions itself.** The client does not send them, so a client cannot use the endpoint to look up any place it likes.
- **Cache per device:** an entry holds the position asked about, the time and the answer. A device is asked again only when its entry is older than `RoadRefreshMinutes` (default 15) or it has moved more than `RoadMoveKm` (default 5) from the position asked about. Several users of a company and repeated polls therefore cost no provider calls. Entries of devices not seen for a day are dropped.
- **Batches:** the devices due for a refresh are sent in batches of `RoadBatchSize` points (default 50, until the provider's limit is known: open point 2), `dt` = now, at most `UpstreamConcurrency` batches at once. A batch that fails leaves those devices out of this answer (their previous entries, if any, are still used up to twice `RoadRefreshMinutes`), and the failure is logged once per minute, not per device.
- **Answer time:** at most `RoadAnswerSeconds` (default 8). Batches still running after that finish in the background and fill the cache for the next poll; the answer carries what is ready.
- **Volume:** 500 devices refreshed every 15 minutes is about 48,000 points a day for one company. How OpenWeather counts them (per request or per point) is open point 2.

## 5. Why a server in the middle

- **Keys:** both MF5 keys are readable in the MF5 website source today. The portal's keys live only in the server's environment.
- **One download per picture:** every user of every company shares the same frames and radar tiles.
- **Provider changes stay on the server:** a new provider is a new adapter and a new registry entry; the client draws by `Kind`.
- **Road conditions need the server anyway**, for the device positions and the privacy rule.

## 6. Time

Every data request names its time: the hour for fields, the 10-minute frame for radar. Version 1 asks only for "now" (the current hour, the newest radar frame), but the server already accepts any time inside each layer's `Time` window, so the time slider and accident reconstruction need no server change for frames. For radar, a slider needs the window widened and the forecast pictures added (MF5 has nowcast only). Road Risk takes any `dt` from 1 year back to 5 days ahead; a "road at this place and time" endpoint for accident reconstruction is a separate later endpoint, not this one.

## 7. Settings

Section `MapWeather`, every value optional:

| Setting | Default | Meaning |
|---|---|---|
| `Enabled` | true | the one switch: false hides weather for everyone (section 4) |
| `OpenWeather:MapsApiKey` | none | key A; environment variable `OPENWEATHER_MAPS_API_KEY` wins |
| `OpenWeather:RoadRiskApiKey` | none | key B; environment variable `OPENWEATHER_ROADRISK_API_KEY` wins |
| `OpenWeather:FramesBaseUrl` | `https://maps.openweathermap.org/maps/3.0/gfs025` | |
| `OpenWeather:RadarBaseUrl` | `https://maps.openweathermap.org/maps/3.0/radars` | |
| `OpenWeather:RoadRiskUrl` | `https://api.openweathermap.org/data/2.5/roadrisk` | |
| `FieldCacheMegabytes` | 64 | |
| `RadarMaxCachedPictures`, `RadarTileCacheMinutes` | 24, 30 | as MF5 |
| `UpstreamConcurrency`, `UpstreamTimeoutSeconds` | 6, 15 | per provider |
| `RoadRefreshMinutes`, `RoadMoveKm`, `RoadBatchSize`, `RoadAnswerSeconds` | 15, 5, 50, 8 | section 4.5 |

**Keys** are never logged, returned or put in an error. A missing key does not stop the server: the start-up log says which keys are missing (like `AiModelSettings.Describe`), the layers that need it are still listed, and their data endpoints answer 503, so the portal shows "weather data not available". The keys go only into the query string of the provider's own requests; the HTTP client's request logging must not log those URLs (check the OpenTelemetry HTTP instrumentation in `Program.cs`, which records URLs).

## 8. Files

In `api-server/Controllers/MapWeather/`:

| File | Contents |
|---|---|
| `MapWeatherController.cs` | the five endpoints |
| `Dto/MapWeatherDtos.cs` | the DTOs of section 4 |
| `MapWeatherOptions.cs` | settings and key resolution |
| `WeatherLayerRegistry.cs` | the list of section 4.2 |
| `Sources/IWeatherFieldSource.cs`, `IWeatherTileSource.cs`, `IRoadConditionSource.cs` | the provider interfaces |
| `Sources/OpenWeather/OpenWeatherFieldSource.cs` | frames, with the cache of section 4.3 |
| `Sources/OpenWeather/Radar/*` | the port of MF5's `WeatherRadar` |
| `Sources/OpenWeather/OpenWeatherRoadRiskSource.cs` | the Road Risk client |
| `Services/RoadConditionService.cs` | devices, privacy, per-device cache, batches (section 4.5) |

The device set and privacy rules are read through the company map context's existing queries, not a copy of them. If they are private to `CompanyMapContextService`, extract the selection into a small shared reader first, without changing its behaviour (its tests must still pass).

## 9. Tests

Unit and integration tests in `tests/api-server.IntegrationTests`, with fake sources. **No test calls OpenWeather.**

1. The layer list: the order, keys and kinds of section 4.2; `Enabled: false` gives an empty list and 404 on every data endpoint.
2. Fields: a known key and hour pass the fake picture through byte for byte with the scale and offset headers; an unknown key 404; an hour not on the hour or outside the window 400; a missing key 503; a provider error 502 and remembered for 60 s; two concurrent requests make one download; Wind Speed and Wind Direction share it.
3. Radar: MF5's 78 test methods ported to the new names; plus 401 without a token.
4. Road: only the caller's company; a hidden device (by its own or its user's privacy row) never appears; a second call within `RoadRefreshMinutes` makes no provider call; a device that moved more than `RoadMoveKm` is asked again; batches of `RoadBatchSize`; a failing batch leaves only its devices out; kelvin converted to °C; 403 and 410 as the context.
5. Keys: no test output, log line or error body contains the configured key (use a recognisable fake key and search for it).
6. A manual check against the real OpenWeather with the real keys, once, before the portal work is merged: the five frame layers for the current hour, the newest radar frame and a few tiles, Road Risk for three company devices.

## 10. Rollout

1. Settings, the registry, the layer list and the switch.
2. Fields (the simplest), with tests.
3. The radar port, with its tests.
4. Road conditions, with tests.
5. Regenerate the portal's OpenAPI types.
6. Put the keys in the environment of each deployment. New keys for the portal are recommended (open point 1).

## 11. Open points

1. **Keys.** Reuse MF5's two keys (readable in the MF5 website source today) or get new ones for the portal? Which OpenWeather plan covers 3.0 and Road Risk for all portal customers?
2. **Road Risk counting and limits.** Ask OpenWeather: is a call counted per request or per point, what is the maximum number of points per request, and which road states exist beyond 0 and 16? `RoadBatchSize` and `RoadRefreshMinutes` follow from the answer.
3. **Road Risk coverage.** The road fields are promised for the US and the EU; Toronto returned a road temperature on 16 Dec. Canada is not documented.
4. **Accumulated Precipitation.** MF5's comment says the 3.0 `precipitation` file is the rate averaged over the hour (mm/h), which is the same number as the millimetres that fell in that hour. The list calls it an amount in mm "in the hour". Confirm the meaning with OpenWeather's 3.0 documentation before the legend text is final.
5. **Tile requests with a token.** The radar tiles need the bearer token (the client adds it through MapLibre's `transformRequest`). If that proves awkward (an expired token in the middle of a pan), the fallback is a short-lived signed tile token in the URL, issued with the layer list.
6. **The wind layer in MF5 is commented out**, with no reason in the code. Ask whether its look was the problem before using its colour ramp.
7. **Per-role and per-company lists, free and paid layers:** postponed. The registry is the one place to filter.

## 12. As built (16 Dec 2026)

Branch `map-weather` (from `main` at `a0d3e9f`), nothing committed or pushed. All five endpoints of section 4 are built, in rollout order. `dotnet build` of `api-server` has 0 errors and no warning from the new code.

**Tests.** 186 new test cases (filter `FullyQualifiedName~MapWeather`), all pass: layers and switch, fields, radar, road (cache, source and API) and key-leak. The CompanyMap context tests (23) pass before and after the extraction below. The whole suite shows 1215 run, 1151 passed, 64 failed. On `main` itself (same 14 files excluded, checked in a separate worktree) it is 1029 run, 965 passed and the **same 64 failed**, so the new code adds 186 passing and breaks nothing. The 64 are old tests that no longer match the code (for example `Me_WithoutToken_Returns401` gets 404, `ClientSideInfo_And_SessionClientInfo_HaveMatchingFields`; the groups are AuthFlow, LoginThrottle, MediaUpload, DefaultRoles, CompanyRoles, ErrorContract and a few more).

**Broken on `main` before this work, not fixed (agreed with the user).** The test project does not compile: 14 files are stale against the model (`DeviceStateDataTests`, `PhoneMapStateTests`, `RegistrationTests`, `AutoDeviceGpsDeviceTests`, `LoginPasswordTests`, `MenuEditorRulesTests`, `NoDeliverySenderTests`, `NotificationServiceTests`, `PasswordResetTests`, `RequiredCompanyIdTests`, `TeamContextApiTests`, `TeamContextMockMembersTests`, `UsersApiTests`, `EmailTestControllerTests`; for example `UserStatus.Inactive`, `GpsDeviceActivityStatus.Moving/Parked` and `NotificationRaiser` no longer exist). The runs above excluded them through a temporary local `Directory.Build.targets` (removed again), so a plain `dotnet test` on this branch still fails to compile until those files are updated.

**Differences from the spec.**
1. **Folder.** The repo rules put new code in `Controllers/migration/<Area>/`, so the files are in `api-server/Controllers/migration/MapWeather/` (namespace `api_server.MapWeather`), not `Controllers/MapWeather/`.
2. **Cache and rules are services, not in the sources.** The field cache (memory cache, single flight, failure memory) is `Services/WeatherFieldService.cs` in front of any `IWeatherFieldSource`, not inside `OpenWeatherFieldSource`; the radar's validation and 2-hour limit are `Services/WeatherRadarService.cs` (the rules controllers may not hold). The radar port is named `OpenWeatherRadarTileSource` and implements `IWeatherTileSource`. The road cache and batching are `Services/RoadConditionCache.cs` (a singleton that knows devices and positions only); `RoadConditionService.cs` does the company, device and privacy part.
3. **Existing code changed, with the user's OK (rules 0).** `CompanyMapContextService` now calls a new `CompanyMapDeviceSetReader` (same folder) for the company and caller check, the member list, the Active device set and the privacy outcome. Behaviour is unchanged (its 23 API tests pass before and after). Road conditions use the same reader, so the privacy rules exist once. Also `core/DiHelper.cs` (registrations only).
4. **Key priority.** The environment variable wins over the setting, as section 7 says (the opposite of `AiModelSettings`).
5. **`ColorStops`** is `List<object[]>` (`[value, "colour"]`), so the generated OpenAPI type is a loose array; the client should cast it.
6. **Cross-origin headers.** `X-Weather-Scale` and `X-Weather-Offset` are listed in `Access-Control-Expose-Headers` by the endpoint itself, because the CORS policy in `Program.cs` (shared, not changed) exposes none.
7. **Failure memory** also covers "frame not found" (404), for 60 s, so a missing future hour is not asked again by every user. `MapWeather:FailureMemorySeconds` (default 60) is an extra setting.
8. **Road, details the spec left open.** A device the provider gave no answer for is remembered as "no answer" until the next refresh; a failed device is not retried for 60 s; a previous entry is used (up to twice `RoadRefreshMinutes`) only while the device is still within `RoadMoveKm` of the position that was asked about. Two requests for the same device at the same time make one provider call. Hidden devices are removed before any provider call, so their positions never leave the server.
9. **No key set:** layers are listed and data endpoints answer 503 (`WeatherNotConfigured`); for road the check comes after the 403/410 checks. A start-up log line says which key is missing (`MapWeatherStartupLog`, never a key).
10. **Layer values chosen by me** (the spec gave none): default opacity 0.7 for fields, 0.8 for radar, 1 for road; the road layer's colour stops are a temperature ramp in °C; the attribution text is "Weather data © OpenWeather".
11. **Open points taken at the spec's default:** 4 (Accumulated Precipitation is `precipitation-amount` in mm with MF5's stops, though MF5 comments that the file is a mm/h rate), 6 (the wind ramp from MF5's commented-out code), 2 (batch size 50). Nothing else was decided.

**Provider traffic and keys.** No HTTP client request logging for the OpenWeather client (`RemoveAllLoggers`): with it on, the connection exception text (which can quote the URL) reached the log, and the key-leak test failed when this was switched off again, so the test does catch it. Failures are logged with the layer and hour, the HTTP status or the exception type, never the URL. The OpenTelemetry HTTP instrumentation in `Program.cs` was checked with a test against a local server: the outgoing call was traced (its path is in the tags) and no tag holds the key; `Program.cs` was not changed.

**Live check against the real OpenWeather (16 Dec 2026, section 9 item 6).** Run with a throwaway console harness outside the repo that built the real source classes (`OpenWeatherFieldSource`, `HttpRadarPictureSource` + `OpenWeatherRadarTileSource`, `OpenWeatherRoadRiskSource`) with the two keys read from `local_configs/local_server.json` at run time (masked in all output; the full api-server was not started, and nothing was written to a file or the database). Fixed points (Chicago, Toronto, Miami, Seattle, Boston), not company devices.
1. **Frames: PASS.** `temperature`, `precipitation`, `precipitation_intensity`, `snow_depth` and `wind` each returned a real JPEG for the current hour (SOF 1440x1440; 1 component, wind 3 components), starting FF D8. The EXIF (APP1) holds the value range as text: scalar layers `units=;data_min=..;data_max=..` (temperature -49.08..42.93 so the file is already in °C; precipitation 0..54.3; precipitation_intensity 0..0.00838, a per-second rate so `Scale 3600` gives mm/h as the registry says; snow_depth 0..1.75). **Wind is ONE frame, `wind`**, an RGB composite: `composite=wind_uv;bands=R=UGRD_10m,G=VGRD_10m,B=0` with `u_min/u_max/v_min/v_max` in EXIF (the `u_`/`v_` names are EXIF keys, not frame paths: `u_wind` and `v_wind` answer 404). The registry's `wind` provider value for both wind layers is right. The service passes the JPEG through byte for byte, so the client reads the range from EXIF itself; `X-Weather-Scale/Offset` carry only the unit conversion.
2. **Radar: PASS.** The latest frame was found (15:50Z at 16:03Z), a real WebP pyramid picture was fetched and decoded by SkiaSharp 4.155.0, and four tiles (3/2/2, 4/4/5, 5/8/11, 6/17/23) rendered as PNGs (5-37 KB).
3. **Road Risk: the assumption was WRONG on the order, and fixed.** The answer is a JSON array and each entry is `{dt, coord:[lon,lat], weather:{temp, wind_speed, wind_deg, precipitation_intensity, dew_point}, alerts:[], road:{state, temp}}`, and **temperatures are kelvin** (271.2 = -1.95 °C), `wind_speed` m/s: both as assumed. But **the entries do not come back in the order sent**: five points came back in a different order on each of three calls (and grouped by place when the same two places were sent at two times). The first live run gave Chicago the Toronto reading. `Parse` now matches each entry to a point by its `coord` (within 0.01°) and `dt`, never by position (an entry that matches no point is dropped; the position fallback is used only for an entry without `coord`). Two new tests use the real shape and shuffled order. Re-run live after the fix: all four points got their own place and time (Chicago now 3.13 °C road, Toronto now 4.05 °C, and the same two 30 days earlier). The tests are 211 of 211 passing (the 186 MapWeather + 2 new + 23 CompanyMap; they were run into a separate output folder because another process, `api-server.exe` started 17:59, locked `api-server/bin`; that process is not mine and I did not touch it).
4. **Fake key: PASS.** Maps key: the frame call returned `Failed` (HTTP 401, which the service maps to 503) and the one log line is `OpenWeather frame temperature <hour> answered HTTP 401`. Road key: `WeatherUpstreamException: Road Risk answered HTTP 401.` The fake key is in no log line or message.
5. **Keys:** the maps key worked on frames and radar and the road key on Road Risk (the cross-product 401 from the 16 Dec probes was not re-tested).

**Not checked.**
- Radar and the frame hours were checked live only at the current hour (and the current radar frame); older and far-future hours, and a run of several days, were not.
- A **real alert** in a Road Risk answer: every live entry had `"alerts":[]`, so the alert fields (`event`, `event_level`, `sender_name`) are still the assumption.
- No load test (500 devices), no portal client, and the OpenAPI types of the portal are not regenerated (rollout step 5).
- Expiry of the 24-hour frame cache and the 24-hour road forgetting are covered only by unit tests (fake clock for the road cache; the frame cache's own expiry uses the real clock and is not tested beyond the 60 s failure memory).
