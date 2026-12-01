# MissionContext Service: specification for review

## 1. Purpose

`MissionContextService` gives each mission client the changes to its mission context since its last sync, or a full snapshot when an incremental update isn't possible.

Membership is the only thing tracked in memory. A user who leaves can't be found by a database query on `LatestUpdate`, because their `CompanyId` no longer matches. So the service keeps a small per-company record of who joined and who left, and when. Everything else is read from the database with `LatestUpdate > T`.

## 2. Assumptions

- The API runs as a single instance.
- The caller has already checked that the current user belongs to the company.
- A company has at most one active mission. The mission closes together with the company, and neither is reopened.
- A user has at most one GPS device, and it doesn't change between leaving and rejoining.
- Every timestamp is a database time. The client's cursor is Unix milliseconds.

## 3. In-memory state

### 3.1 CompanyContext

One per company, kept in a concurrent dictionary keyed by `companyId`.

| Field | Meaning |
|---|---|
| `CreatedAt` | The cursor of the request that built the context. It never changes. |
| `LatestUpdate` | The newest event time applied. It starts at `CreatedAt`. |
| `MissionId` | `int?`, the company's Active mission. It is read once when the context is built and is `null` if there is none. |
| `Members[userId]` | `GpsDeviceId?`, `IsMember`, `ChangedSince` |

### 3.2 Service-wide state

| Item | Meaning |
|---|---|
| Company lock | `KeyedAsyncLock<int>`: one async lock per company, so different companies never wait for each other |
| `ClosedCompanies` | The last `N` closed companies, each `{CompanyId, ClosedAt}` |
| `N` | Constant `ClosedCompaniesCount`, currently 10 |
| `ReportLag` | Constant, currently 1 s |
| `enqueued`, `processed` | Event counters used by the queue barrier |

## 4. Reporting membership changes

```text
ReportMemberChanged(companyId, userId, gpsDeviceId?, isMember, dbTime)
```

- The writer calls it **after** the change is committed.
- `dbTime` is the `User.LatestUpdate` value written by that change. EF reads it back on save.
- The writer takes no lock and does nothing else.

### 4.1 Where it is called

| Action | Reports | Device |
|---|---|---|
| `JoinMission` | a leave from the user's previous company, if any, then a join to the mission's company | `session.MobileGpsDeviceId` |
| `LeaveMission` | a leave from the user's company | `session.MobileGpsDeviceId` |
| `StartMission` | a leave from the creator's previous company, if any, then a join to the new company. The new company has no context yet, so the join is skipped. | `session.MobileGpsDeviceId` |
| `CompleteMission` | no event: it calls `CloseCompany` (§7) after saving, even if the request is cancelled after the save | — |
| Mock members (`MockMissionMemberMove`) | a leave from the previous company, if any, then a join to the mission's company | the mock device |

## 5. Event queue

### 5.1 Items

- `MemberChangedEvent(companyId, userId, gpsDeviceId?, isMember, dbTime)`
- `Barrier(TaskCompletionSource)`

### 5.2 Flow

1. `ReportMemberChanged` increments `enqueued`, writes the event to one shared async channel and returns.
2. One background worker reads the channel and handles items in order:
   - **Event:**
     1. Take the company lock.
     2. Apply the event (§5.3), or skip it if the company has no context.
     3. Release the lock.
     4. Increment `processed`, even if applying failed. A failure is logged.
   - **Barrier:** resolve it.

### 5.3 Applying an event

```text
ctx.LatestUpdate = max(ctx.LatestUpdate, dbTime)
m = Members[userId] (create if missing)
if dbTime < m.ChangedSince: skip
m.IsMember = isMember; m.ChangedSince = dbTime
if gpsDeviceId != null: m.GpsDeviceId = gpsDeviceId
```

- **A user who leaves** keeps their entry with `IsMember = false`, the time of leaving and the device ID. That entry is how the removal is reported.
- **Out-of-order events** are ignored by the `dbTime < ChangedSince` check.
- **An event for a company with no context** is skipped. The next build reads the change from the database, because it was committed before it was reported.

### 5.4 `WaitForQueueAsync`

