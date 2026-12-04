# Controller and business logic rules

These rules apply to new API endpoints, services and DTOs in `api-server`. The reference implementation is
`api-server/Controllers/Users/UserController.cs`, together with `Controllers/Users/Services/UserService.cs` and
`Controllers/Users/Dto/*`.

The areas are the ones defined in the DB structure stage (see `db-structure.md`).

## 0. Existing code: change only with special permission

**Existing code** means every controller, service, DTO and helper that already exists outside the new `migration`
folders:

- `api-server/Controllers/<ExistingArea>/**` (controllers, `Services/`, `Dto/`), for example `UserController`,
  `UserService`, `UserDto`, `CheckSessionRequestData`
- `api-server/BusinessLogic/**` outside `BusinessLogic/migration/`, and `api-server/Services/**`
- the shared infrastructure: `api-server/core/**` (except adding the new service registrations to `DiHelper.cs`),
  `Controllers/Base/*`, `Idempotency/*`, `Program.cs`
- the shared external projects `../server-side-commons/**` (`exs.commons`, `exs.webCommons`, ...) and
  `../server-side-notifications/**`

These can be updated (a new method on an existing service interface, a new field on an existing DTO, a changed route
or response, a new base-controller helper, ...), but **only with explicit permission from the user**, and only as a
**separate step**:

1. **Stop first.** When the new area seems to need a change to existing code, stop before editing anything. Do not
   mix the change into the new-area work.
2. **Explain the proposed change** to the user and wait for approval:
   - **What:** the file and class, the exact member or behavior change, and any change to the public API contract
     (route, verb, request or response DTO fields, status codes, OpenAPI schema).
   - **Why:** which new-area feature needs it, and why it can't be done in the new area instead (its own service in
     `Controllers/migration/<Area>/Services/`, or a mixed-area service in `BusinessLogic/migration/<MixedArea>/` that calls the
     existing service through its interface without changing it).
   - **Impact:** existing clients (mobile and web apps that call the endpoint), other callers of the service, tests
     in `tests/api-server.IntegrationTests`, other solutions that use the shared `exs.*` projects, and whether the
     change is backward compatible.
3. **No approval:** build it inside the new area or a mixed area in `BusinessLogic/migration/<MixedArea>/` instead.
4. **Approved:** make the change as its own step, kept separate from the new-area code (its own commit):
   - Change only what was approved.
   - Keep it backward compatible: add new optional DTO fields and new methods or endpoints, and do not rename or
     remove existing ones or change existing routes, field types or status codes unless that exact change was
     approved.
   - Update or add the integration tests that cover the changed behavior.
   - If the code is in a shared `exs.*` project, say clearly that the commit touches a shared project.
5. **Note it** with a short comment at the changed place: what changed, and why.

The DB-side counterpart of this rule (existing entity classes and migrations) is in `db-structure.md` §0.

## 1. Folder layout

```
api-server/Controllers/migration/<AreaName>/
    <Entity>Controller.cs           // thin HTTP layer
    Services/<Entity>Service.cs     // I<Entity>Service + <Entity>Service
    Dto/<...>.cs                    // request / response data

api-server/BusinessLogic/migration/<MixedAreaName>/   // logic that spans more than one area
    <Name>Service.cs                // I<Name>Service + <Name>Service
    Dto/<...>.cs                    // request / response data of this mixed area
```

