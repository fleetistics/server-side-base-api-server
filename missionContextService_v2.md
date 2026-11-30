# MissionContext Service — Specification v2 (member-state approach)

v2 keeps the current state of each member, plus the time it last changed, instead of a log of recent events (v1). This removes the capped event lists, the overflow check, the "latest event per user wins" rule and the per-user `UserContext`.

## 1. Purpose and assumptions

The service gives each client the changes to its mission context since the client's last sync. If the client's sync point is missing or can no longer be trusted, it returns a full snapshot instead.

The spec relies on these assumptions:
- The service runs as a single instance.
- The caller checks that the user belongs to the company before this service runs.
- Each company has exactly one active mission. The mission closes together with the company, and neither is ever reopened.

## 2. In-memory state

All state lives in concurrent dictionaries. `N` is a constant in the service file. It is currently 10.

**CompanyContext**, keyed by `companyId`:

| Field | Meaning |
|---|---|
| `CreatedAt` | Server time when the context was built |
| `Members` | `Dictionary<int userId, MemberState>` |
| `UserIds` | Users with `IsMember = true`. Derived from `Members` or kept alongside it. |
| `GpsDeviceIds` | Devices of users with `IsMember && !IsPrivate`. Derived from `Members` or kept alongside it. |
| `MissionId` | `int`, the company's active mission |
| `MissionPrimaryTargetUserId` | `int?`, the mission's primary target user |
| `PrimaryTargetChangedAt` | `DateTime?`, when the primary target last changed |

**MemberState:**

| Field | Meaning |
|---|---|
| `IsMember` | `bool`. `false` means the user left; the entry stays as a removal marker. |
| `IsPrivate` | `bool`, true when `UserLocationPrivacy.PrivacyMode > 0` |
| `GpsDeviceId` | `int?`. Kept after the user leaves, so the removal can name the device. |
| `ChangedAt` | Server time of the last change to this entry. When the context is built, it is set to `CreatedAt`. |

**ClosedCompanies**: the last `N` companies that were closed, each `{CompanyId, ServerTime}`.

There is no per-user context.

## 3. Event intake

Four public methods put events on one shared async channel:
- `ReportJoinUser(companyId, userId)`
- `ReportLeftUser(companyId, userId)`
- `ReportPrivacyChangeUser(companyId, userId, isPrivate)`
- `ReportPrimaryTargetChanged(companyId, userId?)`

A background worker reads the channel one event at a time. For each event it does the following:
1. Takes the `AsyncKeyedLock` for the `companyId`.
2. If no context exists for the company, skips the event. The next request rebuilds the context.
3. Otherwise overwrites the state and stamps the time:
   - **Join:** looks up the user's GPS device and privacy mode, then sets `Members[userId] = {IsMember=true, IsPrivate, GpsDeviceId, ChangedAt=now}`.
   - **Leave:** sets `IsMember = false` and `ChangedAt = now`. The entry is **not** deleted, and `GpsDeviceId` is kept.
   - **Privacy change:** sets `IsPrivate` and `ChangedAt = now`. `IsMember` is not changed, so a user who left stays removed.
   - **Primary target change:** sets `MissionPrimaryTargetUserId = userId` and `PrimaryTargetChangedAt = now`.

   It also updates `UserIds` and `GpsDeviceIds` if they are kept as separate sets.
4. Releases the lock.

## 4. `CloseCompany(companyId)`

1. Takes the company lock.
2. Removes the company's context from the dictionary, including all removal markers.
3. Adds `{companyId, ServerTime}` to `ClosedCompanies`, dropping the oldest entry once the list holds `N`.
4. Releases the lock.

## 5. `GetCompanyContext(companyId)` (private)

Runs under the company lock.
1. If `companyId` is in `ClosedCompanies`, returns `null` without querying the database.
2. If a cached context exists, returns it.
3. Otherwise loads the company by ID. If the company doesn't exist or its status isn't Active, returns `null`.
4. Loads the mission where `CompanyId = companyId` and its status is Active. If there is no active mission, returns `null`.
5. Builds the context: `CreatedAt = now`, then `Members` from the company's users, their GPS devices and privacy modes, then the mission and primary target. Caches the context and returns it.

## 6. `GetContextDelta(userId, companyId, MissionContextDeltaRequest)`

Returns `MissionContextDelta`, or `null` if the company isn't available.

Step 5 reads `Members`, which the event worker can change at the same moment. It needs to either hold the company lock or work from a copy taken under the lock.

1. **Get the company context.** Call `GetCompanyContext`. If it returns `null`, return `null`.
2. **Capture timestamps.** Read `DbNow` from the database server and `ServerNow = DateTime.UtcNow`. Both go back to the client as its next sync point.
3. **Decide whether to do a full reload.** Do one if any of these is true:
   - `DbLastUpdate` or `ServerLastUpdate` is missing.
   - `ServerLastUpdate < CompanyContext.CreatedAt`. The context was built after the client's last sync, for example after a restart, so changes from before then are not tracked.
