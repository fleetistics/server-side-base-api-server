# Email MFA on login: specification

Status: design agreed in discussion, revised 15 Dec 2026 after a review against the code; nothing built. Scope: second factor by a
code sent to the user's email, for the portal and the mobile app. Authenticator apps (TOTP) are a planned second method and are only
prepared for here (the `Method` column).

## 1. Decisions taken

| # | Decision |
|---|----------|
| 1 | The flag is per user only, and it is the existing column `user.IsMfaEnabled` (bool?, null means off). No new flag column. No company policy yet. |
| 2 | `IsMfaEnabled` changes only through the user's own enable/disable endpoints, with a code (4.6). PATCH can no longer change it (4.8). |
| 3 | The page generates a secret `S`, sends only `H = SHA-256(S)` when login starts, and sends `S` itself to verify (PKCE style). |
| 4 | The server issues the challenge id `C` (256 bits random). Only its hash is stored. |
| 5 | The first response of a flagged login carries no session: HTTP 202, never 200. |
| 6 | Portal and app use the same flow. They differ only in how the session and the trusted-device token are delivered (cookie vs body), as the existing login endpoints already do. |
| 7 | "Trust this device" is part of the first version. Default unticked, 30 days. |
| 8 | `app_auto_login` follows the same MFA rule as `app_login`. For an existing user it checks the password exactly like a normal login (`AuthService.LoginAsync`), so exempting it would bypass MFA. Device-UID users have no email and are never flagged, so their auto-login is unchanged. |
| 9 | Refresh (`/refresh`) never triggers MFA: MFA happens once, when a session is created. |
| 10 | The code goes out through the notifications outbox from a template, wrapped in `<secure>`. It is never logged, and there is no logging fallback. |
| 11 | Writes to a challenge use EF optimistic concurrency (the `LatestUpdate` token): a concurrent change makes the loser fail with the uniform error. |
| 12 | Hashes are stored as `bytea(32)`. |
| 13 | Changing the email is refused while MFA is on (4.8): the email is the factor. |

## 2. Data model

**Names as built (step 2, 15 Dec 2026).** The repo rules (`ai-rules/db-structure.md` 4, 6, 12) changed some names below. Tables
carry the area prefix `mfa_`: `mfa_challenge`, `mfa_trusted_device`, `mfa_event`, `mfa_session_trusted_device`, plus the ref tables
`mfa_challenge_kind`, `mfa_method_type`, `mfa_event_type`. `Purpose` is `KindId`, `Method` is `MethodId`, the event `Type` is `TypeId`
(refs, with real FKs). Times are `<Event>Date`: `CreatedAt` is `CreationDate`, `ExpiresAt` is `ExpirationDate`, `LastSentAt` is
`LastSentDate`, `ConsumedAt` is `ConsumedDate`, `InvalidatedAt` is `InvalidatedDate`, `LastUsedAt` is `LastUsedDate`, `RevokedAt` is
`RevokedDate`; `UserSessionSourceId` on the device is `SessionSourceId`. The link table has its own `Id` (rule 13.1) with a unique index
on `UserSessionId`. Entities are in `db-model/migration/Mfa/`, the mapping in `MainDatabaseContext.Mfa.cs`, the migration is `MfaCreate`.
The rest of this document keeps the original names; read them through this mapping.

All tables snake_case like the rest. Reference to hand-checked migrations: build Release only, `dotnet ef migrations add ... --no-build
--configuration Release` inside `main-database`, complete `Down` by hand. `Database:MigrateOnStartup` is false in dev, so apply with
`dotnet ef database update`.

### 2.1 `user`

No new column. The existing `IsMfaEnabled` (bool?, added in migration `20261111211206`) is the flag; null and false both mean off.
`IsEmailVerified` (bool?) is respected but nothing sets it yet (see 10).

### 2.2 `mfa_challenge`

One row per challenge. `Purpose` lets the same table serve login, enabling and disabling MFA.

