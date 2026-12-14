# Company map context: specification for review

## 1. Purpose

A company's map client (the portal) shows the company's users and their devices. This service gives such a client the changes since its last sync, or a full snapshot on the first call or when an incremental update isn't possible.

It follows the same protocol as `MissionContextService` (see `missionContextService_final.md`): the client sends the cursor it received last time, the server reads the database time first, and a delta or a full snapshot comes back. **The mission code is not touched.** The two services are independent, and any sharing is done afterwards (section 12).

**Everything is found by `LatestUpdate > T` queries, plus one comparison for removals** (section 3). There is no in-memory state, no event queue and no change log.

Out of scope for version 1: groups (ignored completely), messages, missions, emergency alerts and "events".

## 2. Facts this design rests on

Read from the code, so check them again if the model changes:

- **Company membership is `User.CompanyId`** (with `User.StatusId = Active`), the same rule the mission context uses to build its member list. `User2Company` is not used.
- **A user's `CompanyId` changes in the mission code**: a mission join or leave sets it (`MissionService.cs`, lines 155, 311 and 339), and a mobile login copies it to the phone (`AuthService.cs`, lines 283 and 289). Such a change updates `User.LatestUpdate`. A user who leaves the company is no longer found by a query on the company.
- **Fleet devices** (vehicles and trackers from providers like Geotab) have a `GpsDevice.CompanyId` and, usually, no `UserId`. They never change company.
- **Phones** (provider Mobile) have a `UserId`. Their `GpsDevice.CompanyId` follows the user only at the next login, so it can be stale. A phone belongs to the company map through its user, not through its own `CompanyId`.
- `GpsDeviceMapState` has its own `CompanyId` (can be stale for phones, so it is not used for selection) and a `LatestUpdate` set by the database (default `now()` plus an update trigger). It is written by the feeders, which run in separate processes.
- `GpsDevice.StatusId`: Active 1, MobileLogOutInactive 12, Inactive 13. Devices are never deleted by the API.
- Location privacy exists for users (`UserLocationPrivacy.PrivacyMode`) and for devices (`GpsDeviceLocationPrivacy.PrivacyMode`, 0 = not private, 1 = private), both with their own `LatestUpdate`.
- `IFeederHeartbeat.CompanyWatched(companyId)` already tells the feeders to poll a company's accounts every couple of seconds. Serving the company map must call it (section 8).
- The local dev database has `Database:MigrateOnStartup` false: migrations are applied by hand. This design needs only indexes (section 9).

## 3. Decision: stateless, with a member-set comparison for removals

A `LatestUpdate` query cannot find a row that stopped matching its filter. In this design:

| What leaves the map | How it is found |
|---|---|
| A user whose `StatusId` is no longer Active | the user row, newer `LatestUpdate` |
| A fleet device set Inactive | the device row, newer `LatestUpdate` |
| A user who moved to another company | the user row no longer matches: **found by the member-set comparison** |
| That user's phone | it follows its user (section 6.3) |

**Member-set comparison.** The client sends `MemberSetHash`, a hash of the member ids it holds. The server reads the current member ids (`select Id from user where CompanyId = X and StatusId = Active`), computes the hash the same way, and compares:
- equal: nothing is sent;
- different: the response carries `MemberIds` (the full current list) and the new `MemberSetHash`.

The client then drops every user not in the list, together with their phones and map states. At up to a few hundred users the list is a few kilobytes, and it is sent only when the set changed.

**Why not the alternatives**
- *An in-memory store like the mission one* needs `ReportMemberChanged` calls added to the mission code, and doesn't see changes made by other processes.
- *A database change log* (a trigger on `user.CompanyId`, a log table and a purge job) is exact and small, but adds schema, a trigger and a job. It remains the fallback if the member lists ever become too large to compare.

**The price:** nothing may remove a user from a company without changing `User.CompanyId` or `User.StatusId`, and a fleet device never changes company and is never hard-deleted. A hand-made SQL delete would leave a client stale until its next full reload (for a user the next comparison would still catch it).

## 4. What the client receives

