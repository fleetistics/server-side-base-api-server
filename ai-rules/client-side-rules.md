# Client-side rules: API calls and error handling

These rules apply to every page and component of **both apps** that send API requests, use API responses or show
API errors: `client-side-base-portal` (web, React) and `blt-client-side-app` (React Native). Both apps include the
same `client-side.Commons` submodule (`client-side-react-commons`), so requests, error reading and the display
helpers are one shared code; only the look of a toast or alert differs per app (each app's `GlobalToast` /
`GlobalAlert` implementation). A change to `client-side.Commons` is made once, committed in the submodule, and
pulled into both apps.

The server half of the same contract is in `server-side-base-api-server/ai-rules/controllers-business-logic.md` §7.
A copy of this file is kept in the `ai-rules` folder of all three repos; keep them identical.

## 0. Where new code goes (portal migration)

New work is grouped by **areas**.  Each `migration` folder below has an `areas/<area>/`
subfolder for code of one area and a `common/` subfolder for code that several areas use.

| What | Where (paths under `client-side-base-portal/src/`) |
|---|---|
| Pages | `pages/migration/<area>/<page-name>.tsx` |
| Components used by one area (including the parts of a single page) | `pages-components/migration/areas/<area>/` |
| Components used by several pages of different areas | `pages-components/migration/common/` |
| Non-UI logic used only by the portal (services, helpers, state) | `portal.Commons/migration/areas/<area>/`, or `common/` |
| Non-UI logic both apps need | `client-side.Commons/migration/areas/<area>/`, or `common/` |
| Data layer: endpoints and their hooks (RTK Query) | `client-side.Commons/dataLayer/api/migration/<area>/<resource>Api.ts` (§1, §2) |
| Generated DTOs | `client-side.Commons/dataLayer/open-api/models/` (§2.3) |
| App types built on the DTOs (extra fields or logic, like `dataLayer/model/user/edit-user.ts`) | `client-side.Commons/dataLayer/model/<area>/` |
| Global styling: theme tokens, global classes, Tailwind variants | `styles/globals.css` |

1. **Pages and routes.** The router makes one route per file in `src/pages`, and the URL is the file path
   (`src/lib/page-ids.ts`, `pageIdOf`). The route of a migrated page must be `<area>/<page-name>`. Today `pageIdOf`
   keeps the folder path, so `pages/migration/<area>/<page-name>.tsx` would open at `/migration/<area>/<page-name>`;
   the `migration/` prefix must be dropped there before the first migrated page is added. The same path is the page
   id that Portal Admin > Pages sends to the server registry and that menu items point to.
2. **Data layer.** All API calls go through Redux Toolkit / RTK Query, and all data-layer code lives in
   `client-side.Commons/dataLayer`: the endpoints and their generated hooks in `api/`, the app types in `model/`.
   Pages and components use the hooks; they do not contain request logic.
3. **DTOs are generated, never written by hand.** Request and response types come only from the server's OpenAPI
   document: `pnpm generate:api:codegen` (portal: `scripts/generate-api-codegen.cjs`; BLT runs the copy in
   `client-side.Commons/scripts/generate-api-codegen.js`). Import them from `dataLayer/open-api/models` (or the
   `dataLayer/open-api` index). Only the models are generated; there are no generated services.
4. **Components.** Make a component when it is reused, or when it is a real unit of a page (a dialog, a list row, a
   panel). Do not make a component of a few lines only to give a name to a small section that is used once. Build on
   the existing UI kit (`components/fromDesign/ui`, shadcn) and form fields (`components/form`) instead of writing new
   base controls.
5. **Styling.** Components are styled with Tailwind classes that use the theme tokens of `styles/globals.css`. Shared
   styling (a new token, a global class or variant) goes into `styles/globals.css`; do not add CSS files next to
   components or inline `style={{...}}` objects.
6. **Existing endpoints.** An endpoint that existed when the migration started can be reused as it is. If it needs a
   change, do not make it: explain what has to change, why, and which existing pages and code it affects, and wait for
   the decision.

## 1. Where API code lives