| Column | Type | Notes |
|--------|------|-------|
| `ChallengeIdHash` | bytea(32), PK | `SHA-256(C)`. The plain `C` exists only in the response. |
| `UserId` | int, FK user, index | |
| `Purpose` | smallint | 1 Login, 2 EnableMfa, 3 DisableMfa. |
| `Method` | smallint | 1 Email (2 Totp later). |
| `CodeHash` | bytea(32) | `HMAC-SHA256(mfaKey, ChallengeIdHash \|\| code)`. See 4.1. |
| `PkceHash` | bytea(32) null | `H` from the client. Required for Purpose 1, null otherwise. |
| `PendingLogin` | jsonb null | The login context to create the session after success: `UserSessionSourceId`, `RememberMe`, `GpsDeviceSerial`, `ClientSideInfo`. Purpose 1 only. The verify request does not repeat it. |
| `ClientIp` | text null | At creation, for audit. |
| `Attempts` | smallint not null default 0 | Verify requests counted on this challenge. Not reset by a resend. |
| `ResendCount` | smallint not null default 0 | For audit. The send limit is per user (4.4). |
| `CreatedAt` | timestamptz not null | |
| `LastSentAt` | timestamptz not null | For the resend cooldown. |
| `ExpiresAt` | timestamptz not null | `LastSentAt` + `Mfa:CodeLifetime`. |
| `ConsumedAt` | timestamptz null | Set on success. |
| `InvalidatedAt` | timestamptz null | Set on lockout or when a newer challenge replaces it. |
| `LatestUpdate` | timestamptz | Like the other tables (trigger). It is the EF concurrency token: never turn it off for this table (4.9). |

Indexes: PK; `(UserId, Purpose)` where `ConsumedAt is null and InvalidatedAt is null`.

### 2.3 `trusted_device`

| Column | Type | Notes |
|--------|------|-------|
| `Id` | int identity, PK | Shown in the profile list. |
| `UserId` | int, FK user, index | |
| `TokenHash` | bytea(32), unique | `SHA-256(token)`. Token is 256 bits random, shown to the client once, rotated on each use. |
| `Name` | text | From `ClientSideInfo` (platform, app version, platform details), e.g. "Android app 2.4.1". Not from the user agent: for the app that is the HTTP library. |
| `UserSessionSourceId` | smallint | Portal or app. |
| `CreatedAt`, `LastUsedAt`, `ExpiresAt` | timestamptz | `ExpiresAt` = last code entry + `Mfa:TrustedDeviceLifetime` (fixed, not sliding). |
| `RevokedAt` | timestamptz null | |
| `LatestUpdate` | timestamptz | Like the other tables. |

### 2.4 `user_session_trusted_device` (link table)

`UserSession` lives in the shared `server-side-commons/exs.modelCommons` project, so the link is a table of its own in the MFA area
instead of a new `user_session` column.

| Column | Type | Notes |
|--------|------|-------|
| `UserSessionId` | int, PK, FK user_session | |
| `TrustedDeviceId` | int, FK trusted_device, index | |

A row is added when the session was created through a trusted device or by a verify that trusted the device. It lets the device list
mark the current device (`IsCurrent`) without the token being sent.

### 2.5 `mfa_event`

Audit and the source of the per-user limits (4.3, 4.4). `Id` bigint identity, `UserId` int null, `Type` smallint, `ChallengeIdHash` bytea
null, `Ip` text null, `CreatedAt` timestamptz. Index `(UserId, Type, CreatedAt)`.

Types: ChallengeIssued, CodeSent, SendFailed, CodeFailed, Locked, Resent, Succeeded, DeviceTrusted, DeviceRevoked, MfaEnabled, MfaDisabled.

### 2.6 Cleanup

A `BackgroundService` like `ClientLogRetentionService`: deletes `mfa_challenge` rows older than 1 day, `trusted_device` rows expired or
revoked more than 30 days ago, and `mfa_event` rows older than `Mfa:EventRetention`.

## 3. Configuration (`Mfa:*`)

As built (`MfaOptions`): durations are integers with the unit in the name, like `AuthOptions`: `CodeLifetimeMinutes`,
`ResendCooldownSeconds`, `TrustedDeviceLifetimeDays`, `EventRetentionDays`. Every number has a floor (`CodeLength` is kept between
4 and 10), so a bad value never switches a limit off.

