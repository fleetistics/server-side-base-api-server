# Email MFA on login: specification

Status: design agreed in discussion, nothing built. Scope: second factor by a code sent to the user's email, for the portal and the
mobile app. Authenticator apps (TOTP) are a planned second method and are only prepared for here (the `Method` column).

## 1. Decisions taken

| # | Decision |
|---|----------|
| 1 | The flag is per user only: `user.NeedMfa`. No company policy yet. |
| 2 | The page generates a secret `S`, sends only `H = SHA-256(S)` when login starts, and sends `S` itself to verify (PKCE style). |
| 3 | The server issues the challenge id `C` (256 bits random). Only its hash is stored. |
| 4 | The first response of a flagged login carries no session: HTTP 202, never 200. |
| 5 | Portal and app use the same flow. They differ only in how the session and the trusted-device token are delivered (cookie vs body), as the existing login endpoints already do. |
| 6 | "Trust this device" is part of the first version. Default unticked, 30 days. |
| 7 | `app_auto_login` (device UID, no password) is NOT subject to MFA: there is no password step to follow with a second factor. |
| 8 | Refresh (`/refresh`) never triggers MFA: MFA happens once, when a session is created. |

## 2. Data model

All tables snake_case like the rest. Reference to hand-checked migrations: build Release only, `dotnet ef migrations add ... --no-build
--configuration Release` inside `main-database`, complete `Down` by hand. `Database:MigrateOnStartup` is false in dev, so apply with
`dotnet ef database update`.

### 2.1 `user` (new column)

| Column | Type | Notes |
|--------|------|-------|
| `NeedMfa` | boolean not null default false | Login asks for a code when true. |

### 2.2 `mfa_challenge`

One row per code sent. `Purpose` lets the same table serve login, enabling and disabling MFA.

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
| `Attempts` | smallint not null default 0 | Wrong codes so far. |
| `ResendCount` | smallint not null default 0 | |
| `CreatedAt` | timestamptz not null | |
| `LastSentAt` | timestamptz not null | For the resend cooldown. |
| `ExpiresAt` | timestamptz not null | `LastSentAt` + `Mfa:CodeLifetime`. |
| `ConsumedAt` | timestamptz null | Set on success. |
| `InvalidatedAt` | timestamptz null | Set on lockout or when a newer challenge replaces it. |
| `LatestUpdate` | timestamptz | Like the other tables (trigger). |

Indexes: PK; `(UserId, Purpose)` where `ConsumedAt is null and InvalidatedAt is null`. Cleanup job deletes rows older than 1 day.

### 2.3 `trusted_device`

| Column | Type | Notes |
|--------|------|-------|
| `Id` | int identity, PK | Shown in the profile list. |
| `UserId` | int, FK user, index | |
| `TokenHash` | bytea(32), unique | `SHA-256(token)`. Token is 256 bits random, shown to the client once, rotated on each use. |
| `Name` | text | From the user agent, e.g. "Chrome on Windows". |
| `UserSessionSourceId` | smallint | Portal or app. |
| `CreatedAt`, `LastUsedAt`, `ExpiresAt` | timestamptz | `ExpiresAt` = last code entry + `Mfa:TrustedDeviceLifetime` (fixed, not sliding). |
| `RevokedAt` | timestamptz null | |

### 2.4 Audit

Reuse the existing audit/log mechanism if there is one. Otherwise a small `mfa_event` table: `Id, UserId null, Type, ChallengeIdHash null,
Ip, CreatedAt`. Types: ChallengeIssued, CodeSent, SendFailed, CodeFailed, Locked, Resent, Succeeded, DeviceTrusted, DeviceRevoked,
MfaEnabled, MfaDisabled.

## 3. Configuration (`Mfa:*`)

| Key | Default |
|-----|---------|
| `Mfa:Enabled` | true. If false, the flag is ignored (kill switch). |
| `Mfa:CodeLength` | 6 |
| `Mfa:CodeLifetime` | 10 min |
| `Mfa:MaxAttempts` | 5 per challenge |
| `Mfa:ResendCooldown` | 60 s |
| `Mfa:MaxSendsPerHour` | 5 per user |
| `Mfa:MaxFailuresPerHour` | 10 per user, then verify answers 429 for 15 min |
| `Mfa:TrustedDeviceLifetime` | 30 days |
| `Mfa:KeySecret` | Derived from `Jwt:SigningKey` with `HMAC(SigningKey, "mfa-code-v1")` unless set (same approach as the refresh key). |

## 4. Algorithms

### 4.1 Code, hashes, comparisons

- Code: uniform random decimal string of `CodeLength` digits from `RandomNumberGenerator`, leading zeros kept.
- `C`: 32 random bytes, base64url. `ChallengeIdHash = SHA-256(bytes of C)`.
- `CodeHash = HMAC-SHA256(mfaKey, ChallengeIdHash || UTF8(code))`.
- PKCE: client `S` = 32 random bytes base64url (kept in memory only). `H = base64url(SHA-256(ASCII(S)))`. Server stores the decoded 32 bytes.
- Every comparison uses `CryptographicOperations.FixedTimeEquals`.

