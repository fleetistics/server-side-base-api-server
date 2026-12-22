# Geocoding: server specification for review (version 1)

Location to address (**reverse**) and address to location (**search**) for new-gen, from several providers behind one interface. The portal's client half (search box, map popups) gets its own short spec once this one is agreed.

## 1. Purpose and scope

The portal needs:

1. **Map popups.** The address of a point (a vehicle, a click on the map), in the language of the site.
2. **The search box.** Find a place or an address as the user types, and move the map there.

Servers will need the same later (addresses of stays and trips in the feeders), so the core is a **library** that the API and the feeders can both use. Only the API's endpoints and its database cache are in this repo.

**Version 1:**

- Providers: **MapTiler first** for everything, reverse, search and type-ahead (decided 18 Dec, D5); our self-hosted Nominatim (**USA only**) as the fallback for US points and US searches; OpenWeather as a last fallback that only knows city names.
- Our Nominatim is used **only where it has data**: the server finds the country of a point before it lets Nominatim answer (section 5).
- Two endpoints, reverse and search, for any signed-in user (section 7).
- A Postgres cache, kept only for providers whose terms allow storing results (section 6).
- Language: the site's language when the place has a name in it, otherwise the original name (section 4.3).

**Not in version 1, but the design leaves room for it:** a batch reverse endpoint for lists; bulk use from the feeders (section 10); Canada in our own Nominatim; more providers (Photon, Geoapify, LocationIQ, OpenCage) as new adapters and configuration lines only.

## 2. Facts this design rests on

Checked on 18 Dec 2026, so check them again before building.

### 2.1 MF5

`sources_exs\exs.commons6\exs.Geocoding` (566 lines): `IGeocodeProcessor` per provider, `IGeocodeService` that tries the processors in `Order` and returns the first non-null answer, Lamar assembly scan. MF5's configuration has MapTiler first (`Order` 0, keyed) and Nominatim second at the **self-hosted** `http://192.168.10.93`. Callers: `GeocodeController` in `exs.WebSiteCommons` (its reverse action is `[AllowAnonymous]`), `MapInfoController`, `MapSearchController`, `GpsIntegrationService`, `TripPlaceService`.

Defects found by reading the code. None of them is to be ported; each gets a test in section 11:

| # | Where | Defect |
|---|---|---|
| M1 | `NominatimGeocodeProcessor.parseLocation` | Reads `"lng"`; Nominatim sends `"lon"`. Every Nominatim search result has longitude 0, and the `lat == 0 && lng == 0` check never fires. |
| M2 | `NominatimGeocodeProcessor.parseAddress` | Country, postcode and state are read from the top level of the answer, not from `address`, so they are always empty. Two unknown keys (`"shoes"`, `"address29"`), `"hamlet"` checked twice. |
| M3 | Nominatim search | Query values are not URL-encoded: an address with `&` or `#` breaks the request or silently drops parts. |
| M4 | Both | No HTTP status check: a 429 or 500 body is parsed as an answer. No timeout. Nominatim gets no `User-Agent`. |
| M5 | `MapTilerGeocodeProcessor` | Returns an **empty, non-null** object when it finds nothing, so `GeocodeService` treats it as an answer and never tries Nominatim. With MapTiler first, the fallback never runs. |
| M6 | `MapTilerGeocodeProcessor` | Drops the postcode in a structured search; coordinates go through `float` (about 1 m lost); the exception logged can carry the URL, and the URL carries the key. |
| M7 | All | No cache, no rate limit, no language, no country routing. |

### 2.2 Our Nominatim

The self-hosted Nominatim **covers the USA only** (user, 18 Dec). It is at a private LAN address (`192.168.10.93`); whether new-gen servers can reach it is open (section 13).

### 2.3 Providers

Read on each provider's own documentation, pricing and terms pages on 18 Dec 2026, plus a few live calls (marked "live").