1. Controllers go to `api-server/Controllers/migration/<AreaName>/`.
2. Business logic of the controller goes to `.../<AreaName>/Services/`.
3. Request and response data go to `.../<AreaName>/Dto/`.
4. **Mixed areas.** Logic that works across **more than one** area gets its own *mixed area*: a new name, and its own
   folder `api-server/BusinessLogic/migration/<MixedAreaName>/`. All files of that mixed area go there: the services
   in the folder root, and the DTOs in `<MixedAreaName>/Dto/`. Do not put files directly in `BusinessLogic/migration/`.
   - **Naming:** PascalCase. Describe the shared purpose (`MissionAssignment`, `FleetDispatch`), or join the areas
     involved (`MissionsTeams`). It must not equal an existing area name, a mixed area name, or a db-model class name.
   - **One mixed area per purpose.** Before creating a new one, check whether an existing mixed area already covers
     the same combination and purpose. If one does, add to it.
   - **Dependencies:** a mixed-area service uses `IRepository` and the area services' interfaces. Area services and
     controllers may call it. It must never call an area controller, and mixed areas must not depend on each other
     in a cycle.
   - **Controllers:** a mixed area has no controller folder. Its endpoints live in the controller of the area that
     owns the resource the endpoint is about, and that controller calls the mixed-area service.
   - Register its services in `core/DiHelper.cs`, the same way as area services.

## 2. Namespaces

| What | Namespace |
|---|---|
| Controller, area service, area DTOs | `api_server.<AreaName>` (one namespace for the area, like `api_server.Users`) |
| Mixed-area services and DTOs | `api_server.BusinessLogic.<MixedAreaName>` (one namespace for the mixed area) |

The `migration`, `Services` and `Dto` folder names are **not** part of the area or mixed-area namespace. If the area name clashes
with a `db_model.<AreaName>` type, alias the import (`using DbX = db_model.<AreaName>.X;`) instead of renaming the
namespace.

## 3. Controller (thin HTTP layer)

```csharp
using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.<AreaName>
{
    // Thin HTTP surface: queries, mapping and rules live in IInspectionService (InspectionService).
    public class InspectionController : AuthAPIController
    {
        public InspectionController(IInspectionService inspections)
        {
            mInspections = inspections;
        }

        [HttpGet("/api/inspections/{inspectionId}")]
        [ProducesResponseType(typeof(InspectionDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetInspection([FromRoute] int inspectionId, CancellationToken cancellationToken)
        {
            if (CompanyId is not int companyId) return NoCompany();
            var dto = await mInspections.GetInspectionAsync(companyId, inspectionId, cancellationToken);
            if (dto == null)
            {
                return Fail(StatusCodes.Status404NotFound, "InspectionNotFound", "There is no such inspection.");
            }
            return Ok(dto);
        }

        private readonly IInspectionService mInspections;
    }
}
```

1. Inherit `AuthAPIController` for authenticated endpoints. It applies `[Authorize]` and exposes `UserId`,
   `SessionId`, `CompanyId` and `MobileGpsDeviceId` from the token. Use `BaseAPIController` only for anonymous
   endpoints. `BaseAPIController` already sets `[ApiController]`, `[Produces("application/json")]` and no-store
   caching.
2. The controller only translates HTTP: it binds input, calls the service, and maps the result to a status code.
   No `IRepository`, no LINQ queries, no `db_model` entities, and no business rules in the controller.
3. Every action is `async`, takes a `CancellationToken cancellationToken` last, and passes it down.
4. Take caller identity from the token (`UserId`, `CompanyId`), never from the request body.
5. Inject the service interface through the constructor and keep it in a private `m<Name>` field declared at the
   bottom of the class.

## 4. REST / OpenAPI rules

1. Use explicit absolute routes on each action: `[HttpGet("/api/<resources>/{id}")]`. Resources are plural kebab-case
   (`/api/company-admin/user-groups`). `/me` means the caller (`/api/users/me`).
2. Verbs:
   - `GET` reads. It has no body and no side effects.
   - `POST` creates. Mark it `[Idempotent]` (`api_server.Idempotency`) when retrying it must not create duplicates.
   - `PATCH` is a partial update, with a `...PatchDto` using `Optional<T>` (see §6).
   - `PUT` is a full replace. Only add it when full replace is really meant. Otherwise return 405 as `UserController` does.
   - `DELETE` removes or archives.