4. **Full reload** returns a complete snapshot and sets `IsFullReload = true` in the response:
   - **Mission:** the mission and its details. Media go into `MissionUploadedMedias` only, not inside the mission details.
   - **Members:** `MemberUserIds` is the company context's `UserIds`.
   - **GPS:** `GpsDevices` and `GpsDeviceMapStates` cover the company context's `GpsDeviceIds`.
   - **Primary target:** `MissionPrimaryTargetUser` comes from the context's `MissionPrimaryTargetUserId`, if it is set.
   - **Privacy and alerts:** `UserLocationPrivacies` for all members, plus their `UserEmergencyAlerts` with status Active.
   - **Messages:** `UserMessages` where `CompanyId` matches and the message is a broadcast (`ToUserId` is null), was sent to the current user, or was sent by them.
   - **Users:** user records for the members, the primary target, and every sender and recipient in those messages. Build this set as a copy, so the member list isn't changed.
5. **Incremental update.** Here `T_srv = ServerLastUpdate` and `T_db = DbLastUpdate`.
   1. **Membership.** For every entry in `Members` with `ChangedAt > T_srv`:

      | Current state | Delta |
      |---|---|
      | `!IsMember` | add to `RemoveMemberUserIds`, add `GpsDeviceId` to `RemoveGpsDeviceIds` |
      | `IsMember && IsPrivate` | queue the user to load, add `GpsDeviceId` to `RemoveGpsDeviceIds` |
      | `IsMember && !IsPrivate` | queue the user and `GpsDeviceId` to load |

   2. **Primary target.** If `PrimaryTargetChangedAt > T_srv`, set `PrimaryTargetChanged = true` and `MissionPrimaryTargetUserId` to the current target. A `null` target means it was cleared. A non-null target is queued to load.
   3. **Messages:** load messages changed after `T_db`, using the same visibility filter as the full reload. Every sender and recipient except the current user is queued to load.
   4. **Mission, mission details and uploaded media:** load each one only if it changed after `T_db`.
   5. **Emergency alerts:** load every alert for the company that changed after `T_db`, whatever its status, so the client can remove alerts that are no longer active.
   6. **Location privacies:** load the members' records that changed after `T_db`.
   7. **GPS devices and map states:** load every queued device in full. For the rest of `GpsDeviceIds`, load only those that changed after `T_db`.
   8. **Users:** load every queued user in full. For the rest of `UserIds`, load only those that changed after `T_db`.

## 7. Response fields added to `MissionContextDelta`

| Field | Meaning |
|---|---|
| `IsFullReload` | `bool`. When true, the client clears its local state before applying the response. |
| `DbLastUpdate` and `ServerLastUpdate` | The client's next sync point, taken from `DbNow` and `ServerNow`. |
| `PrimaryTargetChanged` | `bool`. Tells a cleared (`null`) primary target apart from "no change". |
| `MissionPrimaryTargetUserId` | `int?`, the new primary target, or `null` if it was cleared. |

## 8. Client rules

- The client ignores a remove for an id it doesn't have. This happens when a user joined and left between two syncs.
- An add or load for an id the client already has replaces the existing record. This happens when a user left and rejoined between two syncs.

## 9. Example: user leaves between two syncs

| Time | What happens | `Members[42]` |
|---|---|---|
| 10:00 | Client syncs and gets `ServerLastUpdate = 10:00` | `{IsMember=true, IsPrivate=false, GpsDeviceId=7, ChangedAt=09:00}` |
| 10:03 | `ReportLeftUser(c, 42)` | `{IsMember=false, IsPrivate=false, GpsDeviceId=7, ChangedAt=10:03}` |
| 10:05 | Client calls `GetContextDelta` with `T_srv = 10:00` | `ChangedAt 10:03 > 10:00` and `!IsMember`, so the delta reports `RemoveMemberUserIds += 42` and `RemoveGpsDeviceIds += 7` |
| 10:10 | Client calls again with `T_srv = 10:05` | `10:03` is not after `10:05`, so nothing more is reported |

Each client gets the removal exactly once, at its first sync after `ChangedAt`. That holds however many clients there are and however long a client waits between syncs.

## 10. Comparison with v1

| | v1 | v2 |
|---|---|---|
| Change tracking | 5 capped lists | 1 dictionary and 1 timestamp |
| Full reload when | no sync point, context just built, or a list overflowed | no sync point, or `T_srv < CreatedAt` |
| Per-user state | `UserContext` and a user lock | none |
| Dedupe rules | latest event per user wins | none, the stored state is already the latest |
| Cost | — | members who left stay in memory until `CloseCompany`, and a few known users are resent when new messages arrive |