| What | Where |
|---|---|
| Base query, auth token, 401 refresh, retries, trace header (shared; new work does not change it, §4) | `src/client-side.Commons/dataLayer/core/apiSlice.ts` |
| Reading errors (the only place that looks inside an error) | `src/client-side.Commons/dataLayer/core/apiError.ts` |
| Endpoints that existed before the migration, one file per server controller / resource | `src/client-side.Commons/dataLayer/api/<area>/<resource>Api.ts` |
| New endpoints | `src/client-side.Commons/dataLayer/api/migration/<area>/<resource>Api.ts` |
| Generated request and response types (do not edit) | `src/client-side.Commons/dataLayer/open-api/models/*` (`pnpm generate:api:codegen`) |
| Narrowed app types built on the generated ones | `src/client-side.Commons/dataLayer/model/<area>/*` (`Concrete<>` / `NonNull<>` from `core/apiTypes.ts`) |
| Showing errors to the user (shared) | `ShowApiError` / `ShowApiErrorAlert` (`client-side.Commons/lib/show-api-error.ts`), `ParseFormException` (`client-side.Commons/helpers/form-helper.ts`) |
| How a toast / alert looks (per app) | portal: `client-side.Impl/lib/global-toast-impl.ts` (sonner), `global-alert-impl.ts` with `global-alert-host.tsx`, `<FormError>` (`components/form/form-error.tsx`); BLT: `app.Commons/lib/global-toast-impl.ts`, `global-alert-impl.ts` |


## 2. Defining endpoints

1. Every call goes through RTK Query: `apiSlice.injectEndpoints({ endpoints: (builder) => ({ ... }) })` in the
   area's `*Api.ts` file. Pages use the generated hooks (`useGetXQuery`, `useXMutation`). Never call `fetch` or axios
   directly from a page or component. The existing exceptions
   (`missionContextService`, the media uploader / outbox) keep their own handling and are not a pattern for new code.
2. URL: `APP_CONFIG.BASE_API_URL + '<path>'` (or a constant in `APP_URLS`), matching the server route exactly.
3. Types: request and response types come from `dataLayer/open-api/models`. After a server DTO changes, run
   `pnpm generate:api:codegen` and fix the type errors. Do not hand-write a type that the generator produces.
   Narrow fields the server always sends with `Concrete<T, K>`.
4. Each `*Api.ts` file starts with a comment naming the server controller and route, and listing its **error
   statuses and error codes** (`rolesApi.ts` lists the statuses and their reasons; add the `code` values). Each endpoint comment says what success returns (`200` DTO,
   `201` DTO, `204` nothing).
5. Cache: every query has `providesTags` and every mutation `invalidatesTags`. New tag types must be added to
   `tagTypes` in `apiSlice.ts` (`injectEndpoints` cannot add them).
6. A `204` endpoint is typed `void`. A `404` that is a normal answer ("no active alert") is turned into `null`
   inside the endpoint with `queryFn` (see `myUserEmergencyAlertApi.ts`), not in every page.

## 3. Sending requests

1. Bodies are JSON with the server's PascalCase property names, exactly as in the generated DTO.
2. Trim text inputs. Leave out optional fields that are empty instead of sending `""` (see `register.tsx`). Send
   `null` only where the server documents that `null` means something (`[MeaningfulNull]` fields, "clear this").
3. PATCH sends only the changed fields (`BuildFormPatchValue` from `form-helper.ts`).
4. Respect the server's length limits in the form too (`maxLength` on inputs) so most 400s never happen. The
   server is still the authority.
5. **Retries.** `apiSlice` retries network errors and 5xx twice **for every method**. So a POST that creates
   something can reach the server twice:
   - If the server endpoint is `[Idempotent]`, send an `Idempotency-Key` header with a GUID made **once per user
     action** (when the dialog opens or the button is first clicked) and reused for every retry of that action.
   - Otherwise, write in the endpoint comment what a repeated request answers (for example `rolesApi.createRole`:
     the retry gets 409 "name taken", and the list refresh shows the role).
6. Never put personal data or secrets in the URL or query string. They belong in the body.