3. Bind sources explicitly: `[FromRoute]`, `[FromQuery]`, `[FromBody]`.
4. Declare every possible result with `[ProducesResponseType(...)]`, including the response type for 200/201. Declare
   errors with their body type: `[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]`
   (`ValidationProblemDetails` where `errors` can be present). The OpenAPI document, and the client's generated
   types, come from these.
5. Success codes:
   - `200 Ok(dto)` for a read, or a change that returns the new state.
   - `201 Created($"/api/<resources>/{id}", dto)` for a create (sets the Location header).
   - `204 NoContent()` for a change that returns nothing.
   Never return a 2xx with a non-JSON body (a plain `"OK"`). The client reports that as a parsing error.
6. Every error response follows **§7 Error responses**.

## 5. Services (business logic)

```csharp
using db_model.<AreaName>;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.<AreaName>
{
    public interface IInspectionService
    {
        /// <summary>Null when the inspection does not exist or is not in <paramref name="companyId"/>.</summary>
        Task<InspectionDto?> GetInspectionAsync(int? companyId, int inspectionId, CancellationToken cancellationToken);
    }

    /// <summary>What it owns and the rules it enforces.</summary>
    public sealed class InspectionService : IInspectionService
    {
        private readonly IRepository mRepository;

        public InspectionService(IRepository repository)
        {
            mRepository = repository;
        }

        public async Task<InspectionDto?> GetInspectionAsync(int? companyId, int inspectionId, CancellationToken cancellationToken)
        {
            var row = await mRepository.GetQueryable<InspectionItem>(x => x.Id == inspectionId && x.CompanyId == companyId)
                .AsNoTracking()
                .FirstOrDefaultAsync(cancellationToken);
            return row == null ? null : new InspectionDto(row);
        }
    }
}
```

1. Put `I<Name>Service` and the `sealed class <Name>Service` in the same file, in `Services/`.
2. Register the service as scoped in `api-server/core/DiHelper.cs`:
   `.AddScoped<api_server.<Area>.I<Name>Service, api_server.<Area>.<Name>Service>()`
3. Database access goes **only** through the injected `exs.Database.Commons.Interfaces.IRepository`, as in `UserService`:
   - reads: `mRepository.GetQueryable<T>(filter)`, plus `.Include(...)` where needed, `.AsNoTracking()` for read-only
     results, and `...Async(cancellationToken)`
   - writes: load tracked entities (no `AsNoTracking`), change them, then `mRepository.Create(entity)` /
     `Delete(entity)`, then a single `await mRepository.SaveAsync(cancellationToken)` per operation
   - Do not inject `MainDatabaseContext` directly, and do not `new` a context.
4. Filter at the database (in `GetQueryable`), not after `ToListAsync`.
5. Compare refs with their constants: `x.StatusId == InspectionStatus.Active`.
6. Follow the case-insensitive text rules in `db-structure.md` §9 (plain `==`, never `ToLower()` on the column).
7. Return DTOs and never `db_model` entities.
   - A read that can only be "found" or "not found" may return `null` for not found.
   - Any operation with more than one way to fail returns an **outcome result**: a per-area outcome enum plus a
     result record, as Contacts does:
     ```csharp
     public enum InspectionOutcome { Done, NotFound, Invalid, NotAllowed, NameTaken, Conflict }

     public sealed record InspectionResult<T>(InspectionOutcome Outcome, T? Value = default, string? Message = null)
     {
         public static InspectionResult<T> Ok(T value) => new(InspectionOutcome.Done, value);
         public static InspectionResult<T> Fail(InspectionOutcome outcome, string? message = null) => new(outcome, default, message);
     }
     ```
     Each enum member is one reason the user may need to see, documented with `/// <summary>`. Its name becomes the
     error `code` (§7). `Message` is the sentence for the user (the error `detail`). Leave it null to use the
     controller's default sentence for that outcome.
   - Authorization checks are explicit service methods (`CanPatchUserAsync` style) or a `NotAllowed` outcome. They
     are never an exception thrown from deep inside the code.