| Key | Default |
|-----|---------|
| `Mfa:Enabled` | true. If false, the flag is ignored (kill switch). |
| `Mfa:CodeLength` | 6 |
| `Mfa:CodeLifetime` | 10 min |
| `Mfa:MaxAttempts` | 5 per challenge, resends included |
| `Mfa:ResendCooldown` | 60 s |
| `Mfa:MaxSendsPerHour` | 5 per user in any 60 minutes, all purposes, first sends and resends together (count of `CodeSent` events) |
| `Mfa:MaxFailuresPerHour` | 10 per user in any 60 minutes (count of `CodeFailed` events). At the limit, verify answers 429 until the oldest counted failure is 60 minutes old. |
| `Mfa:MaxFailuresPerDay` | 30 per user in any 24 hours, same behaviour |
| `Mfa:TrustedDeviceLifetime` | 30 days |
| `Mfa:EventRetention` | 90 days |
| `Mfa:KeySecret` | Derived from `Jwt:SigningKey` with `HMAC(SigningKey, "mfa-code-v1")` unless set (same approach as the refresh key in `TokenService`). |
| `RateLimiting:Mfa:PermitLimit` | 10 per minute per IP, for the `mfa` rate-limit policy (verify, resend, enable/disable). |

## 4. Algorithms

### 4.1 Code, hashes, comparisons

- Code: uniform random decimal string of `CodeLength` digits from `RandomNumberGenerator`, leading zeros kept.
- `C`: 32 random bytes, base64url. `ChallengeIdHash = SHA-256(bytes of C)`.
- `CodeHash = HMAC-SHA256(mfaKey, ChallengeIdHash || UTF8(code))`.
- PKCE: client `S` = 32 random bytes base64url (kept in memory only). `H = base64url(SHA-256(ASCII(S)))`. Server stores the decoded 32 bytes.
- Every comparison of a secret uses `CryptographicOperations.FixedTimeEquals`.

### 4.2 Login (portal_login, app_login, app_auto_login)

1. Existing validation, `login` rate limit and `LoginThrottle` run first. Request gains `PkceChallenge` (string, 43 chars base64url, required when
   the user ends up needing MFA) and, for the app, `TrustedDeviceToken` (string, optional). The portal reads the trusted-device cookie instead.
2. Credentials are verified, and the existing checks run as today. Wrong password: unchanged 401. Nothing about MFA leaks before this point.
   (The GPS device step stays where it is for now; see 10.)
3. `Mfa:Enabled` false or `user.IsMfaEnabled` not true: create the session as today. This covers device-UID users of `app_auto_login`.
4. A trusted-device token is present, matches a row of this user with `RevokedAt` null and `ExpiresAt` in the future: rotate the token (new
   token, same row, `LastUsedAt` now; a concurrency conflict means another login used it first, so continue with step 5), create the session
   with a `user_session_trusted_device` row and return the new token (cookie or body).
5. Otherwise:
   1. If `PkceChallenge` is missing or malformed: 400.
   2. The user's sends in the last 60 minutes reached `MaxSendsPerHour`: 429 (same body as throttle). Checked before step 3, so a refused
      login does not kill a challenge that is still in use.
   3. Invalidate this user's open Login challenges (one bulk `ExecuteUpdate`, see 4.9).
   4. Add the `mfa_challenge` row (Purpose 1, `PendingLogin` filled), queue the email (4.5) and add the `CodeSent` event, all in one `SaveAsync`.
   5. Queuing fails (email transport off, template missing): nothing is saved; audit `SendFailed`; return 503 `mfa_send_failed`. This is the
      only send failure the server can see. A delivery that fails later shows up as "no email arrived", and the user presses Resend.
   6. Return HTTP 202 with the challenge data (6.1). No tokens, no cookies.

### 4.3 Verify (mfa/verify)

1. Rate limit with the `mfa` policy.
2. Load the challenge (tracked) by `SHA-256(ChallengeId)`. Missing, wrong purpose, expired, consumed or invalidated: 401 `mfa_invalid`.
   Every failure below uses the same body, so nothing says which check failed.
3. The user's `CodeFailed` events reached `MaxFailuresPerHour` (last 60 min) or `MaxFailuresPerDay` (last 24 h): 429 with `RetryAfterSeconds`.
4. If `Attempts >= MaxAttempts`: set `InvalidatedAt`, save, audit `Locked`, same error. Otherwise `Attempts + 1` and save **before any
   comparison**. A `DbUpdateConcurrencyException` (another request changed the challenge first) gives the same error. So parallel guesses
   on one challenge get one comparison per save that wins.
5. Compare `SHA-256(ASCII(S))` with `PkceHash`, then the code with `CodeHash`. Either differs: audit `CodeFailed`, same error.
6. Consume: set `ConsumedAt = now` and save. A concurrency exception means a concurrent request won: same error.
7. Invalidate the user's other open challenges (bulk `ExecuteUpdate`).
8. If `RememberDevice`: create a `trusted_device` row and return the token (cookie or body).
9. Create the session from `PendingLogin` (with a `user_session_trusted_device` row when step 8 ran) through the same code as a plain login and return the
   normal login response (same shape as 200 from login).