## 4. Authentication: not part of new code

Sign-in, tokens and session handling are finished and shared. New pages, screens and business logic never change
them or depend on them.

- Never handle 401 in a page and never show it as an error: the shared API layer deals with it.
- Never read, store or pass the access token yourself. Call the API only through the `client-side.Commons`
  endpoints.
- New work does not change the auth part. If a change to it seems needed, stop and ask first.

## 5. The error contract (what the server sends)

The server answers every error with RFC 7807 ProblemDetails:

```json
{
  "status": 409,
  "title": "Name taken",
  "detail": "Another role this company can use already has that name.",
  "code": "NameTaken",
  "errors": { "Name": ["Another role already has that name."] },
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736"
}
```

| Field | Client meaning |
|---|---|
| `status` | which kind of display (§7) |
| `detail` | the sentence shown to the user |
| `title` | fallback message when there is no `detail` |
| `code` | stable reason key: the **only** thing to branch on besides `status`. Always present: an endpoint without its own code sends the generic one of its status (`NotFound`, `ValidationFailed`, `TooManyRequests`, `ServerError`...) |
| `errors` | messages per form field, keyed by the server DTO property name (PascalCase) |
| `traceId` | shown as "Support code" on 5xx |

| Status | Meaning for the UI |
|---|---|
| 400 | fix the input: field messages if `errors` is present, otherwise one form message |
| 401 | never reaches a page (§4) |
| 403 | the user may not do this: show `detail` |
| 404 | the thing is gone or not visible: show a "not found" state for a page load, a toast for an action |
| 409 | something must change first or the data is stale: show `detail`, field messages if `errors` is present, reload the data when `code` ends in `Changed` |
| 422 | the content can't work (a template that doesn't render): show next to the editor |
| 429 | too many attempts: show `detail` and don't retry automatically |
| 5xx | the server failed (already retried): show a generic message plus "Support code" |
| `FETCH_ERROR` / `TIMEOUT_ERROR` / `PARSING_ERROR` | no usable answer: `getErrorMessage` already describes these |

Since the server-side error contract change, every error of `server-side-base-api-server` is a ProblemDetails with a
`code` (an endpoint without its own code gets the generic one of its status: `NotFound`, `ValidationFailed`,
`TooManyRequests`, `ServerError`...). `getErrorMessage` still reads the old `{ message }` shape, for servers and
app builds that send it; pages don't need to care.

## 6. Reading errors: only through `apiError.ts`

Never read `error.data`, `error.status` or `error.error` directly in a page, component or hook. Use:

| Helper | Returns |
|---|---|
| `getErrorDisplayMessage(error, fallback)` | **the text to show**: `getErrorMessage`, plus "Support code: <traceId>" on 5xx. Use it for every message shown to the user. |
| `getErrorMessage(error, fallback)` | the bare message: `message` (old shape) → `detail` → first `errors` entry → `title` → readable text for network, timeout and parse failures → 502/503/504 text → `fallback` |
| `getFieldErrors(error)` | `{ Field: string[] }` from `errors` (empty if none) |
| `getErrorStatus(error)` | HTTP status number, or `undefined` for no-response failures |
| `getErrorCode(error)` | the `code`, or `undefined` |
| `getErrorCategory(error)` | `401` / `'FETCH_ERROR'` / `'SERVER_ERROR'` (any 5xx) / `'OTHER_ERROR'` |
| `getErrorTraceId(error)` | the `traceId` |

