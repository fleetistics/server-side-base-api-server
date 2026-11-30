# MissionContext Service — Specification v1 (event-log approach)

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
| `UserIds` | Every user where `User.CompanyId = companyId` |
| `GpsDeviceIds` | GPS devices owned by `UserIds`, leaving out users whose `UserLocationPrivacy.PrivacyMode > 0` |
| `MissionId` | `int`, the company's active mission |
| `MissionPrimaryTargetUserId` | `int?`, the mission's primary target user |
| `JoinedUsers` | The last `N` join events, each `{UserId, GpsDeviceId, ServerTime}` |
| `LeftUsers` | The last `N` leave events, same shape |
| `PrivateUsers` | The last `N` changes to `PrivacyMode > 0`, same shape |
| `NotPrivateUsers` | The last `N` changes to `PrivacyMode = 0`, same shape |
| `PrimaryTargetChanges` | The last `N` primary target changes, each `{UserId?, ServerTime}` |

**UserContext**, keyed by `userId`:
- `UserIds`: a `HashSet<int>` of the users who appear in messages this user can see. It starts empty.

**ClosedCompanies**: the last `N` companies that were closed, each `{CompanyId, ServerTime}`.

## 3. Event intake

Four public methods put events on one shared async channel:
- `ReportJoinUser(companyId, userId)`
- `ReportLeftUser(companyId, userId)`
- `ReportPrivacyChangeUser(companyId, userId, isPrivate)`
- `ReportPrimaryTargetChanged(companyId, userId?)`

A background worker reads the channel one event at a time. For each event it does the following:
1. Takes the `AsyncKeyedLock` for the `companyId`.
2. If no context exists for the company, skips the event. The next request rebuilds the context.
3. Otherwise applies the event:
   - **Join, leave or privacy change:** adds the event to the matching list and updates `UserIds` and `GpsDeviceIds`.
   - **Primary target change:** sets `MissionPrimaryTargetUserId` and adds the event to `PrimaryTargetChanges`.

   Each list drops its oldest entry once it holds `N`.
4. Releases the lock.

## 4. `CloseCompany(companyId)`

1. Takes the company lock.
2. Removes the company's context from the dictionary.
3. Adds `{companyId, ServerTime}` to `ClosedCompanies`, dropping the oldest entry once the list holds `N`.
4. Releases the lock.

## 5. `GetCompanyContext(companyId)` (private)

Runs under the company lock.
1. If `companyId` is in `ClosedCompanies`, returns `null` without querying the database.
2. If a cached context exists, returns it.
3. Otherwise loads the company by ID. If the company doesn't exist or its status isn't Active, returns `null`.
4. Loads the mission where `CompanyId = companyId` and its status is Active. If there is no active mission, returns `null`.
5. Builds the context (members, GPS devices, mission, primary target), caches it and returns it with a "newly built" flag.

## 6. `GetContextDelta(userId, companyId, MissionContextDeltaRequest)`

Returns `MissionContextDelta`, or `null` if the company isn't available. The method starts with a local flag, `isFullReload = false`.

Steps 4 and 6 read the context's lists, which the event worker can change at the same moment. They need to either hold the company lock or work from a copy taken under the lock.

1. **Get the company context.** Call `GetCompanyContext`. If it returns `null`, return `null`. If the context was just built, set `isFullReload = true`.
2. **Get the user context and timestamps.** Take the user lock, then return the cached user context or create an empty one. Read `DbNow` from the database server and `ServerNow = DateTime.UtcNow`. Both go back to the client as its next sync point.
3. **Check the request.** If `DbLastUpdate` or `ServerLastUpdate` is missing, use a full reload.
4. **Check for event overflow.** If any of the five event lists is full (`N` entries) and its oldest entry is newer than `ServerLastUpdate`, events may have been dropped. Use a full reload.
5. **Full reload** returns a complete snapshot and sets `IsFullReload = true` in the response:
   - **Mission:** the mission and its details. Media go into `MissionUploadedMedias` only, not inside the mission details.
   - **Members:** `MemberUserIds` is the company context's `UserIds`.
   - **GPS:** `GpsDevices` and `GpsDeviceMapStates` cover the company context's `GpsDeviceIds`.
   - **Primary target:** `MissionPrimaryTargetUser` comes from the context's `MissionPrimaryTargetUserId`, if it is set.
   - **Privacy and alerts:** `UserLocationPrivacies` for all members, plus their `UserEmergencyAlerts` with status Active.
   - **Messages:** `UserMessages` where `CompanyId` matches and the message is a broadcast (`ToUserId` is null), was sent to the current user, or was sent by them.
   - **User context:** the user context's `UserIds` is replaced with every sender and recipient in those messages, except the current user.
   - **Users:** user records for the members, the primary target and the message users. Build this set as a copy, so the member list isn't changed.
6. **Incremental update.** Here `T_srv = ServerLastUpdate` and `T_db = DbLastUpdate`.
   1. **Membership changes.** If one user has several events after `T_srv`, only their latest event counts.
      - A leave adds the user to `RemoveMemberUserIds` and their device to `RemoveGpsDeviceIds`.
      - A change to private adds the device to `RemoveGpsDeviceIds`.
      - A join queues the user and the device to load.
      - A change to not private queues the device to load.
   2. **Primary target.** If `PrimaryTargetChanges` has any entry after `T_srv`, only the latest one counts. Set `PrimaryTargetChanged = true` and `MissionPrimaryTargetUserId` to that entry's user. A `null` user means the target was cleared. A non-null user is queued to load.
   3. **Messages:** load messages changed after `T_db`, using the same visibility filter as the full reload. Any sender or recipient not yet in the user context is queued to load and added to the user context.
   4. **Mission, mission details and uploaded media:** load each one only if it changed after `T_db`.
   5. **Emergency alerts:** load every alert for the company that changed after `T_db`, whatever its status, so the client can remove alerts that are no longer active.
   6. **Location privacies:** load the members' records that changed after `T_db`.
   7. **GPS devices and map states:** load every queued device in full. For the rest of the company's devices, load only those that changed after `T_db`.
   8. **Users:** load every queued user in full. For the rest of the company's members, the user context's message users and the primary target, load only those that changed after `T_db`.

## 7. Response fields added to `MissionContextDelta`

| Field | Meaning |
|---|---|
| `IsFullReload` | `bool`. When true, the client clears its local state before applying the response. |
| `DbLastUpdate` and `ServerLastUpdate` | The client's next sync point, taken from `DbNow` and `ServerNow`. |
| `PrimaryTargetChanged` | `bool`. Tells a cleared (`null`) primary target apart from "no change". |
| `MissionPrimaryTargetUserId` | `int?`, the new primary target, or `null` if it was cleared. |

## 8. Known issue

After a server restart, one client's request rebuilds the context. A second client then arrives with a `ServerLastUpdate` from before the restart. Step 1 doesn't force a full reload, because the context isn't newly built for that request, and the new lists aren't full. Any change made between that client's last sync and the restart is lost.

Fix: store `CompanyContext.CreatedAt` and do a full reload when `ServerLastUpdate < CreatedAt`.