| | Nominatim (ours) | MapTiler | Geoapify | LocationIQ | OpenCage | Photon (public) | OpenWeather |
|---|---|---|---|---|---|---|---|
| Reverse / search | yes / yes | yes / yes | yes / yes | yes / yes | yes / yes | yes / yes | yes / **city names only** |
| Type-ahead | not designed for it | yes (`autocomplete`) | yes (own endpoint) | yes | no | yes | no |
| Languages | any (`accept-language`) | ISO 639-1 (`language`) | ISO 639-1 (`lang`) | Nominatim-style | `language` ("favours", no guarantee) | **only de, en, fr**: `uk`, `ru`, `it` answer **HTTP 400** (live) | `local_names` per language |
| Free plan | unlimited (ours) | 100k requests/month, **non-commercial only** | 3,000/day, 5/s, commercial allowed with "Powered by Geoapify" | 5,000/day, 2/s, limited commercial with a link | trial 2,500/day, **testing only** | "very occasional searches" | 60/min, 1M/month |
| Paid from | — | Flex $30/month (500k requests) | per plan | $100/month | €45/month | self-host | — |
| Storing results | yes (ODbL, attribution) | results "allowed for usage outside of the Service"; nothing explicit on permanent storage | not stated | "forever", but free accounts may cache only 48 hours | **yes, permanently**, even after you stop paying | — | ODbL with attribution |
| Precision signal | `place_rank`, `addresstype` | `place_type`, `relevance` | `result_type`, `rank.confidence` | `matchquality` | `confidence` = size of the place, **not** correctness | `type` | none (always a city) |
| State code | `ISO3166-2-lvl4` ("US-NY") | not found | `state_code` | `statecode` | `ISO_3166-2` | no | no |

Details that the adapters depend on:

- **Nominatim** (docs 5.3). `lat`, `lon` and `boundingbox` are **strings**; `address.country_code` is **lower case**. Structured fields cannot be combined with `q`. Reverse: `format` defaults to xml, and `layer` defaults to `address,poi`, so a live call returned a radio tower; we send `format=jsonv2&layer=address&zoom=18`. A point without OSM data answers an error object, which is `NotFound`, not `Failed`. Language: per address part, `name:<lang>`, else the plain `name` (from the source code; live: `accept-language=uk` in New York gave "5th Avenue" next to "Нью-Йорк"). This is exactly the language rule of section 4.3. The **public** server allows 1 request per second for the whole application, forbids autocomplete and systematic reverse geocoding, and requires a real `User-Agent`: never use it in production.
- **MapTiler.** Forward `/geocoding/{query}.json`, reverse `/geocoding/{lng},{lat}.json`; `language`, `proximity` (lon,lat), `bbox`, `country`, `types`, `limit` 1–10 (reverse 1), `autocomplete` (default **true**: send `false` for a full search). A raw API call counts as one request, **every keystroke included**. House number and postcode are not separate keys: they come from `address` and `context`, which MF5's `ParseReverse` already reads correctly. Whether it falls back to the default name when the language has none is not documented; the saved answers will show it.
- **OpenWeather.** `/geo/1.0/reverse?lat&lon&limit` gives `name`, `local_names`, `lat`, `lon`, `country`, `state`: a city at most. `/geo/1.0/direct` searches city names only, so it is in the reverse chain and not the search chain.
- **LocationIQ** is Nominatim-compatible, so it is the Nominatim adapter with a key, if we ever want it.

### 2.4 New-gen

- The API runs .NET 10, has NetTopologySuite on (`UseNetTopologySuite()`), `AddMemoryCache()`, named `HttpClient`s, and `AddRateLimiter` with per-IP policies in `Program.cs`.
- Provider keys are read as "setting, else an environment variable" and never logged (`AiModelSettings.ResolveApiKey` and `Describe`); weather providers' `HttpClient`s have `RemoveAllLoggers()` because their URLs carry the key (`core/DiHelper.cs`).
- `server-side-commons/exs.commons/Geo/GeoLocation` uses `float`; it is not used here (coordinates are `double` everywhere in this design).
- The portal (React, MapLibre GL 5, i18next) keeps the user's language in i18next (`client-side.Commons/i18n/i18n.ts`); no portal code geocodes today.
- `Company` has no country or language column, so "where does this company work" is not known on the server.

## 3. Shape

```text
server-side-commons/exs.geocoding        (new library, no database)
  IGeocoder                 Reverse, Search: routing, chain, cache, the rules of this spec
  IGeocodingProvider        one adapter per provider type: Nominatim, MapTiler, OpenWeather (later more)
  ICoverageLocator          point -> Inside a covered country / Border band / Outside
  IGeocodeCacheStore        the durable cache; the library has a memory one, the API a Postgres one
  GeocodingOptions          the "Geocoding" configuration section
  AddGeocoding(...)         DI registration

server-side-base-api-server
  api-server/Controllers/migration/Geocoding/   GeocodingController, Services/PostgresGeocodeCacheStore, Dto/
  db-model/migration/Geocoding/                 GeocodeReverseCache, GeocodeSearchCache
  main-database/.../MainDatabaseContext.Geocoding.cs + one migration
```

Why a library: the feeders need the same routing and normalisation later, and they must not call the API for it. The library has no database dependency, so each host brings its own cache store.

**This adds a project to `server-side-commons`, which the AI rules say is shared and not changed while adding an area.** It is a new project, nothing existing changes, but it needs your permission (decision D1, section 12). The fallback is to start the library inside `api-server` and move it when the feeders need it.