### 4.2 Login (portal_login and app_login)

1. Existing validation, `login` rate limit and `LoginThrottle` run first. Request gains `PkceChallenge` (string, 43 chars base64url, required when
   the user ends up needing MFA) and, for the app, `TrustedDeviceToken` (string, optional). The portal reads the trusted-device cookie instead.
2. Credentials are verified, and the existing checks that run after the password (user status, `GpsDeviceFromAnotherUser`) run as today.
   Wrong password: unchanged 401. Nothing about MFA leaks before this point.
3. `Mfa:Enabled` false or `user.NeedMfa` false: create the session as today.
4. A trusted-device token is present, matches a row of this user with `RevokedAt` null and `ExpiresAt` in the future: rotate the token (new
   token, same row, `LastUsedAt` now), create the session as today and return the new token (cookie or body).
5. Otherwise:
   1. If `PkceChallenge` is missing or malformed: 400.
   2. Invalidate this user's open Login challenges.
   3. Resend limits: more than `MaxSendsPerHour` challenges in the last hour: 429 (same body as throttle).
   4. Insert the `mfa_challenge` row (Purpose 1, `PendingLogin` filled).
   5. Send the email (4.5). On failure: delete the row, audit `SendFailed`, return 503 `{ code: "mfa_send_failed" }`.
   6. Return HTTP 202 with `MfaChallengeResponseData` (6.1). No tokens, no cookies.

`app_auto_login` skips steps 3 to 5.

### 4.3 Verify (mfa/verify)

1. Rate limit with the `login` policy (same IP bucket).
2. Look up by `SHA-256(ChallengeId)`. Missing, wrong purpose, expired, consumed or invalidated: 401 `{ code: "mfa_invalid" }`. Every failure below uses the
   same body, so nothing says which check failed.
3. Per-user failure budget (`MaxFailuresPerHour`) exceeded: 429.
4. Atomically count the attempt: `UPDATE ... SET Attempts = Attempts + 1 WHERE hash = @h AND ConsumedAt IS NULL AND InvalidatedAt IS NULL AND
   ExpiresAt > now() RETURNING Attempts`. No row: step 2's error. If `Attempts > MaxAttempts`: set `InvalidatedAt`, audit `Locked`, same error.
5. Compare `SHA-256(S)` with `PkceHash`, then the code with `CodeHash`. Either differs: audit `CodeFailed`, same error.
6. Consume exactly once: `UPDATE ... SET ConsumedAt = now() WHERE hash = @h AND ConsumedAt IS NULL`. Zero rows updated means a concurrent request won: same error.
7. Invalidate the user's other open challenges.
8. If `RememberDevice`: create a `trusted_device` row and return the token (cookie or body).
9. Create the session from `PendingLogin` with the same code path as a plain login and return the normal login response (same shape as 200 from login).

### 4.4 Resend

