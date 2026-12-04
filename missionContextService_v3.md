# MissionContext: events and context state (v3)

This version covers the context state, the `Report*` methods and the event queue. The `GetContextDelta` logic is not included.

## 1. Context state

There is one `CompanyContext` per company, kept in a concurrent dictionary keyed by `companyId`. Every timestamp is a database time. For events, it is the `LatestUpdate` written to the record by the change.

| Element | Content |
|---|---|
| `CreatedAt` | The database server's current UTC time, read once when the context is built and before the snapshot queries. It never changes. |
| `LatestUpdate` | The newest database time known to the context. It starts at `CreatedAt` and every incoming event raises it to `max(LatestUpdate, dbTime)`. |
| `MissionId` | The company's active mission |
| `MissionPrimaryTargetUserId`, `PrimaryTargetChangedSince` | The current primary target (nullable) and when it last changed |
| `Members[userId]` | `IsMember`, `MemberChangedSince` |
| `UserPrivacy[userId]` | `PrivacyMode`, `PrivacyChangedSince` |
| `UserChange[userId]` | `ChangedSince` |
| `GpsDevices[gpsDeviceId]` | `UserId` (link to the owner), `IsActive`, `ActiveChangedSince`, `PrivacyMode`, `PrivacyChangedSince` |
| `EmergencyAlerts[userId]` | `StatusId`, `StatusChangedSince` |

A device is visible when `IsActive && PrivacyMode == 0`.

Outside the company contexts, the service keeps **`ClosedCompanies`**: the last `N` closed companies, each `{CompanyId, ClosedAt}`. `N` is a constant in the service file, currently 10.

## 2. Building a context

A context is built when a company is first requested, under the company lock:
1. If the company is in `ClosedCompanies`, there is no context.
2. If the company doesn't exist or its status isn't Active, there is no context.
3. If the company has no active mission, there is no context.
4. Otherwise the context is built:
   1. Read `CreatedAt` as the database server's current UTC time. Set `LatestUpdate = CreatedAt`.
   2. Load the active mission and its primary target. Set `PrimaryTargetChangedSince` to the mission's `LatestUpdate`.
   3. Load the company's users:
      - `Members`: `IsMember = true`, `MemberChangedSince = User.LatestUpdate`
      - `UserChange`: `ChangedSince = User.LatestUpdate`
      - `UserPrivacy`: from `UserLocationPrivacy`, including its `LatestUpdate`
   4. Load each member's devices into `GpsDevices`:
      - `UserId`: the owner
      - `IsActive = true`, `ActiveChangedSince` = the owner's `User.LatestUpdate`
      - `PrivacyMode` and `PrivacyChangedSince`: copied from the owner's `UserPrivacy`
   5. Load the members' Active emergency alerts into `EmergencyAlerts`, with `StatusChangedSince` set to the alert's `LatestUpdate`.

## 3. Reporting changes

The caller reports a change **after** it is committed. The `dbTime` it passes is the `LatestUpdate` value written by that change.

| Method | Meaning |
|---|---|
| `ReportMemberChanged(companyId, userId, gpsDeviceId?, isMember, dbTime)` | The user joined or left the company |
| `ReportPrivacyChanged(companyId, userId, gpsDeviceId?, privacyMode, dbTime)` | The user's location privacy changed |
| `ReportUserChange(companyId, userId, dbTime)` | The user's record changed |
| `ReportPrimaryTargetChanged(companyId, userId?, dbTime)` | The mission's primary target changed or was cleared |
| `ReportUserEmergencyAlert(companyId, userId, statusId, dbTime)` | The user's emergency alert status changed |

For a user with several devices, the caller sends one join or privacy event per device, all with the same `dbTime`. For a user with no devices, it sends one event with `gpsDeviceId = null`.

## 4. Event queue

1. Every `Report*` method only writes the event to one shared async channel and returns.
2. One background worker reads the channel and handles events one at a time, in the order they arrived.
3. For each event, the worker takes the `AsyncKeyedLock` for the `companyId`, applies the event and releases the lock.
4. If the company has no context, the event is skipped. The next build reads the change from the database, because it was committed before it was reported.

## 5. Applying events

**For every event applied to an existing context:** set `LatestUpdate = max(LatestUpdate, dbTime)`.

**Stale-event rule:** a stored value is overwritten only if `dbTime >=` its stored timestamp. Each timestamp is checked on its own.

**`ReportMemberChanged`:**
1. Get or create `Members[userId]` and apply `IsMember` and `MemberChangedSince`, subject to the rule.
2. **On join** (`isMember = true`):
   - Raise `UserChange[userId].ChangedSince` to `dbTime`.
   - If `gpsDeviceId` is set:
     - Get or create `GpsDevices[gpsDeviceId]`. A new device takes its privacy fields from `UserPrivacy[userId]`. With no entry there, it gets mode 0 and time `MinValue`.
     - Set `UserId = userId`, then apply `IsActive = true` and `ActiveChangedSince`, subject to the rule.
3. **On leave** (`isMember = false`):
   - Every device with `UserId == userId` gets `IsActive = false` and `ActiveChangedSince = dbTime`, each subject to the rule.
   - `gpsDeviceId` is ignored.
   - `EmergencyAlerts[userId]` and `UserChange[userId]` are removed.

**`ReportPrivacyChanged`:**
1. Get or create `UserPrivacy[userId]` and apply `PrivacyMode` and `PrivacyChangedSince`, subject to the rule.
2. If `gpsDeviceId` is set:
   - Get or create `GpsDevices[gpsDeviceId]`. A new device starts with `IsActive = false`.
   - Set `UserId = userId`, then apply `PrivacyMode` and `PrivacyChangedSince`, subject to the rule.

**`ReportUserChange`:**
1. If `Members[userId]` is missing or `IsMember = false`, skip the event.
2. Otherwise raise `UserChange[userId].ChangedSince` to `dbTime`.

**`ReportPrimaryTargetChanged`:** apply `MissionPrimaryTargetUserId` and `PrimaryTargetChangedSince`, subject to the rule.

**`ReportUserEmergencyAlert`:**
1. If `Members[userId]` is missing or `IsMember = false`, skip the event.
2. Otherwise get or create `EmergencyAlerts[userId]` and apply `StatusId` and `StatusChangedSince`, subject to the rule.

## 6. Retention and closing

- Users who left stay in `Members` with `IsMember = false`, and their devices stay in `GpsDevices` with `IsActive = false`. Both keep the time they changed, which marks the removal.
- `UserPrivacy` entries are kept.
- `UserChange` and `EmergencyAlerts` entries are removed when their user leaves.
- **`CloseCompany(companyId)`:**
  1. Takes the company lock.
  2. Removes the company's context.
  3. Adds `{companyId, now}` to `ClosedCompanies`, dropping the oldest entry once the list holds `N`.
  4. Releases the lock.

  A closed company never gets a context again. Its mission is closed together with it, and neither is reopened.

## 7. Assumptions

- The service runs as a single instance.
- Each company has exactly one active mission.
- Each user has at most one emergency alert that matters at a time, so alerts are keyed by `userId`.

**Defaults to confirm.** These were not decided explicitly:
- `ReportUserChange` skips users who are not members.
- A join raises `UserChange` without a separate call.
- A leave removes the user's `UserChange` entry.