## 4. The model

### 4.1 Interfaces

```csharp
public interface IGeocoder
{
    Task<GeoReverseResult> ReverseAsync(GeoReverseRequest request, CancellationToken cancellationToken);
    Task<GeoSearchResult> SearchAsync(GeoSearchRequest request, CancellationToken cancellationToken);
}

public interface IGeocodingProvider
{
    string Name { get; }                       // the configuration key, e.g. "nominatim-us"
    GeoProviderInfo Info { get; }              // capabilities, coverage, terms (4.4)
    Task<GeoProviderAnswer> ReverseAsync(GeoReverseRequest request, CancellationToken cancellationToken);
    Task<GeoProviderAnswer> SearchAsync(GeoSearchRequest request, CancellationToken cancellationToken);
}
```

A provider answer is one of three, never an empty object (M5):

```text
GeoProviderAnswer
  Outcome : Found | NotFound | Failed
  Places  : List<GeoPlace>     Found only, best first
  Failure : Timeout | RateLimited | HttpError | BadAnswer | NotConfigured | Unauthorized | Rejected      Failed only, for logs and the breaker
```

### 4.2 Requests and places

```text
GeoReverseRequest
  Latitude, Longitude : double
  Language            : string        ISO 639-1, e.g. "en", "uk" (4.3)
  MinPrecision        : GeoPrecision  default Street: a coarser answer makes the chain try the next provider (5.3)

GeoSearchRequest
  Query               : string?       free text; or the structured parts below, never both
  Street, City, State, PostalCode, Country : string?
  Mode                : Full | Autocomplete     Autocomplete = the user is still typing
  Countries           : List<string>  ISO 3166-1 alpha-2; empty = anywhere
  Near                : (lat, lon)?   bias, usually the map centre
  Bounds              : (west, south, east, north)?   bias, usually the visible map
  Limit               : 1..10, default 5
  Language            : string

GeoPlace
  Latitude, Longitude : double
  Precision           : House | Street | Locality | PostalCode | Region | Country | Other
  Name                : string?       a named place (a business, a landmark), when the result is one
  Address             : GeoAddress
  Bounds              : (west, south, east, north)?   so the map can zoom to a city or a state
  Provider            : string        provider name, for logs and the client's attribution
  Attribution         : string        e.g. "© OpenStreetMap contributors"

GeoAddress
  Label               : string        one line for display, built by the server (4.5)
  HouseNumber, Street, District, Locality, County, State, PostalCode, Country : string?
  StateCode           : string?       ISO 3166-2 subdivision, e.g. "US-TX", when the provider gives it
  CountryCode         : string?       ISO 3166-1 alpha-2, upper case
```

### 4.3 Language

The rule: **the site's language when the place has a name in it, otherwise the original name.** The client sends the i18next language; the server keeps only the primary subtag (`"uk-UA"` → `"uk"`) and passes it to the provider in that provider's own parameter (section 2.3). Nominatim does exactly this rule with a single `accept-language` value. A provider that has no such parameter answers in its default and the place is still returned. A provider that **rejects** a language it does not support (the public Photon server answers 400 for `uk`) must have its supported list in its adapter, and the adapter leaves the language out rather than fail.

In practice, for the USA, street names stay in English almost always; city, state and country names are often translated. The language is part of every cache key (section 6).

### 4.4 Provider information

```text
GeoProviderInfo
  Type          : "Nominatim" | "MapTiler" | "OpenWeather" | ...
  Reverse, Search, Autocomplete, Structured : bool        what it can do
  Countries     : List<string>      ISO alpha-2 it covers; ["*"] = the world
  MaxPrecision  : GeoPrecision      OpenWeather: Locality
  MayStore      : bool              its terms allow keeping results in our database (6)
  AllowsBulk    : bool              may be used by background jobs (10)
  Attribution   : string
```

All of these come from configuration (section 8), with safe defaults per type (`MayStore` false unless set).

### 4.5 Normalising

Each adapter maps its provider's fields to `GeoAddress` and `GeoPrecision` with a table in its own file, tested on saved real answers. The label is built by the server from the parts, US style (`house street, locality, STATE postcode`) for US addresses, the provider's own one-line label otherwise. A provider value that cannot be parsed makes the answer `Failed / BadAnswer`, not an empty place.

## 5. Routing

### 5.1 Coverage of a point

Routing only needs to know whether a point is where our Nominatim has data, so the locator knows **only the covered countries** (version 1: the USA), not the world. `ICoverageLocator` answers, for a point, one of:

- **Inside** a covered country (with its code, `US`), and farther than `BorderBandMeters` (default 2000, raised from 1000 on 18 Dec because Natural Earth's border is up to 1.2 km off) from its land borders;
- **Border band**: within `BorderBandMeters` of a covered country's **land** border with another country (US–Canada, US–Mexico), on either side. The boundary data is generalised, and a wrong answer here gives a Canadian truck a Detroit address. The band is measured to the land-border lines, **not** to the outline: the coastline is not a border, so coastal cities stay Inside;
- **Outside**: anywhere else (another country, the sea).

Data (decided 18 Dec): an extract embedded in the library, `Data/coverage.geojson.gz`, with the outline of each covered country (the USA, plus the territories our Nominatim has, open point 3) and its land-border lines. It is cut from Natural Earth admin-0 countries 1:10m (public domain) by a prep tool kept in the repo (`tools/coverage-extract`): it downloads `ne_10m_admin_0_countries.geojson` once from github.com/nvkelso/natural-earth-vector, keeps the covered countries, computes the land borders as the parts of their outlines shared with neighbouring countries, and writes the extract. The 24 MB source is not committed. Read into an NTS `STRtree` at startup.

### 5.2 Which providers may answer

**Reverse.** A `["*"]` provider is always eligible. A provider limited to some countries is eligible only when the point is **Inside** one of them. With MapTiler first in every chain (D5), coverage decides only whether our Nominatim may be the fallback. So:

| Point | Coverage | Eligible, in chain order |
|---|---|---|
| Dallas | Inside US | maptiler, nominatim-us, openweather |
| Miami Beach, 200 m from the sea | Inside US | maptiler, nominatim-us, openweather |
| Toronto | Outside | maptiler, openweather |
| Detroit riverside, 300 m from Windsor | Border band | maptiler, openweather |
| Gulf of Mexico | Outside | maptiler, openweather |

Every place a provider returns is checked again: a place outside the provider's `Countries` is dropped, and for an Inside point a place in another country is dropped.

**Search.** The request's `Countries` decide:

- `Countries` = only countries a limited provider covers (for example only `US`): that provider and the global ones, in chain order, with the countries passed on as the provider's country filter.
- `Countries` empty or wider: only `["*"]` providers. A US-only provider would quietly turn "Toronto" into Toronto, Ohio. If no global provider is configured or all fail, the limited providers are tried last with their own country filter, and the result says so (`Limited: ["US"]`), so the client can show "results in the USA only".
- `Mode = Autocomplete`: only providers with `Autocomplete`. Nominatim is not one (it does not do prefix search well, and its public server forbids it).

### 5.3 The chain

For each eligible provider, in configured order:

1. Skip it when its breaker is open (5 failures in a row → skipped for 60 s, both configurable) or its rate limiter has no permit within `QueueSeconds` (default 1).
2. Call it with its own timeout (default 4 s). The whole request has a deadline (default 8 s).
3. `Found` with a best place at least as fine as `MinPrecision` (order, finest first: House, Street, Locality, PostalCode, Region, Country, Other) → done.
4. `Found` but coarser → keep it as the best so far, go on.
5. `NotFound` or `Failed` → go on.

When the chain ends without an answer good enough: return the best place kept, else `NotFound` if any provider answered `NotFound`, else `Failed`. Every step is logged at debug level with provider, outcome and milliseconds; keys and full URLs are never logged.

**What shows above debug level** (added 22 Dec): a refused key (401/403, `Unauthorized`) and a provider being switched off by its breaker are warnings; a provider answering again and a rejected request are information. A rejected request (400, 413, 414, 422, `Rejected`) does **not** count toward the breaker: it is the fault of the request, and one user's bad input must not switch a provider off for everyone.

## 6. Cache

Two levels, both keyed with the language:

| Level | What | Lifetime |
|---|---|---|
| Memory (`IMemoryCache`, size-limited) | every answer, including autocomplete | 10 minutes |
| Store (`IGeocodeCacheStore`) | answers from providers with `MayStore`; never autocomplete | reverse 90 days, search 30 days, `NotFound` 1 day |

**Reverse key:** the point rounded to a grid of `ReverseCellDecimals` (default 4, about 11 m), plus language. A popup for a point 8 m from a cached one gets the cached address: good enough for a map, and it keeps a parked fleet from repeating calls.

**Search key:** SHA-256 of the normalised request (mode, query lower-cased with spaces collapsed, structured parts, sorted countries, language, limit, `Near` and `Bounds` rounded to 1 decimal). The query text itself is not stored: users search for home addresses.

**Failed** answers are never cached.

With MapTiler first and `MayStore` false for it (open point 7), most answers live only in memory for 10 minutes, and the store holds only the answers our Nominatim gave as a fallback. The store becomes useful the day MapTiler confirms storage: set `MayStore` true and nothing else changes. Until then every popup and search after the memory window is a paid MapTiler request.

### 6.1 Tables (API)

Area `Geocoding`, table prefix `geocode_`, per `ai-rules/db-structure.md`:

```text
geocode_reverse_cache                    GeocodeReverseCache
  Id               long     PK
  CellLat, CellLon int      the rounded point × 10^decimals
  Language         varchar(10)
  Result           jsonb    the places as returned to callers; null = NotFound (the shape is ours and versioned, never filtered on)
  Provider         varchar(40)
  CreationDate     timestamp (UTC)
  ExpirationDate   timestamp (UTC)
  LatestUpdate
  unique (CellLat, CellLon, Language)

geocode_search_cache                     GeocodeSearchCache
  Id               long     PK
  QueryKey         varchar(64)   hex SHA-256
  Language         varchar(10)
  Result, Provider, CreationDate, ExpirationDate, LatestUpdate   as above
  unique (QueryKey)
```

`Result` carries a `"v": 1` field; an entry with an older shape is a miss. Writes are upserts (`ON CONFLICT ... DO UPDATE`) so two users asking at once do not fail. A daily job deletes expired rows with `ExecuteDelete`.

## 7. Endpoints

`GeocodingController : AuthAPIController` in `Controllers/migration/Geocoding/`. Any active signed-in user may call them; they hold no company data. Coordinates come from the client, so the company map's privacy rules are unchanged: the client already has every position it may send.

No rate limit of its own in version 1 (D2: no change to `Program.cs` now); only the per-provider upstream limits of section 5.3 apply. The client debounces typing (300 ms, at least 3 characters).

When `Geocoding:Enabled` is false, both answer 404.

### 7.1 Reverse

`GET /api/geocoding/reverse?lat=32.78&lon=-96.80&language=en`

```text
GeoReverseDto
  Place       : GeoPlaceDto?     null = no address here (sea, desert); that is a normal answer, 200
```

### 7.2 Search

`GET /api/geocoding/search?q=...&language=en&countries=US,CA&near=32.78,-96.80&bounds=-97.1,32.6,-96.5,33.0&limit=5&autocomplete=true`

Structured instead of `q`: `street`, `city`, `state`, `postalCode`, `country`.

```text
GeoSearchDto
  Places      : List<GeoPlaceDto>     best first; empty = nothing found, 200
  Limited     : List<string>?         set when only country-limited providers answered (5.2)
```

`GeoPlaceDto` is `GeoPlace` of section 4.2 field for field.

### 7.3 Errors

| Status | Code | When |
|---|---|---|
| 400 | `ValidationFailed` | lat/lon out of range, `q` and structured parts together, neither, limit out of range, a country code that is not two letters |
| 404 | `NotFound` | `Geocoding:Enabled` is false |
| 503 | `GeocodingUnavailable` | every eligible provider failed (not "nothing found": that is 200). Not in the status table of the AI rules yet (decision D3) |

## 8. Settings

```json
"Geocoding": {
  "Enabled": true,
  "Providers": {
    "maptiler": {
      "Type": "MapTiler", "BaseUrl": "https://api.maptiler.com",
      "ApiKey": "", "ApiKeyEnvironmentVariable": "GEOCODING_MAPTILER_API_KEY",
      "Countries": ["*"], "MayStore": false, "AllowsBulk": true, "RatePerSecond": 10
    },
    "nominatim-us": {
      "Type": "Nominatim", "BaseUrl": "http://192.168.10.93",
      "Countries": ["US"], "MayStore": true, "AllowsBulk": true,
      "RatePerSecond": 20, "TimeoutSeconds": 4,
      "UserAgent": "fleetistics-new-gen", "Attribution": "© OpenStreetMap contributors"
    },
    "openweather": {
      "Type": "OpenWeather", "BaseUrl": "https://api.openweathermap.org",
      "ApiKeyEnvironmentVariable": "OPENWEATHER_API_KEY",
      "Countries": ["*"], "MaxPrecision": "Locality", "MayStore": false, "RatePerSecond": 5
    }
  },
  "Chains": {
    "Reverse": ["maptiler", "nominatim-us", "openweather"],
    "Search": ["maptiler", "nominatim-us"],
    "Autocomplete": ["maptiler"],
    "Bulk": ["maptiler", "nominatim-us"]
  },
  "BorderBandMeters": 2000,
  "Breaker": { "Failures": 5, "OpenSeconds": 60 },
  "DeadlineSeconds": 8,
  "Bulk": { "MaxRequestsPerDay": 5000 },
  "Cache": { "ReverseCellDecimals": 4, "ReverseDays": 90, "SearchDays": 30, "NotFoundHours": 24, "MemoryMinutes": 10, "MemoryEntries": 50000 }
}
```

Validated at startup: unknown provider type, a chain naming a missing provider, a provider without a key it needs (it is then logged as "not configured" and skipped, and the startup log lists every provider and where its key comes from, never the key). Each provider gets its own named `HttpClient` with `RemoveAllLoggers()`.

## 9. Files

| Project | Files |
|---|---|
| `server-side-commons/exs.geocoding` (new) | `IGeocoder.cs`, `Geocoder.cs`, `Model/*.cs`, `Providers/NominatimProvider.cs`, `Providers/MapTilerProvider.cs`, `Providers/OpenWeatherProvider.cs`, `Routing/CoverageLocator.cs` + `Data/coverage.geojson.gz`; `tools/coverage-extract` (prep tool), `Routing/ProviderBreaker.cs`, `Caching/IGeocodeCacheStore.cs`, `Caching/MemoryGeocodeCacheStore.cs`, `GeocodingOptions.cs`, `GeocodingServiceCollectionExtensions.cs` |
| `server-side-commons/tests/exs.geocoding.Tests` (new) | unit tests and saved provider answers under `Fixtures/<provider>/` |
| `db-model/migration/Geocoding/` | `GeocodeReverseCache.cs`, `GeocodeSearchCache.cs` |
| `main-database` | `MainDatabaseContext.Geocoding.cs`, one migration |
| `api-server/Controllers/migration/Geocoding/` | `GeocodingController.cs`, `Services/PostgresGeocodeCacheStore.cs`, `Services/GeocodeCacheCleanup.cs` (hosted), `Dto/GeocodingDtos.cs` |
| `api-server/core/DiHelper.cs`, `Program.cs` | registration; the rate-limit policy (D2) |

## 10. Server use (later)

The feeders reference the library and call `IGeocoder` directly, with their own cache store or the API's tables (raw SQL, as the feeders do today). Background jobs use a separate chain, `Chains:Bulk`, which may only list providers with `AllowsBulk`. **Decided 18 Dec: MapTiler first here too**, our Nominatim as the US fallback, so bulk jobs get addresses outside the USA from day one. What this needs:

- **Cache first, always.** Bulk jobs look in the store before calling, and a stay or trip address is computed once and kept with the stay or trip, never again on every view (MF5 calls once per stop on every track view, section 2.1).
- **Storing.** A feeder that writes an address into its own table is storing a MapTiler result. MapTiler's terms allow geocoding results "for usage outside of the Service" and databases built from geocoding with attribution (§6.3, §6.4), but say nothing explicit about permanent storage, so open point 7 must be settled before the feeders write MapTiler addresses.
- **Its own budget.** `Chains:Bulk` gets its own limit on MapTiler requests per day (`Geocoding:Bulk:MaxRequestsPerDay`, a placeholder of 5,000 until the volume is known), so a backfill cannot use up the plan the portal needs; past it, the job falls back to our Nominatim for US points and leaves the rest for the next day.

## 11. Tests

Library (no network):

- **MF5 defects:** M1 longitude read from `lon`; M2 country, state, postcode and country code from `address`; M3 a query with `&`, `#` and non-ASCII letters round-trips; M4 a 429, a 500 and an HTML body give `Failed`; M5 an empty answer from the first provider makes the chain try the second; M6 a structured search keeps the postcode, coordinates stay `double`.
- **Adapters:** each maps saved real answers (US house, US rural road, Canadian address, a city, the sea, a non-Latin place with and without a name in the asked language) to the expected `GeoPlace` and precision.
- **Routing:** Dallas → MapTiler first, Nominatim when MapTiler fails or is coarser than asked; Toronto → never Nominatim; points along the Detroit–Windsor and San Diego–Tijuana borders are Border band; Miami Beach and Seattle waterfront stay Inside (coast is not a border); sea → Outside; a US-only search for "Toronto" without countries never asks Nominatim; with no global provider configured it does, and `Limited` is set.
- **Chain:** coarse answer then a better one; breaker opens after 5 failures and closes after the pause; deadline stops the chain; a key never appears in any log line (captured logger).
- **Cache:** language is in the key; `NotFound` expires sooner; `MayStore` false never reaches the store; autocomplete never reaches the store; an older `Result` version is a miss.

API: controller validation and status codes; the Postgres store's upsert under two concurrent writers; the cleanup job.

Manual, opt-in (needs keys and network): one live call per provider and direction, to catch format changes. Plus a sample of 200 points along the US–Canada and US–Mexico borders against our Nominatim, to check `BorderBandMeters`.

## 12. Decisions for review

| # | Decision | Proposed |
|---|---|---|
| D1 | Library in `server-side-commons` (a new project in a shared repo) | **approved 18 Dec** |
| D2 | New rate-limit policy in `Program.cs` (shared infrastructure) | **not now (18 Dec)**: no endpoint rate limit in version 1 |
| D3 | 503 `GeocodingUnavailable` when every provider failed | yes; add it to the status table of the AI rules |
| D4 | "No address here" / "nothing found" is 200 with null or empty, not 404 | yes |
| D5 | First provider | **Decided 18 Dec: MapTiler first in the reverse, search and type-ahead chains**, our Nominatim second for the USA, OpenWeather last. Needs a paid MapTiler plan (Flex, $30/month, 500k requests, then $0.15 per 1,000): its free plan is non-commercial. MF5 already uses it and its parser is proven; it has type-ahead and real language support. `MayStore` false until MapTiler confirms permanent storage in writing (open point 7). If the plan is a problem: **Geoapify** (free plan allows commercial use, 3,000/day, gives `state_code` and a confidence) is the second adapter to write. Not Photon's public server (no Ukrainian or Russian, "very occasional" use only), not the OpenCage trial (testing only); paid OpenCage is the choice if we must store non-US results, for example for the feeders |
| D6 | Store search results without the query text | yes |
| D7 | Reverse cache grid about 11 m | yes |

## 13. Open points

1. **Can new-gen servers reach `192.168.10.93`?** It is a LAN address. If the new-gen API runs elsewhere, we need a VPN, an authenticated public endpoint, or a new Nominatim server next to new-gen.
2. **Canada.** Add Canada (and Mexico?) to our Nominatim import, or pay for the global provider outside the USA. This also decides whether the feeders can fill Canadian addresses (section 10).
3. **Which US territories** (Puerto Rico, US Virgin Islands, Guam) are in our Nominatim import; they become entries in its `Countries`.
4. **Volume** is unknown, and with MapTiler first almost all of it is paid MapTiler requests (each type-ahead keystroke that reaches the server is one). The per-provider counters (calls, cache hits, failures, per day) are logged from day one; after a few weeks they decide the global provider's plan.
5. **Default `countries` for the search box.** The company has no country column. Version 1: the client sends none, so search is worldwide with the map view as bias. A company or user setting can come later.
6. **Batch reverse** for lists with an address column: needed when such a list exists.
7. **MapTiler.** Which plan is MF5's key on (the free plan is non-commercial)? Can the same account serve new-gen? Ask MapTiler whether geocoding results may be stored permanently; if yes, set `MayStore` true for it.
8. **Attribution in the portal.** OpenStreetMap attribution is required for our Nominatim and every OSM-based provider; the client shows the `Attribution` of the places it displays.

## 14. As built (2026-12-18)

Version 1 as built on branch `geocoding` in both worktrees (commons phases 1 to 4, API phase 5). Sections 1 to 13 above are unchanged; this section says where the code differs from them or adds to them. The full list, with the open items, is in `GEOCODING_REPORT.md` next to the worktrees.

**Decisions of 18 Dec 2026 that are now in the code:** MapTiler is first in every chain; the self-hosted Nominatim covers the USA only and takes only points that the coverage extract says are inside the USA (a 2 km band at the Canada and Mexico land borders is "border band", see below); OpenWeather is the last, city-level, reverse-only fallback; the answer language is the site language when the place has a name in it, otherwise the original name (the adapters ask the provider for the site language, and the provider is expected to fall back to the original name; that fallback is not verified against live MapTiler, see the report); `exs.geocoding` is a new library in `server-side-commons` (D1); `Program.cs` is not changed and there is no endpoint rate limit (D2, not now).

**Library (`server-side-commons/exs.geocoding`):**

- The memory cache is the library's own small `GeoMemoryCache<T>` on `TimeProvider` (10 minutes, size-limited), not `IMemoryCache`: the tests move the clock instead of sleeping, and a host's `AddMemoryCache()` size limit cannot collide with it.
- A cached answer is used only when it is at least as fine as the request's `MinPrecision` (a cached city does not answer "street at least"), or when the whole chain was asked without a failure and has nothing finer (added 22 Dec; otherwise a point on an open road was paid for again on every request). Such an answer is marked `final` in the durable store; one reached by the shorter Bulk chain is final for bulk callers only. A `NotFound` is cached only when no provider of the chain failed (a failure must not become a day of "no address").
- Requests carry `GeoUsage` (Interactive or Bulk); bulk uses the `Bulk` chain and the daily `Bulk:MaxRequestsPerDay` budget, counted per UTC day.
- A provider whose `MaxPrecision` is not finer than the best answer already kept is skipped (OpenWeather is not called when a street answer is in hand).
- `GeocodingProviderOptions.QueueSeconds` (default 1) is new: how long a call may wait for a token of the provider's rate limiter before the provider counts as busy. Not in the section 8 JSON.
- Coverage (section 5.1): `Inside`, `BorderBand`, `Outside`. There is no coast tolerance (the sea is `Outside`). The extract is `Data/coverage.geojson.gz` (266 KB): the US outline of Natural Earth 1:10m admin-0 (the source file is 12.7 MB, not 24 MB) plus the border lines with Canada (4 lines) and Mexico (1 line), cut by `tools/coverage-extract`. Natural Earth is displaced by 1 km or more in places (Detroit River, Semiahmoo Bay), so `BorderBandMeters` was raised from 1000 to 2000 on 18 Dec (user decision); it costs little, because MapTiler answers first and the band only decides whether Nominatim may be the fallback.
- A point inside the USA but within the border band goes to the global provider only; a point outside the USA never goes to Nominatim.
- Adapters never log a URL or a key (only the exception type); every URL value is escaped with `Uri.EscapeDataString`; coordinates are `double`, formatted with the invariant culture (MF5 defects M1 to M6 are fixed, with tests).
- `AddGeocoding(IConfiguration)` and `AddGeocoding(GeocodingOptions, env)`; one named `HttpClient` per provider (`geocoding:<name>`, no request logging); `TryAddSingleton` for the memory `IGeocodeCacheStore` so a host's store wins; a startup log that lists the providers and where each key comes from, never the key.
- The library meter `exs.geocoding` counts `geocoding.provider.calls` and `geocoding.cache.hits`. The API exports it since 22 Dec (`AddMeter(Geocoder.MeterName)` in `Program.cs`).
- `server-side-commons/global.json` (a copy of the API's) opts the commons tests into the Microsoft.Testing.Platform runner, which the .NET 10 SDK requires for xunit.v3.

**API (`server-side-base-api-server`):**

- Area `Geocoding`: `db-model/migration/Geocoding/` (`GeocodeReverseCache`, `GeocodeSearchCache`, `GeocodingLimits`), `MainDatabaseContext.Geocoding.cs`, migration `20261218132927_GeocodingCreate` (two tables, four indexes, nothing else; reviewed by hand). Names of the unique indexes: `UX_geocode_reverse_cache_cell`, `UX_geocode_search_cache_key`; both tables have a plain index on `ExpirationDate` for the cleanup. Ids are `long` as in 6.1.
- `Controllers/migration/Geocoding/`: `GeocodingController`, `Dto/GeocodingDtos.cs` (query DTOs with `[MaxLength]` limits from `GeocodingLimits` and `IValidatableObject` rules, answer DTOs), `Services/GeocodingService.cs` (outcome result `GeocodingOutcome.Done | Unavailable`), `Services/PostgresGeocodeCacheStore.cs`, `Services/GeocodeCacheCleanup.cs`.
- The query names are `lat`, `lon`, `language`, `q`, `street`, `city`, `state`, `postalCode`, `country`, `countries`, `near`, `bounds`, `limit`, `autocomplete`. A 400 carries `code: "ValidationFailed"` and `errors` keyed by the DTO property names (`Lat`, `Lon`, `Q`, `Countries`, `Near`, `Bounds`, `Limit`, `Language`).
- The `Geocoding:Enabled` check is in the action, after model validation: with the switch off, an invalid request answers 400 and a valid one 404 `NotFound`. (Making the 404 win over a 400 would need a filter or a change to shared code.)
- `PostgresGeocodeCacheStore` writes with `INSERT ... ON CONFLICT ... DO UPDATE` through a scope per call (the geocoder is a singleton); the `Result` column is jsonb and the answer text carries `"v":1`. `GeocodeCacheCleanup` (hosted) deletes expired rows once at startup and then daily with `ExecuteDelete`.
- `core/DiHelper.cs` has this area's registrations only: the Postgres store (before `AddGeocoding`, so the library keeps it), `AddGeocoding(configuration)`, the cleanup and the service. `Program.cs` and `local_configs` are untouched.
- `appsettings.json` has the `Geocoding` section of section 8 with `Enabled: false` and no key anywhere. With the switch off the host still registers everything (the geocoder has no providers); both endpoints answer 404.
- The new tests are in `tests/api-server.IntegrationTests/Geocoding/` (48 tests on the real host and a PostGIS container). That project does not compile at `main` for reasons outside this area (`DeviceStateDataTests`, `TeamContextApiTests` and others, 92 errors), so the new tests were run from a project outside the repository that compiles `ApiFixture.cs`, `Usings.cs` and the `Geocoding` folder: see the report for the command.