- If `processed >= enqueued`, it returns immediately.
- Otherwise it enqueues a `Barrier` and waits for it outside any lock.
- It waits only for items queued before the barrier, so it can't be held up indefinitely by later events.
- Cancelling the wait is harmless.

## 6. `GetCompanyContextSnapshot(companyId, dbNow)`

Runs under the company lock:
1. If the company is in `ClosedCompanies`, return `null`.
2. If the context isn't cached, build it:
   - If the company is missing or not Active, return `null`.
   - Otherwise build it with:
     - `CreatedAt = LatestUpdate = dbNow`
     - `MissionId`: the Id of the company's Active mission, or `null`
     - `Members`: the company's users with `StatusId = Active`, each with `IsMember = true` and `ChangedSince = User.LatestUpdate`
     - each member's device: their Active `GpsDevice` updated most recently, or `null`
3. Return a copy of `CreatedAt`, `LatestUpdate`, `MissionId` and the `Members` entries.

The rest of the request reads only the copy, so it can run without the lock.

## 7. `CloseCompany(companyId)`

Runs under the company lock:
1. Removes the context.
2. Adds `{companyId, now}` to `ClosedCompanies`, unless it is already there, dropping the oldest entry once the list holds `N`.

A closed company never gets a context again.

## 8. `GetContextDelta(currentUserId, companyId, MissionContextDeltaRequest)`

### 8.1 Endpoint

`POST /api/mission/context` with the body `MissionContextDeltaRequest`:

```json
{ "dbLastUpdate": 1764500000000 }
```

`dbLastUpdate` is the `DbLastUpdate` of the previous response, in Unix ms, or `null` (or omitted) for a full reload. It is POST only because the request has a body. The call changes nothing.

The company is the `CompanyId` claim of the caller's token.

| Response | When |
|---|---|
| 200 with `MissionContextDelta` | full reload, or an incremental update with changes |
| 204 | incremental update with no changes |
| 410 | the caller has no company, or the company is closed, missing or not Active |

### 8.2 Preparation

`T` is `request.DbLastUpdate`, which may be null.

1. **Cursor.** Read the database's current time with `select now()` and return it as Unix ms in `DbLastUpdate`. It must be read before every other step, so that anything changed after it is picked up on the next call.
2. **Queue.** `await WaitForQueueAsync()`.
3. **Snapshot.** `snapshot = GetCompanyContextSnapshot(companyId, dbNow)`. If it is `null`, return 410.
   - `activeUserIds`: members with `IsMember = true`.
4. **Mode.** Use a **full reload**, and set `DoReloadAll = true`, if `T` is null or `T < snapshot.CreatedAt`. Otherwise use an **incremental** update.

### 8.3 The current user

The current user's own records are never loaded from the database: their user record, privacy, map state and alerts are all left out. This includes the primary target user when that is the current user. They are still included in:
- **`MemberUsers`:** their own entry, which comes from memory.
- **Messages:** every message they can see involves them.

So below, `otherUserIds` is `activeUserIds` without the current user.

### 8.4 Content

`newMemberIds` and `steadyIds` exist only in incremental mode. Neither contains the current user:
- `newMemberIds`: users whose `Members` entry in this delta has `IsMember = true`. They are loaded in full, without a time filter.
- `steadyIds`: `otherUserIds − newMemberIds`. Only their records changed since `T` are loaded.

| Part | Full reload | Incremental |
|---|---|---|
| `MemberUsers` | entries with `IsMember = true` | entries with `ChangedSince > T − ReportLag`, both joins and leaves. Skipped if `T − ReportLag >= snapshot.LatestUpdate`. |
| `Users` | `otherUserIds` | `newMemberIds`, plus `steadyIds` with `User.LatestUpdate > T`, plus the primary target user without a time filter if the target row changed (unless it is the current user) |
| `UserLocationPrivacies` | `otherUserIds` | `newMemberIds`, plus `steadyIds` with `LatestUpdate > T` |
| `GpsDeviceMapStates` | devices of `otherUserIds` | devices of `newMemberIds`, plus devices of `steadyIds` with `LatestUpdate > T` |
| `MissionPrimaryTargetUser` | the row with `MissionId == snapshot.MissionId`, only if `TargetUserId` is set and `StatusId` is Active. Skipped when `MissionId` is `null`. | the same row, if `LatestUpdate > T`, whatever its content: also when `TargetUserId` is empty or `StatusId` is Cancelled, so the client learns the target was cleared. Skipped when `MissionId` is `null`. |
| `UserEmergencyAlerts` | Active alerts of `otherUserIds` | Active alerts of `newMemberIds`, plus every alert of `steadyIds` with `LatestUpdate > T`, whatever its status |
| `UserMessages` | every message that matches the filter | matching messages with `LatestUpdate > T`, or whose read status for the current user changed after `T` (`UserMessage2User.LatestUpdate`), plus every matching message sent by or to a new member. Here new members include the current user if they just rejoined. |