### 4.4 Resend (Purpose 1)

1. Same rate limit, lookup and checks as verify steps 1 to 2, plus the PKCE secret check (`S` must match, constant time; a mismatch is
   audited as `CodeFailed` and gives the same error).
2. `now - LastSentAt < ResendCooldown`: 429 with `ResendAvailableInSeconds`.
3. The user's sends in the last 60 minutes reached `MaxSendsPerHour`: 429.
4. New code and `CodeHash`, `ResendCount + 1`, `LastSentAt = now`, `ExpiresAt = now + CodeLifetime`. `Attempts` is NOT reset: the
   challenge keeps its 5 attempts in total. The old code stops working. Queue the email and add `CodeSent`/`Resent` in the same save;
   queuing failure as in 4.2. A concurrency exception (a parallel resend or verify won) gives 429 with `ResendAvailableInSeconds`.
5. Return 200 with `ResendAvailableInSeconds` and `ExpiresInSeconds`. The challenge id does not change.

Enable/disable (Purpose 2 and 3) have no resend: the user calls `start` again, which replaces the open challenge.

### 4.5 Email

New `IMfaCodeSender` next to `IPasswordResetKeySender`, through `INotificationSender.CreateEmailFromTemplateAsync` (the notifications
outbox), template key `mfa-code`, one `notification_template` row per language, with a data class like `ResetPasswordData`. Variables: user
name, code, minutes of validity. The text must say not to share the code and what to do if the user did not try to log in.

- The template wraps the code in `<secure>...</secure>` in every part where it appears (subject, text, HTML), as `password-reset` does with
  its link. The api-server's outbox keeps the message only until the sender takes it (encrypted when the payload cipher is configured), and
  the sender removes the tags before sending and keeps a copy with the code masked (`XXXX`).
- The code is never logged. There is no logging fallback like `NoDeliveryPasswordResetKeySender`: with the email transport off, flagged
  logins get 503. Tests use a fake sender that captures the code.

### 4.6 Enabling and disabling MFA (profile, authenticated, caller only)

- All endpoints are under `/api/users/me/mfa`, so they only ever act on the caller. `mfa` rate limit. `start` counts toward `MaxSendsPerHour`.
- Enable: `start` requires `IsEmailVerified == true` and `IsMfaEnabled` not true (else 409). It sends a Purpose 2 code to the user's email.
  `confirm` verifies it and sets `IsMfaEnabled = true`, revokes all trusted devices and ends the user's other sessions (the current one stays).
- Disable: the same two steps with Purpose 3. `start` requires `IsMfaEnabled == true`. On success set `IsMfaEnabled = false` and revoke all
  trusted devices.
- `confirm` checks `challenge.UserId == caller` and the purpose, and uses the same verify rules (failure limits, attempts, hashing, expiry,
  concurrency) but no PKCE, since the caller is already authenticated.

### 4.7 Trusted devices: revocation

Set `RevokedAt` for all rows of the user on: password reset, MFA enable or disable, and `DELETE /api/users/me/trusted-devices`. A single
row on `DELETE /api/users/me/trusted-devices/{id}`. Password change and a user status leaving active should also revoke, but neither has an
endpoint today (see 10).

The portal keeps one `mf_td` cookie per browser. If a second user on the same browser trusts it, their token replaces the first user's,
who is then asked for a code again. Accepted for v1 (shared depot PCs are the case to watch).

### 4.8 User PATCH (`PATCH /api/users/{id}`)

- `IsMfaEnabled` stays in `UserPatchDto` for backward compatibility (the portal's admin `EditUserDialog` and both apps' generated
  `UserPatchDto` send it), but PATCH can no longer change it: a value equal to the stored one (null counts as false) is accepted and
  ignored, a different value gets 409 `mfa_use_profile_flow`. The admin toggle is removed from the portal later.
- `Email` may be changed only by the user themself (caller == target), and is refused with 409 `mfa_email_locked` while `IsMfaEnabled` is
  true: the user disables MFA first, which needs a code sent to the current address. A changed email sets `IsEmailVerified = false`.

### 4.9 Concurrency

