# Email MFA: implementation plan (server side)

Written 15 Dec 2026 as the starting point for the implementing session. The design is `mfa-email-plan.md` in this folder (the
"spec"). It was reviewed against the code and agreed with the user; do not re-open decisions in it. When this plan and the spec
disagree, the spec wins; say so to the user.

Scope: the server only (`server-side-base-api-server`). The portal and app screens (spec 7) are later, separate work.

## 0. Before writing code

Read, in this order:

1. `mfa-email-plan.md` (the whole spec).
2. `ai-rules/README.md`, then `ai-rules/db-structure.md` (sections 0, 1, 4-8, 12, 14, 17, 18) and
   `ai-rules/controllers-business-logic.md` (sections 0, 3-7). They are the house rules for new code.
3. `api-server/Controllers/Auth/Services/AuthService.cs` (LoginAsync, ResetPasswordAsync), `AuthController.cs`, `TokenService.cs`.
4. `api-server/Controllers/Users/Services/UserService.cs` (`CanPatchUserAsync`, `PatchUserAsync`) and `Dto/UserPatchDto.cs`.
5. `api-server/Controllers/Test/EmailTestController.cs` (how a templated email is queued) and
   `api-server/Services/Notifications/ResetPasswordData.cs` (a template data class).
6. `tests/api-server.IntegrationTests/ApiFixture.cs` and `AuthFlowTests.cs` (test patterns, fake sender, rate-limit overrides).

### 0.1 Ground rules for this work

- **No commits, pushes, branch switches, stash or reset** unless the user asks. Exploratory commands must not change git state.
- **Never `dotnet run` the api-server against `local_configs`**: it points at a real remote database and holds a real JWT key.
  Integration tests are the way to run code (Testcontainers PostgreSQL; Docker must be running).
- **Migrations: build Release only.** A Debug build of `api-server` runs `Update-PendingMigrations.ps1`, which generates a
  migration on its own whenever the model changed. Use
  `dotnet build -c Release` and `dotnet ef migrations add <Name> --project main-database --startup-project main-database --no-build --configuration Release`.
  Review the generated file and complete `Down` by hand. Do not apply anything to a real database unless the user says so.
- **Line endings:** existing C# files are CRLF (e.g. `AuthService.cs`, `UserService.cs`); keep them CRLF when editing. Newer area
  files are LF; new files may be LF like their neighbours. Do not use `sed -i` on existing files.
- **Secrets never reach a log:** the code, the challenge id, `S`, trusted-device tokens. Log user ids and challenge-hash prefixes at most.
- **Report honestly:** say what was built, what was tested (with the test output), and what was not.

### 0.2 Permission step (required by the repo rules, do this first)

The repo rules (`ai-rules` README, db-structure 0, controllers 0) require explicit user approval before changing existing code, and
each approved change goes in its own step. The user agreed to the design, but ask once, listing these, and wait for a yes:

| # | Existing file | Change |
|---|---------------|--------|
| E1 | `Controllers/Auth/Dto/LoginRequestData.cs` | Add optional `PkceChallenge`, `TrustedDeviceToken`. Backward compatible. |
| E2 | `Controllers/Auth/Services/AuthService.cs` | `LoginStatus.MfaRequired`; MFA decision after the password check (spec 4.2); move the session-creation part of `LoginAsync` (from `var now = DateTime.UtcNow;` to the end) unchanged into a method the verify service can call; `ResetPasswordAsync` revokes trusted devices. |
| E3 | `Controllers/Auth/AuthController.cs` | 202/400/503 handling and `ProducesResponseType` on `portal_login`, `app_login`, `app_auto_login`; read/write the `mf_td` cookie (portal) or the token in the body (app). |
| E4 | `Controllers/Users/Services/UserService.cs`, `Dto/UserPatchDto.cs` | PATCH rules of spec 4.8: `IsMfaEnabled` kept in the DTO but cannot be changed (409 `mfa_use_profile_flow` for a different value); `Email` only by the user themself, 409 `mfa_email_locked` while MFA is on, `IsEmailVerified = false` when it changes. Note: the portal's admin `EditUserDialog` sends `IsMfaEnabled`; equal values keep working. |
| E5 | `Program.cs` | New per-IP rate-limit policy `mfa` (`RateLimiting:Mfa:PermitLimit`, default 10/min), with the existing `AddPerIpPolicy` helper. |
| E6 | `core/DiHelper.cs` | Registrations and `Configure<MfaOptions>(configuration.GetSection("Mfa"))` (allowed by the rules without a separate step, listed for completeness). |
| E7 | `tests/.../ApiFixture.cs` | Fake `IMfaCodeSender` that captures codes; `RateLimiting:Mfa:PermitLimit` override like the others. |

