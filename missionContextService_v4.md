# MissionContext Service (v4)

v4 keeps only membership in memory. Everything else in the delta comes from the database, filtered by `LatestUpdate > T`.

## 1. Context state

There is one `CompanyContext` per company, kept in a concurrent dictionary keyed by `companyId`. Every timestamp is a database time.

| Element | Content |
|---|---|
| `CreatedAt` | The cursor (`dbNow`) of the request that built the context. It is read before the build's snapshot queries and never changes. |
| `LatestUpdate` | The newest database time known to the context. It starts at `CreatedAt` and every incoming event raises it to `max(LatestUpdate, dbTime)`. |
| `MissionId` | The company's active mission, set at build |
| `Members[userId]` | `GpsDeviceId?`, `IsMember`, `ChangedSince` |

Outside the company contexts, the service keeps:
- **`ClosedCompanies`**: the last `N` closed companies, each `{CompanyId, ClosedAt}`. `N` is a constant in the service file, currently 10.
- **`ReportLag`**: a constant, currently 1 s. See §6.5.

## 2. Reporting changes

There is one method:

```text
ReportMemberChanged(companyId, userId, gpsDeviceId?, isMember, dbTime)
```

The caller reports a change **after** it is committed. The `dbTime` it passes is the `LatestUpdate` value written by that change. The update code doesn't take any lock. It only calls this method.

## 3. Event queue

```csharp
abstract record QueueItem;
sealed record MemberChangedEvent(int CompanyId, int UserId, int? GpsDeviceId, bool IsMember, DateTime DbTime) : QueueItem;
sealed record Barrier(TaskCompletionSource Done) : QueueItem;
```

1. `ReportMemberChanged` increments the `enqueued` counter, writes a `MemberChangedEvent` to one shared async channel and returns.
2. One background worker reads the channel and handles items one at a time, in order:
   - **`MemberChangedEvent`:**
     1. Takes the `AsyncKeyedLock` for its `companyId`.
     2. Applies the event (§4), or skips it if the company has no context.
     3. Releases the lock.
     4. Increments the `processed` counter.
   - **`Barrier`:** resolves its `TaskCompletionSource`. Every item before it is already applied.
3. **`WaitForQueueAsync`:**
   - If `processed == enqueued`, nothing is pending and it returns immediately.
   - Otherwise it writes a `Barrier` to the channel and waits for it outside any lock.
   - It waits only for items queued before the barrier, so later events never delay it.
   - If the request is cancelled, the barrier stays in the queue and is resolved later. That is harmless.

A skipped event (no context) loses nothing: the change was committed before it was reported, so the next build reads it from the database.

## 4. Applying an event

```text
ctx.LatestUpdate = max(ctx.LatestUpdate, dbTime)

m = Members[userId] (create if missing)
if dbTime < m.ChangedSince: skip                 // stale event
m.IsMember     = isMember
m.ChangedSince = dbTime
if gpsDeviceId != null: m.GpsDeviceId = gpsDeviceId
```

- **Stale-event rule:** the entry is overwritten only if `dbTime >= ChangedSince`.
- **Leave:** the entry is kept with `IsMember = false` and the time of the leave. It marks the removal. The stored `GpsDeviceId` is kept, so the removed device is still known.
- **`null` device:** a `null` `gpsDeviceId` in the event never clears a stored device.

## 5. `GetCompanyContextSnapshot(companyId, dbNow)`

```text
lock(companyId)
  if companyId in ClosedCompanies              -> return null
  ctx = cache[companyId]
  if ctx == null:
      company not found or not Active           -> return null
      no Active mission                         -> return null
      ctx = build:
          CreatedAt = LatestUpdate = dbNow
          MissionId = active mission
          Members   = company users: { GpsDeviceId = user's device or null,
                                       IsMember = true,
                                       ChangedSince = User.LatestUpdate }
      cache[companyId] = ctx
  snapshot = copy of { CreatedAt, LatestUpdate, MissionId, Members entries }
unlock
return snapshot
```

- **Why `dbNow` becomes `CreatedAt`:** the request's cursor is read before the build's queries. Using it as `CreatedAt` means the client's next call (`T = dbNow`) doesn't trigger a second full reload, and it saves a database round trip.
- **Why a copy:** steps 6.4 onward read the snapshot without the lock, so the worker can't change it underneath them.

## 6. `GetContextDelta(currentUserId, companyId, MissionContextDeltaRequest)`

Returns `MissionContextDelta`, or `null` if the company isn't available. `T` is `request.DbLastUpdate`, converted from Unix ms to `DateTime`. It may be null.

### 6.1 Cursor

Read the database's current time, for example with `DateTime.UtcNow` in a `.Select` so that Npgsql turns it into `now()`. Convert it to Unix ms, rounded **down**, and use it as `DbLastUpdate` in the response.

The cursor must be read before the queue wait, the snapshot and every query. Anything changed later than the cursor is then picked up on the next call, and at worst sent twice.

### 6.2 Wait for the queue

`await WaitForQueueAsync()`. Every event reported before this point is applied.

### 6.3 Snapshot

`snapshot = GetCompanyContextSnapshot(companyId, dbNow)`. If it is `null`, return `null`.

`activeUserIds` is the set of members with `IsMember = true`.

### 6.4 Mode

- **Full reload:** when `T` is null or `T < snapshot.CreatedAt`. Set `DoReloadAll = true`, and the client clears its local state first.
- **Incremental:** otherwise.