8. Never set `LatestUpdate` (it is DB-generated). An optimistic-concurrency conflict throws
   `DbUpdateConcurrencyException`, which the global handler does **not** map (the client would get a 500). For an
   edit of a row others may change at the same time, the service catches it around `SaveAsync` and returns a
   `Conflict` outcome. The controller answers 409 with code `<Entity>Changed`, and the client reloads.
9. Document each interface member with a `/// <summary>` that states when it returns null or false.

## 6. DTOs

1. All input and output is JSON. Do not use form or binary bodies, except in the existing media upload pipeline
   (`InboundMediaAttachableDto`).
2. Every DTO goes in `Dto/`, one class per file (closely related small DTOs may share a file).
3. Naming:
   - entity representation: `<Entity>Dto` (with a constructor from the entity: `public InspectionDto(InspectionItem x)`
     and a parameterless constructor)
   - create / partial update / replace bodies: `<Entity>CreateDto`, `<Entity>PatchDto`, `<Entity>PutDto`
   - operation-style (RPC) endpoints: `<Action>RequestData` / `<Action>ResponseData`, as in
     `Controllers/Auth/Dto/CheckSessionRequestData.cs` / `CheckSessionResponseData.cs`
4. **Every text field of an incoming DTO has a length limit**: `[MaxLength(n)]` or `[StringLength(n)]`. Keep the
   limits in a `static class <Entity>Limits` so the DTO and the DB configuration (`HasMaxLength`) use the same
   numbers (see `UserGroupLimits` in `Controllers/Companies/Dto/UserGroupCreateDto.cs`). Collections that come in
   need a bound as well (`[MaxLength(n)]` on the list).
5. Mark required fields `[Required]` or non-nullable with `= default!`, and make optional fields nullable. Rules that
   go beyond attributes use `IValidatableObject.Validate`, for example "cannot be blank".
6. PATCH DTOs use `Optional<T>` (`exs.commons.Json`) per field: `IsSet == false` means "not sent, leave unchanged".
   `Optional<T>` skips the implicit required check, so re-check "cannot be empty" in `Validate` (see `UserPatchDto`).
7. Use `[MeaningfulNull]` (`api_server.core`) on nullable fields where an explicit `null` means something (such as
   reset or "all") and is not just "unspecified".
8. JSON conventions are global (`ConfigureJson`): property names stay PascalCase as declared (no naming policy),
   `DateTime` is unix time, and nulls are omitted on output. Do not add per-DTO converters or `[JsonPropertyName]`
   for this.
9. Never return secrets or internals (password hashes, keys, internal status fields). Leave them out of the DTO,
   as `UserDto` leaves out `Password` and `StatusId`.
10. Media URLs in output DTOs are made absolute through `MediaUrlResolver.ApplyAbsoluteUrl(...)` in the service.

## 7. Error responses (contract with the client)

The client (`client-side-base-portal`, rules in its `ai-rules/client-side-rules.md`) reads every error through one
helper module (`dataLayer/core/apiError.ts`). These rules are the server half of that contract. Both sides must keep
to them.

### 7.1 Body: always ProblemDetails

Every non-2xx response from new code is an RFC 7807 `ProblemDetails` (`application/problem+json`):

| Field | Content | Client use |
|---|---|---|
| `status` | the HTTP status | which kind of display (7.2) |
| `title` | short, fixed per reason: "Name taken", "Not found" | heading, or the fallback message |
| `detail` | **one complete sentence the user can read**, in plain words, no ids or internal names, no stack traces. Always set. | the message shown to the user |
| `code` | stable machine key, PascalCase: the outcome enum name (`NameTaken`, `HasMembers`, `InspectionNotFound`) | branching (`getErrorCode`), never the text |
| `errors` | `{ "FieldName": ["sentence", ...] }` when the problem belongs to input fields. Keys are the DTO property names exactly (PascalCase; `Items[0].Name` for nested ones). | messages next to form fields |
| `traceId` | added automatically (`AddProblemDetails`) | "Support code" shown on 5xx |