| Part | Content | Source |
|---|---|---|
| `Users` | `MapUserDto`: Id, name, avatar, StatusId, IconKeyOnMap. Not the full `UserDto`: no government ID image and no contact data. | `user` where `CompanyId = X` |
| `Devices` | `MapDeviceDto`: Id, Name, SerialNumber (the client falls back to it when `Name` is empty), AssetTypeId, TypeId, UserId, StatusId | fleet devices of the company, and phones of its users |
| `DeviceMapStates` | `GpsDeviceMapStateDto` plus `StatusId` (Visible or Invisible) and `IsHidden` (§7). `WarningFlags` (added 12 Dec for the icon alert badge): `GpsDeviceWarning` bits (1 low battery, 2 engine fault, 4 no recent position), omitted when there are none and always omitted for a hidden device. A state replaces the previous one as a whole, so a missing value means no warnings. The row's update trigger moves `LatestUpdate` when only the flags change, so the delta finds a warning that appears or clears without a new position (tested). | `gps_device_map_state` |
| `MemberIds`, `MemberSetHash` | the current member ids and their hash, only when the set differs from the client's | the member-set comparison |

Not included: `GpsDeviceStateData` (diagnostics, fetch it on demand), groups, messages, missions, emergency alerts and "events".

## 5. Endpoint

`POST /api/company/map-context`, body:

```json
{ "dbLastUpdate": 1764500000000, "memberSetHash": "9f2c..." }
```

`dbLastUpdate` is the `DbLastUpdate` of the previous response in Unix ms, and `memberSetHash` is the last `MemberSetHash` received. Both are `null` (or omitted) for a full reload. POST only because the request has a body; the call changes nothing.

| Response | When |
|---|---|
| 200 `CompanyMapContextDelta` | full reload, or an incremental update with changes |
| 204 | incremental update with no changes |
| 403 | the caller may not see the company map (§7.1) |
| 410 | the company is missing, not Active, or not an Account company (§7.2) |

The company is the `CompanyId` claim of the caller's token.

```text
CompanyMapContextDelta
  DbLastUpdate    : long                  unix ms, the cursor for the next call
  DoReloadAll     : bool?                 true on a full reload
  Users           : List<MapUserDto>?
  Devices         : List<MapDeviceDto>?
  DeviceMapStates : List<GpsDeviceMapStateDto>?
  MemberIds       : List<int>?            only when the member set differs
  MemberSetHash   : string?               sent together with MemberIds
```

## 6. Algorithm

### 6.1 Preparation

1. **Authorise** (§7.1), then check the company (§7.2). Failing the second returns 410.
2. **Heartbeat.** Call `IFeederHeartbeat.CompanyWatched(companyId)`. It is cheap, never blocks and never throws.
3. **Cursor.** Read `select now()` from the database and return it as Unix ms in `DbLastUpdate`. It must be read before every query below, so that anything changed after it is picked up on the next call.
4. **Mode.** Use a **full reload** and set `DoReloadAll = true` if `T` is null or later than the cursor just read. Otherwise use an incremental update. There is no maximum age: with no log to purge, an old cursor still gives a correct delta (a very old one is just a large one).

### 6.2 The member set

Read the member ids once (`CompanyId = X` and `StatusId = Active`) and compute `MemberSetHash` over them in sorted order. The hash is opaque to the client. It must be stable (a cryptographic hash of the sorted ids is fine) and is computed the same way on every call. `MemberIds` and the new hash are sent when the client's hash is missing or different.

### 6.3 The device set

Fleet devices (`gps_device.CompanyId = X` and a provider other than Mobile), plus phones whose `UserId` is a member id. Map states are always selected by **device id**, never by `gps_device_map_state.CompanyId`.

### 6.4 Full reload

- `Users`: the member users.
- `Devices`: the device set. Only devices with `StatusId = Active` are sent as present; others are sent with their status so the client drops them.
- `DeviceMapStates`: the states of those devices that are Visible, with privacy applied (§7.3).
- `MemberIds` and `MemberSetHash`: always.

### 6.5 Incremental

*Changed users* are member users with `User.LatestUpdate > T - Overlap`. A user who just joined the company is one of them, because the change of `CompanyId` moves `LatestUpdate`. Their devices and states are sent in full, because a join changes no device row. A rename sends the same extra data, which is harmless.

| Part | Query | Margin |
|---|---|---|
| `Users` | changed users, any status | `Overlap` = 5 s |
| `Devices` | fleet devices with `LatestUpdate > T - Overlap`, plus phones of members with the same filter, plus every phone of a changed user | the same |
| `DeviceMapStates` | states of the device set with `LatestUpdate > T - MapOverlap`, plus the states of devices of changed users, plus the devices whose privacy row (device or user) changed after `T - Overlap` | `MapOverlap` = 1 s |
| `MemberIds` | only when the client's `MemberSetHash` differs (§6.2) | none |