**Message filter:**

```text
CompanyId == companyId
and StatusId == Active
and (ToUserId == null or ToUserId == currentUserId or UserId == currentUserId)
and UserId in activeUserIds
and (ToUserId == null or ToUserId in activeUserIds)
```

Each message carries `UserReadStatusId`, the current user's `UserMessage2User.StatusId`.

### 8.5 Why the delta can be trusted

| Risk | How it is handled |
|---|---|
| A row changed while the queries run | The cursor is read first, so the row comes again on the next call. |
| An event reported but not yet applied | The barrier waits until it is applied, before the snapshot is taken. |
| A change committed but not yet reported | `ReportLag` widens the member comparison by 1 s. |
| A server restart, or a context built after the client's last sync | `T < CreatedAt` forces a full reload. |
| Events applied out of order | The `dbTime < ChangedSince` check skips older events. |
| The same record sent twice | The client applies every record as an upsert. |

## 9. Client rules

1. If `DoReloadAll = true`, clear local state before applying the response.
2. Apply every record as an upsert. Ignore removals of IDs that aren't present.
3. A `MemberUsers` entry with `IsMember = false` means: remove that user, their device and map state, their privacy, their alerts, and messages sent by or to them.
4. Show a map state only while its user's `PrivacyMode` is 0.
5. Keep an emergency alert only while its `StatusId` is Active. Drop it when it arrives with any other status.
6. On 204, keep the current cursor.
7. Otherwise store `DbLastUpdate` and send it on the next call.
8. On 410, the mission context is gone.

## 10. DTO changes

| Change | Why |
|---|---|
| `MissionContextDelta.UserEmergencyAlerts` is `List<UserEmergencyAlertDto>` | It carries `Id` and `StatusId`, so a changed alert tells the client whether it is still active. No separate remove list is needed. |
| `UserLocationPrivacyDto.UserId` added | Without it the client can't tell whose privacy record it is. |
| `MissionMemberDto.GpsDeviceId` added | The member entry names the device to show or remove. |
| `DbLastUpdate` (request and response) and `MissionMemberDto.MemberChangedSince` as Unix ms | Already `long`. Convert with `DateTimeOffset`. |

## 11. Implementation

| File | Contents |
|---|---|
| `api-server/Controllers/Missions/Services/MissionContextStore.cs` | Singleton background service: contexts, event queue, barrier, `ReportMemberChanged`, `CloseCompanyAsync`, `WaitForQueueAsync`, `GetCompanyContextSnapshotAsync` |
| `api-server/Controllers/Missions/Services/MissionContextService.cs` | Scoped service: `GetContextDeltaAsync` |
| `api-server/Controllers/Missions/Services/KeyedAsyncLock.cs` | The per-company async lock |
| `api-server/Controllers/Missions/MissionContextController.cs` | `POST /api/mission/context` |
| `api-server/core/DiHelper.cs` | Registrations |

## 12. Open points

1. **Mission, details and media.** `MissionContextDelta` has no fields for them. Should they stay in `GetActiveMission`, or move into the delta?
2. **Primary target in incremental `Users`.** The full reload doesn't load the primary target user separately, but the incremental branch does when the target row changes. Should the two match?
3. **Privacy is enforced only on the client.** Private users' map states are sent to every client and hidden there, so a private location still reaches other devices. Confirm that this is acceptable.
4. **Other company changes.** `JoinMembership` also puts users into companies (when they have none) and doesn't report it. Changing a user's company anywhere else would need a `ReportMemberChanged` call too.
