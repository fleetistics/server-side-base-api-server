# AI rules

Rules for adding new code to `server-side-base-api-server`. Read the file that matches the task first.

| File | Use when |
|---|---|
| [db-structure.md](db-structure.md) | Adding or changing DB objects: entities, refs/enums, DbContext configuration, migrations, case-insensitive text columns |
| [controllers-business-logic.md](controllers-business-logic.md) | Adding controllers, services (area and cross-area) and DTOs; error responses (§7) |
| [client-side-rules.md](client-side-rules.md) | Code of both apps (`client-side-base-portal`, `blt-client-side-app`) that calls the API: endpoints, requests, reading and showing errors |

The error response contract (§7 of the controller rules) is shared with both apps. The client half is
[client-side-rules.md](client-side-rules.md). Copies of it also live in the app repos
(`../client-side-base-portal/ai-rules/client-side-rules.md`, `../blt-client-side-app/ai-rules/client-side-rules.md`). Change the server rules and all three copies together.

New work goes to the `migration` folders:

- `db-model/migration/<Area>/` (+ `refs/`)
- `main-database/DatabaseContext/migration/MainDatabaseContext.<Area>.cs`
- `api-server/Controllers/migration/<Area>/` (+ `Services/`, `Dto/`)
- `api-server/BusinessLogic/migration/<MixedArea>/` (+ `Dto/`) for logic that spans areas, with one named mixed area per purpose

The solution (`base-api-server.slnx`) also includes the external projects `../server-side-commons/*` and
`../server-side-notifications/*`. They are shared, so do not change them while adding an area.

Existing DB model classes (in `db-model/<ExistingArea>`, `exs.modelCommons` such as `AppStructure/SessionClientInfo.cs`,
and `exs.notifications-model`) are changed only with explicit user permission, as a separate migration step. Stop
and explain what you want to change and why first. See `db-structure.md` §0.

The same applies to existing controllers, services, DTOs and the shared infrastructure (`core/`, `Controllers/Base`,
`Program.cs`, the `exs.*` projects). Change them only with explicit permission, as a separate step. See
`controllers-business-logic.md` §0.