No existing DB model class changes: `UserSession` is in the shared `server-side-commons/exs.modelCommons`, so the session-to-device link is
the new table `user_session_trusted_device` (spec 2.4). `User.IsMfaEnabled` and `User.IsEmailVerified` already exist.

If the user refuses an item, stop and ask how to proceed; do not work around it.

## 1. The new area: `Mfa`

New code goes in the `migration` folders (ai-rules README):

| Folder | Content |
|--------|---------|
| `db-model/migration/Mfa/` | `MfaChallenge`, `TrustedDevice`, `MfaEvent`, `UserSessionTrustedDevice` |
| `db-model/migration/Mfa/refs/` | `MfaPurpose` (1 Login, 2 EnableMfa, 3 DisableMfa), `MfaMethod` (1 Email), `MfaEventType` (spec 2.5 list), following db-structure 6 |
| `main-database/DatabaseContext/migration/MainDatabaseContext.Mfa.cs` | Mapping: table names, `bytea` hash columns (`byte[]`), PKs, indexes (spec 2.2-2.5, including the filtered index on `mfa_challenge`), FKs (`user_session_trusted_device` cascades when a `trusted_device` row is deleted) |
| `api-server/Controllers/migration/Mfa/` | `MfaAuthController` (anonymous verify/resend, cookie and body variants), `MyMfaController` (`/api/users/me/mfa/*`, `/api/users/me/trusted-devices*`) |
| `api-server/Controllers/migration/Mfa/Services/` | see step 3-5 |
| `api-server/Controllers/migration/Mfa/Dto/` | request/response DTOs of spec 6 |
| `main-database/custom-sql/insert-notification-template-mfa-code.sql` | the `mfa-code` template rows, modelled on `insert-notification-template-contact-message.sql` |

`LatestUpdate` on `mfa_challenge` and `trusted_device` is the EF concurrency token by default (the base context sets it). Do not turn it off
(spec 4.9 depends on it). Its trigger is generated automatically; do not write one.

## 2. Steps

Each step ends with `dotnet build -c Release` clean and the relevant tests passing. Tell the user briefly after each step.

### Step 1: permission (0.2)

### Step 2: model, mapping, migration

- Entities and refs as in section 1; DateTime values are UTC.
- One migration for the new area, e.g. `MfaCreate`. Review it: four tables, the indexes, no changes to existing tables.
- Ask the user before applying it to the dev DB (spec 9 step 1). Tests create the schema themselves.

### Step 3: pure helpers and options, with unit tests

- `MfaOptions` bound from `Mfa` (spec 3), with TimeSpan helpers in the style of `AuthOptions`.
- `MfaCrypto` (static, pure): code generation (uniform digits, leading zeros), challenge id + hash, `CodeHash` (HMAC with the key derived
  as in spec 3, like `TokenService._refreshKey`), PKCE hash check, constant-time compares, trusted-device token + hash, masked email.
- `MfaRules.Evaluate(challenge, now, options)` (pure): expired / consumed / invalidated / locked decisions.
- Unit tests for all of them (spec 8, "Unit tests").

### Step 4: email sending

- `IMfaCodeSender` + implementation that queues the email through `INotificationSender.CreateEmailFromTemplateAsync` (see
  `EmailTestController.SendResetPassword`). It only adds to the context; the caller saves (the challenge, the outbox row and the
  `CodeSent` event go in one `SaveAsync`, spec 4.2 step 4).
- `MfaCodeData : ITemplateModel`, `TemplateKey => "mfa-code"`; properties: user name, code, minutes valid.
- The SQL template script: subject, text and HTML parts; the code wrapped in `<secure>...</secure>` everywhere it appears; wording per
  spec 4.5. At least the default language; ask the user which other languages to add.
- Queuing errors (`InvalidOperationException`, `TemplateNotFoundException`, `TemplateRenderException`, `ArgumentException`) become the
  503 `mfa_send_failed` path. No logging of the code anywhere, no logging fallback.