- Single-challenge writes (verify, resend, lockout, consume) load the row tracked, change it and `SaveAsync`. The `LatestUpdate` token makes a
  save fail when the row changed after it was read; the request catches `DbUpdateConcurrencyException` and answers as described in each step.
  Every concurrent write to one challenge is a real conflict, so failing the loser is the wanted behaviour (unlike `user_session`, where two
  independent refresh chains share a row and `AuthService` had to use conditional updates).
- "Invalidate the user's open challenges" is one bulk `ExecuteUpdateAsync`. It changes `LatestUpdate` (trigger), so a verify racing on an
  old challenge fails its save, which is intended.

## 5. Where it plugs in

- `AuthService.LoginAsync`: the MFA decision (4.2 steps 3 to 5) after the password check. `LoginStatus` gains `MfaRequired` (carrying the
  challenge data). Verify needs the session-creation part of `LoginAsync` as something it can call; how far to split it is in 10.
- `portal_login`, `app_login` and `app_auto_login`: `ProducesResponseType` adds 202 (challenge data), 400 and 503.
- The cookie variant sets the trusted-device cookie `mf_td` (httpOnly, Secure like the refresh cookie, SameSite as the refresh cookie, path `/api/auth_cookie`).
- `LoginAsync` is the only place that creates `user_session` rows (checked 15 Dec 2026). Registration and join invitations create users,
  not sessions. Password reset ends all sessions and creates none, so after a reset the user logs in with the new password and, with MFA on,
  a code. Any new session-creating path must go through the same MFA decision.
- Security note: the reset link and the code both go to the mailbox, so whoever controls the mailbox can take over the account. Email MFA
  protects against stolen passwords, not a stolen mailbox; TOTP later closes that.
- Other Quantower-style or device logins (`/api/auth_auto/*`) are out of scope.

## 6. API contract

Property names are PascalCase like the rest of the API (`ConfigureJson` sets no naming policy). Errors are ProblemDetails from
`BaseAPIController.Fail`: `{ type, title, status, detail, code, traceId }`. Extra fields such as `RetryAfterSeconds` or
`ResendAvailableInSeconds` go in as ProblemDetails extensions next to `code`.

### 6.1 Changed: login

`POST /api/auth_cookie/portal_login`, `POST /api/auth/app_login`, `POST /api/auth/app_auto_login`

Request (additions): `PkceChallenge` string?, `TrustedDeviceToken` string? (app only).

Responses: 200 `LoginResponseData` as today; 202:

```json
{ "MfaRequired": true, "ChallengeId": "...", "Method": "email", "MaskedEmail": "k***@fleetistics.com",
  "ExpiresInSeconds": 600, "ResendAvailableInSeconds": 60 }
```

Other statuses unchanged, plus 400 (missing or bad `PkceChallenge`; old app builds get this plain 400), 429, 503 `mfa_send_failed`.

### 6.2 Verify

`POST /api/auth_cookie/mfa/verify` (cookie session) and `POST /api/auth/mfa/verify` (session in body). Anonymous, `mfa` rate limit.

Request: `{ "ChallengeId": "...", "Code": "123456", "Secret": "...", "RememberDevice": false }`
Success: 200 with the same body as login 200 (cookie variant also sets the refresh cookie and, if requested, `mf_td`; the app variant adds
`TrustedDeviceToken` to the body when requested).
Errors: 400 invalid format, 401 `mfa_invalid`, 429 (`RetryAfterSeconds`).

### 6.3 Resend

`POST /api/auth_cookie/mfa/resend`, `POST /api/auth/mfa/resend`. Anonymous, `mfa` rate limit.

Request: `{ "ChallengeId": "...", "Secret": "..." }`
200: `{ "ExpiresInSeconds": 600, "ResendAvailableInSeconds": 60 }`. Errors: 401 `mfa_invalid`, 429 (`ResendAvailableInSeconds`), 503.

### 6.4 Profile (authenticated, caller only)

| Endpoint | Request | Response |
|----------|---------|----------|
| `GET /api/users/me/mfa` | | `{ IsMfaEnabled, Method, MaskedEmail, IsEmailVerified }` |
| `POST /api/users/me/mfa/enable/start` | | `{ ChallengeId, MaskedEmail, ExpiresInSeconds }`; 409 if email not verified or already on; 429 |
| `POST /api/users/me/mfa/enable/confirm` | `{ ChallengeId, Code }` | 204; 401 `mfa_invalid`; 429 |
| `POST /api/users/me/mfa/disable/start` | | same as enable/start; 409 if already off |
| `POST /api/users/me/mfa/disable/confirm` | `{ ChallengeId, Code }` | 204; 401 `mfa_invalid`; 429 |
| `GET /api/users/me/trusted-devices` | | `[{ Id, Name, CreatedAt, LastUsedAt, ExpiresAt, IsCurrent }]`; `IsCurrent` = the current session has a `user_session_trusted_device` row pointing at it |
| `DELETE /api/users/me/trusted-devices/{id}` | | 204 / 404 |
| `DELETE /api/users/me/trusted-devices` | | 204 |