Never in new code:
- `{ message = "..." }` bodies: `NotFound(new { message })`, `BadRequest(new { ... })`, `Conflict(new { ... })`
- bare `NotFound()` / `BadRequest()` / `Conflict()`: the client would show only the title "Not Found"
- `Forbid()`: an empty 403, so the user never learns why. Use `NoCompany()` / `Fail(403, ...)`
- a `detail` that repeats the title, or contains exception text, SQL, ids or class names
- changing the `code` of an existing reason. Clients branch on it, so a code is renamed only as an approved change (§0)

### 7.2 Status codes

| Status | When | Body |
|---|---|---|
| 400 | Input is invalid. Model validation is automatic (`[ApiController]` → `ValidationProblemDetails`). Do not check `ModelState` by hand. | field problems → `FailFields(400, ...)`; other input problems → `Fail(400, code, detail)` |
| 401 | Authentication only (missing or expired token). Never for business rules. | produced by the auth middleware |
| 403 | The caller may not do this: no company in the token (`NoCompany()`), or a rule says no | `Fail(403, code, detail)` |
| 404 | The resource does not exist **or the caller may not see it** (do not reveal that it exists) | `Fail(404, "<Entity>NotFound", detail)` |
| 409 | Duplicate, or conflict with the current state: name taken, row in use, archived row, concurrent edit (§5.8) | `Fail(409, code, detail)`; if it belongs to a field (name or e-mail taken) → `FailFields(409, ...)`, as register does |
| 422 | Input is well-formed but cannot be processed (a template that does not render) | `Fail(422, code, detail)` |
| 429 | Rate limit | produced by the rate limiter (7.5) |
| 500 | Unhandled exception | global handler: generic title, no detail |

Choose 400 vs 409 vs 422 by what the user must do: 400 = fix the input, 409 = something else must change first (or
reload), 422 = the content itself cannot work.

### 7.3 Server helpers

Errors go through helpers on `BaseAPIController` (`Controllers/Base/BaseAPIController.cs`), so every controller
writes the same shape. Adding them is the one-time shared change of this contract (§0 approval: this section):

```csharp
/// <summary>A ProblemDetails error with the stable <paramref name="code"/> and a user-readable <paramref name="detail"/>.</summary>
protected ObjectResult Fail(int status, string code, string detail, string? title = null)
{
    var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status, title, detail: detail);
    problem.Extensions["code"] = code;
    return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
}

/// <summary>A ValidationProblemDetails error: messages per input field, plus code and detail.</summary>
protected ObjectResult FailFields(int status, string code, string detail, IDictionary<string, string[]> errors)
{
    var state = new ModelStateDictionary();
    foreach (var (field, messages) in errors)
        foreach (var message in messages) state.AddModelError(field, message);
    var problem = ProblemDetailsFactory.CreateValidationProblemDetails(HttpContext, state, status, detail: detail);
    problem.Extensions["code"] = code;
    return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
}

/// <summary>403 for an endpoint that needs a company in the token and the caller has none.</summary>
protected ObjectResult NoCompany() =>
    Fail(StatusCodes.Status403Forbidden, "NoCompany", "Select a company first: this needs an active company.");
```

`ProblemDetailsFactory` applies the `AddProblemDetails` customization, so `traceId` is added. Until the helpers
exist, build the same body by hand. Never fall back to `{ message }`.

### 7.4 From outcome to response

Each controller maps its outcome enum in one private switch (the Contacts `Answer` / `Failure` pattern, or a shared
static class like `RolesProblems` when two controllers share it). The `code` is the enum name:

```csharp
private IActionResult Answer<T>(InspectionResult<T> r) =>
    r.Outcome == InspectionOutcome.Done ? Ok(r.Value) : Failure(r.Outcome, r.Message);

private ObjectResult Failure(InspectionOutcome outcome, string? message) => outcome switch
{
    InspectionOutcome.NotFound   => Fail(404, "InspectionNotFound", message ?? "There is no such inspection."),
    InspectionOutcome.Invalid    => Fail(400, nameof(InspectionOutcome.Invalid), message ?? "The inspection is not valid."),
    InspectionOutcome.NotAllowed => Fail(403, nameof(InspectionOutcome.NotAllowed), message ?? "You can't change this inspection."),
    InspectionOutcome.NameTaken  => FailFields(409, nameof(InspectionOutcome.NameTaken), "That name is already used.",
                                        new Dictionary<string, string[]> { ["Name"] = ["Another inspection already has that name."] }),
    InspectionOutcome.Conflict   => Fail(409, "InspectionChanged", "Someone else changed this inspection. Reload it and try again."),
    _ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
};
```

Every outcome is handled; an unhandled one is a bug (500), never a silent 200.

### 7.5 Global handler, exceptions, rate limiting

- Expected business results are **outcomes**, not exceptions. `TUserMessageException` (→ 400) and
  `TNotAuthorizedException` (→ 403) exist for shared code deep in a call chain. New area code returns outcomes.
- The global handler (`core/GlobalExceptionHandler.cs`) must put the user text of those exceptions in `detail` (not
  only `title`) and set `code` (`UserMessage` / `NotAuthorized`). For 500 it sends a generic title and **no detail
  in any environment**: exception details go to logs and telemetry only. Changing the handler is a §0 change.
- 429 from the rate limiter must carry a ProblemDetails with `code: "TooManyRequests"` and a `detail` ("Too many
  attempts. Try again in a minute."). Set it once in `AddRateLimiter` `OnRejected`. That is a §0 change, not part of
  an area.
- `[Idempotent]` errors (missing or invalid `Idempotency-Key`) use the same shape (`code: "IdempotencyKeyMissing"` /
  `"IdempotencyKeyInvalid"`). That is a §0 change to `Idempotency/IdempotencyFilter.cs`.

### 7.6 Existing endpoints

Existing controllers still send `{ message }`, bare `NotFound()` and `Forbid()`. The client keeps reading those
(7.1 says how). Convert an existing endpoint only as a §0 change, one controller at a time, and check the client
pages that branch on its errors.

## Checklist: new controller

- [ ] No existing controller, service, DTO or shared code changed, or else: stopped, explained what and why, got approval, made it as a separate step (§0)
- [ ] `api-server/Controllers/migration/<Area>/<Entity>Controller.cs` : `AuthAPIController`, namespace `api_server.<Area>`
- [ ] Explicit routes, `[ProducesResponseType]` for every result, `CancellationToken` passed down
- [ ] Logic in `Services/<Entity>Service.cs` (interface + sealed class), using `IRepository`
- [ ] Service registered in `core/DiHelper.cs`
- [ ] DTOs in `Dto/`, every incoming string has a length limit, limits shared with the DB config
- [ ] Multi-way operations return an outcome result; every outcome mapped in one `Failure` switch (§5.7, §7.4)
- [ ] Every error is ProblemDetails via `Fail` / `FailFields` / `NoCompany`, with a `code` and a readable `detail`; no `{ message }`, bare `NotFound()` or `Forbid()` (§7.1)
- [ ] Field-bound problems (validation, name taken) carry `errors` keyed by the DTO property names (§7.1–7.2)
- [ ] Concurrent edits answer 409 `<Entity>Changed`, not 500 (§5.8)
- [ ] Error codes and status codes listed in the controller's XML docs, so the client knows what to branch on
- [ ] Cross-area logic in a mixed area `BusinessLogic/migration/<MixedArea>/` (+ `Dto/`), namespace `api_server.BusinessLogic.<MixedArea>`, existing mixed areas checked first