### Step 5: services

- `MfaEventLog`: adds events; counts per user and type in a window (`CodeSent` last 60 min, `CodeFailed` last 60 min and 24 h); gives
  the seconds until the oldest counted event leaves the window (for `RetryAfterSeconds`).
- `MfaChallengeService`: create a login challenge (spec 4.2 step 5), verify (4.3), resend (4.4), start/confirm for enable and disable
  (4.6). Follow the step order in the spec exactly; in particular, save `Attempts + 1` before comparing anything, catch
  `DbUpdateConcurrencyException` on every save of a challenge, and use one bulk `ExecuteUpdateAsync` to invalidate a user's open
  challenges (spec 4.9).
- `TrustedDeviceService`: match + rotate at login, create at verify, list (with `IsCurrent`), revoke one / all, link a session.
  Device name from `ClientSideInfo` (spec 2.3).
- Telemetry like `AuthService` (`Telemetry.Source.StartActivity("auth.mfa.verify")` etc.).

### Step 6: login and verify/resend endpoints (E1-E3, E5)

- `LoginAsync`: after the password check and the existing checks, apply spec 4.2 steps 3-5 for all three login endpoints (spec decision 8:
  `app_auto_login` included). The new `MfaRequired` status carries the 202 data.
- The extracted session-creation method is what verify calls with the `PendingLogin` data. Keep its behaviour identical for plain logins.
- `AuthController`: 202 / 400 / 503 answers through `Fail` and the new response DTO; `mf_td` cookie with the same options as the refresh
  cookie (`TokenService.BuildRefreshCookieOptions`) and path `/api/auth_cookie`.
- `MfaAuthController`: `POST /api/auth_cookie/mfa/verify|resend` and `POST /api/auth/mfa/verify|resend`, `[AllowAnonymous]`,
  `[EnableRateLimiting("mfa")]`, responses as spec 6.2 and 6.3 (the cookie variant sets the refresh cookie the way `AuthController` does).

### Step 7: profile endpoints, PATCH rules, revocation (E4)

- `MyMfaController`: spec 6.4, caller only (`UserId` from the token), `mfa` rate limit.
- Enable confirm also ends the user's other sessions (keep the current one: the session id is in the access token's `sid` claim).
- PATCH rules (E4) and trusted-device revocation in `ResetPasswordAsync` (E2).

### Step 8: cleanup service

- `MfaCleanupService : BackgroundService`, modelled on `Controllers/Log/ClientLogRetentionService.cs` (scoped work, interval, options),
  with the deletions of spec 2.6. Registered in `DiHelper`.

### Step 9: integration tests

- A test class (or two) in the `"api"` collection, as the README's golden path describes, with the fake sender from E7.
- Cover the list in spec 8 plus: `app_auto_login` with a flagged user gives 202; PATCH cannot change `IsMfaEnabled` and cannot change the
  email while MFA is on; enable/disable confirm with another user's challenge fails; per-user failure limit gives 429 with
  `RetryAfterSeconds`; a send-limit 429 does not invalidate the open challenge.
- Run the whole suite (`dotnet test`), not only the new tests, since login changed. Report the result with the output.

### Step 10: hand back

Tell the user: what was built, the migration name, test results, what is not done (client screens, applying the migration, extra template
languages, the open items in spec 10), and that nothing is committed. Offer a commit split that matches the repo rules: the new area, then
each approved existing-code change (E1-E7) separately.

## 3. Traps already known

- `IsMfaEnabled` and `IsEmailVerified` are `bool?`: compare with `== true`.
- JSON is PascalCase (no naming policy); errors are ProblemDetails from `Fail(status, code, detail)` with extra fields as extensions.
- The `login` rate limit is only 5/min per IP; verify and resend must use the new `mfa` policy, not `login`.
- `LoginAsync` mutates the user before the session is created (company reset for a finished single-mission company) and creates or
  reactivates the phone's `GpsDevice` row. Keep that behaviour where it is (spec 10 records it as a known effect); only move code, do not
  re-order it.
- `CapturingPasswordResetKeySender` in `ApiFixture` is the model for the fake MFA sender.
- `AuthService` comments explain why sessions use conditional updates; challenges deliberately use tracked saves instead (spec 4.9).
  Do not "fix" one to look like the other.