## 7. Client behaviour

Portal (`LoginPage` and the shared auth API in `client-side.Commons`) and app:

1. On login, generate `S`, send `PkceChallenge`. Keep `S` in memory only.
2. On 202, show the code screen: masked email, countdown, "Resend code" (disabled until `ResendAvailableInSeconds`), "Trust this device for 30 days" (unticked),
   "Back to login" (drops `S` and `ChallengeId`). The screen should say that a missing email can be resent.
3. Submit calls verify with `ChallengeId`, `Code`, `Secret = S`. On `mfa_invalid` show a generic message and clear the field. After a reload `S` is gone:
   the screen is lost and the user logs in again (by design).
4. App: store `TrustedDeviceToken` in secure storage and send it on every login; replace it with the rotated value in each response.
5. Profile: the email field is read-only while MFA is on (4.8).
6. Generated API types need regenerating after the server is done.

## 8. Tests

To be extended once the design is confirmed.

Unit tests (pure):
- Code generation: length, digits only, leading zeros kept.
- Hash and compare helpers; PKCE hash.
- Attempt and expiry decision function (a pure `Evaluate(challenge, now, config)`).

Integration tests (like `AuthFlowTests`), with a fake `IMfaCodeSender` capturing the code:
- Flagged user: login gives 202 and no cookie; verify with the right code, challenge id and secret gives 200 with a session; the same code a second time gives 401.
- Wrong secret, wrong challenge id or wrong code give the same 401 body.
- The sixth wrong code (`MaxAttempts` 5) invalidates; the right code afterwards also fails.
- Expired challenge fails (move `ExpiresAt` back).
- Resend: inside the cooldown gives 429; afterwards the old code fails and the new one works.
- A newer login invalidates the earlier challenge.
- Trusted device: ticked at verify; next login skips MFA and rotates; after password change it asks again; expired token asks again.
- Unflagged user and `app_auto_login` unchanged; refresh does not ask for a code.
- Send failure returns 503 and leaves no usable challenge.
- Concurrent verify with the right code: exactly one succeeds.

## 9. Rollout

1. Migration (`mfa_challenge`, `trusted_device`, `mfa_event`, `user_session_trusted_device`), applied by hand to the dev DB first.
   In the same change, the PATCH rules of 4.8 go in.
2. Server behind `Mfa:Enabled` (kill switch), no user flagged: behaviour identical to today.
3. Email template `mfa-code` added to the notifications service (all supported languages), code in `<secure>`.
4. Portal and app screens; regenerate client types.
5. Profile screen to enable or disable, and the trusted-device list.
6. Turn the flag on for staff accounts first. Until something sets `IsEmailVerified`, set both `IsEmailVerified` and `IsMfaEnabled` by hand in the DB.

## 10. Open items

- `IsEmailVerified` is never set to true by any flow today, so the profile cannot enable MFA until a verify-email flow exists (or the
  enable confirm is allowed to set it). Until then, the DB only.
- Users with `IsEmailVerified` false and `IsMfaEnabled` true (set by hand in the DB): proposal is to refuse login with a clear message rather than lock out silently.
- Splitting `LoginAsync` (postponed). Known effects of leaving it as it is: the GPS device step registers or reactivates the phone after the
  password, before the code; verify may then need to answer 409 `gps_device_belongs_to_another_user`; verify should re-check that the user
  is still Active and still flagged.
- Revocation triggers without an endpoint today: password change and a user status leaving active. Hook them when those endpoints are built.
- `CanPatchUserAsync` lets any member of a company patch any other member (other fields than `Email`). Pre-existing, outside MFA.
- Email the user when their failure limit is reached ("someone has your password"): suggested, not decided.
- Stricter alternative for decision 8: `app_auto_login` refuses users whose `UserSourceId` is not `AUTO_DeviceUID`.
- TOTP method, recovery codes and an admin reset are separate follow-up work (the `Method` column and `Purpose` values leave room).