Why the margins: a row stamped with `now()` before the cursor can commit after it, and a plain `> T` query would miss it for good. Re-sending a few seconds is harmless because the client applies every record as an upsert. Map states change constantly and the next position replaces a missed one, so they use the smaller margin. A device that is parked and never updates again is the case to watch (open point 5).

If every part is empty, return 204 and keep the client's cursor.

### 6.6 Why the delta can be trusted

| Risk | How it is handled |
|---|---|
| A row changed while the queries run | The cursor is read first, so the row comes again on the next call. |
| A change committed after the cursor but stamped before it | The `Overlap` margins. A transaction longer than the margin can still be missed: keep writes short. |
| A user leaves the company | The member-set comparison, on every call, whatever the cursor. |
| A user joins or returns | The user row changed, so their devices and states are resent in full. |
| A fleet device set Inactive | The device row changed. |
| The same record sent twice | The client upserts every record. |

## 7. Visibility and privacy

### 7.1 Who may call it

Version 1: any member of the company who has the map page enabled for their role (the menu permission, as the portal already uses). The check is in the controller, before the service runs. Per-device restriction is open point 1.

### 7.2 Which companies

Active companies of kind Account only. Mission and public companies (kinds 3 and 4) get 410. This endpoint does not change the mission endpoint in any way.

### 7.3 Privacy is enforced on the server

A private location must **never** reach another client.
- A device is private if its own `GpsDeviceLocationPrivacy` is 1, or if the device has a `UserId` whose `UserLocationPrivacy` is 1.
- A private device is sent in `Devices` as usual, but its map state is sent with `IsHidden = true` and null coordinates.
- A change in either privacy row doesn't touch the map state row, so the incremental query also includes the devices whose privacy rows changed after `T - Overlap`. This is how a device becomes visible or hidden.

## 8. Interaction with the feeders

`IFeederHeartbeat.CompanyWatched` must be called on every context request, not only the full ones. The heartbeat has its own rate limit and backoff, so this adds no load to the API. Without it the feeders fall back to their baseline polling interval and the map looks slow.

## 9. Performance

- **Indexes** to check, and add where missing: `user (CompanyId, StatusId)` and `user (CompanyId, LatestUpdate)`, `gps_device (CompanyId, LatestUpdate)`, `gps_device (UserId)`, `gps_device_map_state (LatestUpdate)`.
- **Cost per poll:** the member ids and a hash, the device ids, then a handful of indexed queries. Several dispatchers on one company repeat the same queries.
- **First measure, then cache.** If the load shows up, add a short-lived per-company result cache (for example one second) keyed by `(companyId, T bucket)`, or cache the two id sets. It is not part of version 1.
- **Large companies:** a full reload sends every device at once, and the state query takes a long id list. Paging is not planned; the target is up to 500 devices per company.

## 10. Client rules

1. If `DoReloadAll = true`, clear local state before applying the response.
2. Apply every record as an upsert.
3. When `MemberIds` arrives, store the new `MemberSetHash`, then remove every user not in the list, together with their phone devices and map states.
4. Drop a user or device whose `StatusId` isn't Active.
5. A map state with `IsHidden = true` removes the device's marker.
6. On 204, keep the current cursor and hash. Otherwise store `DbLastUpdate` (and the hash when sent) and send them on the next call.
7. On 410, the company map is not available. On 403, show no map.

## 11. Tests

Integration tests in `tests/api-server.IntegrationTests` (as `TeamContextApiTests`):
1. First call returns a full reload with `DoReloadAll`, `MemberIds` and a hash, and a repeated call with them returns 204.
2. A renamed user and a renamed device each arrive in the next delta.
3. A user whose `CompanyId` changes to another company: the next call returns `MemberIds` without them, and a user who joins arrives with their phone and state in full.
4. A user set Inactive arrives with a non-Active `StatusId` and is also absent from `MemberIds`.
5. A phone is selected through its user: a phone with a stale `CompanyId` stays, and a phone of a user who left goes.
6. A map state update arrives in the next delta; an unchanged state does not. A state with a stale `CompanyId` is still found by device id.
7. Privacy: a private device's state comes with `IsHidden` and no coordinates; flipping the privacy flag changes it on the next call.
8. A cursor in the future gives a full reload; a wrong or missing hash gives `MemberIds`.
9. A mission or public company, a missing company and a non-Active company give 410.
10. Another company's data never appears in the response.