**Branching rules:**
1. Branch on `getErrorCode(e)` first (`code === 'NameTaken'`), then on `getErrorStatus(e)` (404, 409, 422, 429).
   Never branch on message text, and never guess a reason from the shape (for example "400 with no field errors means
   the key is bad"). Ask the server for a code instead.
2. Every code a page branches on is listed in the `*Api.ts` header comment (§2.4).
3. Anything the page does not branch on falls through to the standard display (§7).

## 7. Showing errors to the user

Pick the display by where the action started. The helpers are shared; each app shows them its own way.

| Situation | Display | How (both apps) |
|---|---|---|
| **Form submit** (dialog or page form) | each field error next to its field; everything else as one message on the form | `ParseFormException(setError, error, "Could not save the <thing> — please try again", fields)`; portal shows the rest with `<FormError>` |
| **Action without a form** (row action, menu, toggle, delete, drag, map button) | toast | `ShowApiError(error, "Couldn't <action>")` |
| **Failure the user must notice** (BLT: create / start / save a team, SOS, a failed load that leaves the screen empty) | alert with a title, optional Retry / on-close navigation | `ShowApiErrorAlert(error, "<What failed>", "<fallback sentence>", retry?, close?)` |
| **Loading a page or panel** (query) | 404 → "not found" state; other errors → inline error with a retry button | `getErrorStatus(query.error) === 404`, `getErrorDisplayMessage(query.error, "Couldn't load <thing>")`, `query.refetch` |
| **Specific reason the page handles** (`code`, 409 `...Changed`, 422, 429) | where it makes sense: next to the editor (422), a reload plus toast (409 `...Changed`), the form message (429) | branch first, then the standard display for the rest |
| **5xx** | the message plus "Support code: <traceId>" | automatic in `getErrorDisplayMessage`, `ShowApiError`, `ShowApiErrorAlert`, `ParseFormException` |
| **Background work** (outbox, polling, uploads) | no toast per failure; the feature's own status display | `outbox.ts` classification |

Rules:
1. **One helper per display.** Show API errors only with `ShowApiError`, `ShowApiErrorAlert`, `ParseFormException` or
   `getErrorDisplayMessage` (inline text). Never `toast.error(...)` from `sonner` (portal) or `Alert.alert('Error', ...)`
   (BLT) for an API error, and never a `catch {}` that drops the error and shows a fixed text: the server's `detail`
   (a 403 or 409 reason) would never reach the user.
2. **Fallback text** is always passed, in the user's words, and names the action: "Couldn't delete the role",
   "Failed to send the emergency alert. Please try again." Never "Error", "Request failed" or "Unknown error". It is
   shown only when the server sent no message.
3. **Never show** raw status codes, `code` values, field keys, JSON or prefixes like `Error: ...` / `Error creating
   alert: ...` around the server's text. The server's `detail` is already a full sentence for users.
4. **Show an error once.** Not a toast and a field message for the same failure.
5. **Forms place field errors on fields.** Pass `fields` to `ParseFormException`: a list of form fields named like the
   server DTO properties, or a server-name → form-field map. Each `getFieldErrors(error)[field][0]` goes on its field;
   when none could be placed the whole error is one form message (`root.server`). Calls without `fields` show one
   form message.
6. A failed submit keeps the form open with the user's input. Only success closes it.
7. Show success with `GlobalToast.ShowSuccess`, naming what changed ("Role \"Drivers\" created").
8. Do not log full error objects with personal data. `apiSlice` already logs the status and URL of every request.

## 8. Checklist: new API-backed page, screen or dialog (either app)

- [ ] Files in the area folders of §0; page route `<area>/<page-name>`
- [ ] Endpoints in `client-side.Commons/dataLayer/api/migration/<area>/<resource>Api.ts` via `apiSlice.injectEndpoints`, types from `open-api/models` (generated, never hand-written)
- [ ] Existing endpoints reused as they are; any change to one proposed first (§0.6)
- [ ] File header lists the controller, route, statuses and error codes; tags declared and used
- [ ] No direct `fetch` / `error.data` in pages; errors read only through `apiError.ts`
- [ ] Idempotent creates send one `Idempotency-Key` per user action; other POSTs document what a repeat answers
- [ ] Form submits: `ParseFormException` with `fields`
- [ ] Actions without a form: `ShowApiError(e, "Couldn't <action>")`; must-notice failures: `ShowApiErrorAlert`
- [ ] No `toast.error` / `Alert.alert('Error', ...)` / `catch {}` with a fixed text for API errors
- [ ] Page loads: "not found" state for 404, inline `getErrorDisplayMessage` with retry otherwise
- [ ] Branching only on `code` / `status`, never on text
- [ ] No 401 handling, no token use and no change to the auth part (§4)