### 6.5 Members

`MemberUsers` is a list of `MissionMemberDto {UserId, GpsDeviceId, MemberChangedSince, IsMember}`.

- **Full:** every entry with `IsMember = true`.
- **Incremental:** every entry with `ChangedSince > T − ReportLag`, both joins and leaves.
  - If `T − ReportLag >= snapshot.LatestUpdate`, nothing has changed and this step is skipped.
  - `newMemberIds`: entries in this delta with `IsMember = true`. These users are loaded in full.
  - `steadyIds`: `activeUserIds − newMemberIds`. For these, only rows changed since `T` are loaded.

`ReportLag` covers the moment between a writer's `SaveChanges()` and its `ReportMemberChanged` call. A change committed before the cursor but reported after the barrier is still sent on the next call. The cost is that a member change from the last `ReportLag` before a sync may be sent twice. The client applies it as an upsert.

**Client rule:** `IsMember = false` means the client removes the user and their device, map state, privacy, alerts and messages.

### 6.6 Users (`Users`)

- **Full:** `activeUserIds`.
- **Incremental:**
  - `newMemberIds`, without a time filter
  - `steadyIds` where `User.LatestUpdate > T`
  - the primary target user, if their target record changed in §6.9

### 6.7 Privacy (`UserLocationPrivacies`)

- **Full:** `activeUserIds`.
- **Incremental:** `newMemberIds` without a time filter, plus `steadyIds` where `LatestUpdate > T`.

### 6.8 Map states (`GpsDeviceMapStates`)

Map states are sent for devices of active members whatever their privacy. The server doesn't filter by privacy, because an incremental call doesn't load every member's privacy.

- **Full:** devices of `activeUserIds`.
- **Incremental:**
  - devices of `newMemberIds`, without a time filter
  - devices of `steadyIds` where the map state's `LatestUpdate > T`

**Client rule:** the client shows a map state only when its user's `PrivacyMode` is 0. It hides a user's map state while their privacy is above 0, and shows it again when it returns to 0. Map states keep arriving while the user is private, so the client already has the latest one when privacy is lifted.

### 6.9 Primary target (`MissionPrimaryTargetUser`)

Load the `MissionPrimaryTargetUser` row for `snapshot.MissionId`.

- **Full:** sent if the row exists.
- **Incremental:** sent if its `LatestUpdate > T`.

`StatusId` tells the client whether the target is active or cleared.

### 6.10 Emergency alerts (`UserEmergencyAlerts`)

- **Full:** Active alerts of `activeUserIds`.
- **Incremental:**
  - Active alerts of `newMemberIds`.
  - Alerts of `steadyIds` with `LatestUpdate > T`. An Active one is added. One that is no longer Active goes in `RemoveEmergencyAlertUserIds`.

### 6.11 Messages (`UserMessages`)

The filter is the same as before, restricted to active members:

```text
UserMessage.CompanyId == companyId
and (ToUserId == null or ToUserId == currentUserId or UserId == currentUserId)
and UserId in activeUserIds
and (ToUserId == null or ToUserId in activeUserIds)
```

- **Full:** every message that matches.
- **Incremental:**
  - matching messages with `LatestUpdate > T`
  - plus every matching message whose sender or recipient is in `newMemberIds`, without a time filter. While those users were not members, the filter hid their messages, so the client doesn't have them even if they are older than `T`.

**Client rule:** when a member arrives with `IsMember = false`, the client drops messages sent by or to that user.

### 6.12 Nothing changed

If the incremental delta is empty, return 204. The client keeps its old `T`.

## 7. Retention and closing

- `Members` entries are never removed while the context exists.
- **`CloseCompany(companyId)`:**
  1. Takes the company lock.
  2. Removes the company's context.
  3. Adds `{companyId, now}` to `ClosedCompanies`, dropping the oldest entry once the list holds `N`.
  4. Releases the lock.

  A closed company never gets a context again.

## 8. DTO changes

| Change | Why |
|---|---|
| Add `List<int>? RemoveEmergencyAlertUserIds` to `MissionContextDelta` | `ActiveUserEmergencyAlertDto` has no status, so the client can't be told an alert is no longer active. |
| `DbLastUpdate` (request and response) and `MissionMemberDto.MemberChangedSince` as Unix ms, rounded down | Already `long`. Convert in both directions with `DateTimeOffset`. |

## 9. Assumptions and limits

- The service runs as a single instance.
- Each company has exactly one active mission. The mission closes together with the company, and neither is reopened.
- **A user has at most one GPS device**, because `Members` holds one `GpsDeviceId` per user.
- **A user's device doesn't change between leaving and rejoining.** If a user rejoins with a different device, the new device ID replaces the old one in the entry. A client that missed the leave would then never be told to remove the old device.
- Each user has at most one emergency alert that matters at a time, so alert removal is keyed by `userId`.

## 10. Open points

1. **The current user in the results.** Team leaves the current user out of `Users`, map states and alerts. Should Mission do the same? The current user's own `MemberUsers` entry is probably still needed.
2. **Mission, details and media.** `MissionContextDelta` has no fields for them. Should they stay in `GetActiveMission`, or should they be added to the delta with the `LatestUpdate > T` rule?
3. **Read status of messages.** `UserReadStatusId` is per user. If marking a message as read doesn't change `UserMessage.LatestUpdate`, read-status changes never reach the delta.