## 12. Rollout

1. Check the indexes of section 9 and add the missing ones in a migration. Apply it by hand to the dev database.
2. DTOs, `CompanyMapContextService` and the controller.
3. The tests above.
4. Regenerate the portal's OpenAPI types after the API restart.
5. Measure the polling load, then decide on the cache.
6. After the company version has tests and has run for a while, compare it with `MissionContextStore`. Extract shared pieces (`KeyedAsyncLock`, the step timer, the unix-ms helpers) only if they are truly identical, and only with your agreement to touch mission code.

## 13. Open points

1. **Who sees which devices.** Version 1 shows the whole company to everyone with the map page. Restriction by role or device would add a visibility step after the queries, and the delta would then be computed per user, not per company.
2. **Dealers and site owners.** Can they watch a customer company? That needs a `companyId` in the request and an authorisation check, and the heartbeat for that company.
3. **"Events".** What are they (alerts, trips, geofence events)? They need their own source and cursor rule.
4. **Company users in missions.** A mission join moves the user's `CompanyId` to the mission company, and a leave sets it to the public company, not back to the original one. If a company's own users can join missions, they would drop off the company map and not return. This design assumes company users don't use missions. Confirm.
5. **A parked device never updates.** If its last state change is missed by the `MapOverlap` margin, the client keeps a stale activity status until the next position. Decide whether that is acceptable or whether map states should use the same `Overlap` as the rest.
6. **Does every update of a user row move `User.LatestUpdate`?** The design relies on it for joins. It also means a frequently updated user row (for example one touched on every login) causes their devices to be resent. Check how often user rows change.
7. **The change-log fallback.** If the member lists ever grow past a few thousand users, replace the hash comparison by a trigger-fed change log (section 3).

## 12. Details endpoints (built)

Behind a click on the map; loaded when the side panel opens, not part of the polled context.

- `GET /api/company/map-context/devices/{id}` returns `CompanyMapDeviceDetailsDto`: identity (name, serial, asset type, provider, assigned user), position, speed, heading, activity status and "since", warning flags, accuracy, last communication and last location time, and `Sensors` (ignition, vehicle battery voltage, phone battery percent, charging, fuel level percent, odometer km, engine hours, seat belt, altitude), each reading with its own time. Odometer and engine hours are converted and returned for Geotab only; the phone battery reads a level of 1 or less as a fraction (the phones' scale is not pinned down).
- `GET /api/company/map-context/users/{id}` returns `CompanyMapUserDetailsDto`: name, avatar, phone, email and the user's device ids. Never the government id or the password. The context payload still carries no contact data; this endpoint is the only place it leaves the server, for Active members of the same company.
- **Rules:** the same company and caller checks as the context (410 when the company is not an active Account company, 403 when the caller is not an active user of it). 404 for anything not on this company's map: another company's device or user, a phone whose user is not an Active member (its own `CompanyId` is ignored), an inactive device or user.
- **Privacy:** a device hidden by its own or its user's privacy row returns identity only: no position, warnings or readings.
- **Tests:** six integration tests in `CompanyMapContextApiTests` (fleet device with converted units, phone with a fractional battery, hidden by device and by user, 404 for everything outside the company, user contact data without government id or password, 403 and 410).

### 12.1 Batch of devices (built)

`POST /api/company/map-context/devices/details` with `{ "Ids": [ ... ] }` returns a list of `CompanyMapDeviceDetailsDto`, one per device that is on the caller's map, ordered by id. It exists for the side list, which shows the cards on screen and needs fuel, battery, engine and the assigned user for all of them at once.

- Between 1 and 50 ids, otherwise 400. Repeated ids count once.
- Ids that are not on the map (another company, unknown, inactive, a phone whose user is not an Active member) are left out of the answer, not reported, so the list cannot be used to probe other companies.
- The same entry as the single endpoint, built by the same code: a hidden device comes back with its identity only. 403 and 410 as for the context.
- It reads everything in a few queries (devices, owners, privacy rows, map states, state data), not one set per id.
- **Tests:** three integration tests (a mixed batch against the single endpoint, the 0, 51 and 50 id limits, the 403 and 410 guards).