1. Same lookup and checks as verify steps 1 to 2, plus the PKCE secret check (`S` must match, constant time).
2. `now - LastSentAt < ResendCooldown`: 429 with `ResendAvailableInSeconds`.
3. `ResendCount` at or above `MaxSendsPerHour` (or the user's hourly total reached): 429.
4. New code and `CodeHash`, `Attempts = 0`, `ResendCount + 1`, `LastSentAt = now`, `ExpiresAt` extended. The old code stops working. Send the email, same failure handling.
5. Return 200 with `ResendAvailableInSeconds` and `ExpiresInSeconds`. The challenge id does not change.

### 4.5 Email

New `IMfaCodeSender` next to `IPasswordResetKeySender`, through the notifications pipeline, template key `mfa-code` (per language, like the other
templates). Variables: user name, code, minutes of validity. The text must say not to share the code and what to do if the user did not try to log in. Never
log the code.

### 4.6 Enabling and disabling MFA (profile, authenticated)

- Enable requires `IsEmailVerified == true`. `POST /enable/start` sends a Purpose 2 code to the user's email. `POST /enable/confirm` verifies it and sets
  `NeedMfa = true`. This proves the address works before it becomes the only way in.
- Disable: the same two steps with Purpose 3. On success set `NeedMfa = false`.
- Both enable and disable revoke all of the user's trusted devices. They use the same verify rules (attempts, hashing, expiry) but no PKCE, since the
  caller is already authenticated.

### 4.7 Trusted devices: revocation

Set `RevokedAt` for all rows of the user on: password change, password reset, MFA enable or disable, user status leaving active, and
`DELETE /api/users/me/trusted-devices`. A single row on `DELETE /api/users/me/trusted-devices/{id}`.

## 5. Where it plugs in

- `AuthController.LoginCommon` / `AuthService.LoginAsync`: split into "verify credentials" and "create session" so verify can call the second half.
  The three-state result of `LoginAsync` gains `MfaRequired` (carrying the challenge data).
- `portal_login`: ProducesResponseType adds 202 and 503.
- The cookie variant sets the trusted-device cookie `mf_td` (httpOnly, Secure like the refresh cookie, SameSite as the refresh cookie, path `/api/auth_cookie`).
- Registration auto-login, join-invitation flows and password reset: check each place that creates a user session. Reset-by-email stays a documented
  MFA bypass, since possession of the mailbox is the factor. Any new session-creating path must call the same "create session" half.
- Other Quantower-style or device logins (`/api/auth_auto/*`) are out of scope.

## 6. API contract

All JSON, camelCase as the rest of the API. Errors are `{ code, message }`.

### 6.1 Changed: login

`POST /api/auth_cookie/portal_login`, `POST /api/auth/app_login`

Request (additions): `PkceChallenge` string?, `TrustedDeviceToken` string? (app only).

Responses: 200 `LoginResponseData` as today; 202:

```json
{ "MfaRequired": true, "ChallengeId": "...", "Method": "email", "MaskedEmail": "k***@fleetistics.com",
  "ExpiresInSeconds": 600, "ResendAvailableInSeconds": 60 }
```

Other statuses unchanged, plus 400 (bad `PkceChallenge`), 429, 503 `mfa_send_failed`.

### 6.2 Verify

`POST /api/auth_cookie/mfa/verify` (cookie session) and `POST /api/auth/mfa/verify` (session in body). Anonymous, `login` rate limit.

Request: `{ "ChallengeId": "...", "Code": "123456", "Secret": "...", "RememberDevice": false }`
Success: 200 with the same body as login 200 (cookie variant also sets the refresh cookie and, if requested, `mf_td`; the app variant adds
`TrustedDeviceToken` to the body when requested).
Errors: 400 invalid format, 401 `mfa_invalid`, 429.

### 6.3 Resend

`POST /api/auth_cookie/mfa/resend`, `POST /api/auth/mfa/resend`. Anonymous, `login` rate limit.

Request: `{ "ChallengeId": "...", "Secret": "..." }`
200: `{ "ExpiresInSeconds": 600, "ResendAvailableInSeconds": 60 }`. Errors: 401 `mfa_invalid`, 429 (`ResendAvailableInSeconds` in the body), 503.

### 6.4 Profile (authenticated)

| Endpoint | Request | Response |
|----------|---------|----------|
| `GET /api/users/me/mfa` | | `{ NeedMfa, Method, MaskedEmail, EmailVerified }` |
| `POST /api/users/me/mfa/enable/start` | | `{ ChallengeId, MaskedEmail, ExpiresInSeconds }`; 409 if email not verified or already on |
| `POST /api/users/me/mfa/enable/confirm` | `{ ChallengeId, Code }` | 204; 401 `mfa_invalid` |
| `POST /api/users/me/mfa/disable/start` | | same as enable/start |
| `POST /api/users/me/mfa/disable/confirm` | `{ ChallengeId, Code }` | 204; 401 `mfa_invalid` |
| `GET /api/users/me/trusted-devices` | | `[{ Id, Name, CreatedAt, LastUsedAt, ExpiresAt, IsCurrent }]` |
| `DELETE /api/users/me/trusted-devices/{id}` | | 204 / 404 |
| `DELETE /api/users/me/trusted-devices` | | 204 |

## 7. Client behaviour

Portal (`LoginPage` and the shared auth API in `client-side.Commons`) and app:

1. On login, generate `S`, send `PkceChallenge`. Keep `S` in memory only.
2. On 202, show the code screen: masked email, countdown, "Resend code" (disabled until `ResendAvailableInSeconds`), "Trust this device for 30 days" (unticked),
   "Back to login" (drops `S` and `ChallengeId`).
3. Submit calls verify with `ChallengeId`, `Code`, `Secret = S`. On `mfa_invalid` show a generic message and clear the field. After a reload `S` is gone:
   the screen is lost and the user logs in again (by design).
4. App: store `TrustedDeviceToken` in secure storage and send it on every login; replace it with the rotated value in each response.
5. Generated API types need regenerating after the server is done.

## 8. Tests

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

1. Migration (column, two tables), applied by hand to the dev DB first.
2. Server behind `Mfa:Enabled` (kill switch), no user flagged: behaviour identical to today.
3. Email template `mfa-code` added to the notifications service (all supported languages).
4. Portal and app screens; regenerate client types.
5. Profile screen to enable or disable, and the trusted-device list.
6. Turn the flag on for staff accounts first.

## 10. Open items

- Whether the existing audit mechanism can hold the MFA events or `mfa_event` is needed.
- Behaviour for users with `IsEmailVerified` false and `NeedMfa` true (set by hand in the DB): proposal is to refuse login with a clear message rather than lock out silently.
- TOTP method, recovery codes and an admin reset are separate follow-up work (the `Method` column and `Purpose` values leave room).
