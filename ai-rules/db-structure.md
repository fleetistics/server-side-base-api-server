# DB structure rules (new DB objects)

These rules apply to every new table, entity and ref (lookup) object. The model is EF Core on PostgreSQL (Npgsql),
and schema changes ship only as EF Core migrations.

## Projects involved

| Project | Role |
|---|---|
| `db-model` (`db_model.*`) | Entity classes (POCOs) only. No EF attributes and no EF references. |
| `main-database` (`mf.aiApi.mainDatabase.DatabaseContext`) | `MainDatabaseContext` (partial class) and the EF configuration, plus `Migrations/`. |
| `../server-side-commons/exs.dbContextCommons` (external) | `BaseDatabaseContext`, the `LatestUpdate` trigger SQL generator, `NoDropMigrationsModelDiffer`. |
| `../server-side-commons/exs.databaseCommons` (external) | `IRepository` / `IReadOnlyRepository`, the data access used by services. |

Do not change the external `server-side-commons` / `server-side-notifications` projects as part of adding an area.
They are shared with other solutions. Changes to existing classes are allowed only through the permission step in §0.

## 0. Existing classes: change only with special permission

**Existing classes** means every DB model class that already exists outside the new area's `migration` folders:

- `db-model/<ExistingArea>/**` (for example `db-model/UserManagement/User.cs`, `db-model/Companies/Company.cs`)
- the shared model in `../server-side-commons/exs.modelCommons/**` (for example
  `exs.modelCommons/AppStructure/SessionClientInfo.cs`, `exs.modelCommons/UserManagement/*`)
- `../server-side-notifications/exs.notifications-model/**`
- their existing configuration in `main-database/DatabaseContext/MainDatabaseContext.*.cs` and
  `DatabaseContext/Configurations/*`

These can be updated (new property, FK, index, length, collation, navigation, ...), but **only with explicit
permission from the user**, and only as a **separate migration step**:

1. **Stop first.** When a new area seems to need a change to an existing class, stop before editing anything. Do not
   generate a migration that already contains the change.
2. **Explain the proposed change** to the user and wait for approval:
   - **What:** the class and file, the exact property or configuration change, and the resulting DB change (table,
     column, type, nullability, index or FK).
   - **Why:** which new-area feature needs it, and why it can't be done inside the new area instead (a new entity
     or a link table in `db-model/migration/<Area>/` that references the existing class by `<ClassName>Id`).
   - **Impact:** existing rows (the default value for a new non-null column, or the backfill), other code or
     solutions that use the class (shared `exs.*` projects are used outside this solution), and whether the
     change is reversible.
3. **No approval:** model it inside the new area instead.
4. **Approved:** make the change in its own migration step, separate from the new-area migration:
   - Generate the new-area migration first (or after), but never in the same migration as the existing-class change.
   - Give the migration a descriptive name: `dotnet ef migrations add Update<ClassName><What> --project main-database --startup-project main-database`
     (for example `UpdateSessionClientInfoAddAppBuild`).
   - Change only what was approved. Keep the change additive: new columns are nullable or have a default. Never
     rename or retype an existing column unless that exact change was approved.
   - If the class is in a shared `exs.*` project, say clearly that the commit touches a shared project.
5. **Note it** in the migration file with a comment at the top: what changed, why, and that it was approved
   separately.

## 1. EF Core and migrations

1. Every schema change (new table, column, index, FK, collation) ships with an EF Core migration in
   `main-database/Migrations`. Never change the database by hand-written DDL for model objects.
2. A Debug build of `api-server` runs `main-database/Scripts/Update-PendingMigrations.ps1`. If the model and the last
   migration differ, the script runs `dotnet ef migrations add <yyyyMMddHHmmss>`. You can also run it by hand:
   `dotnet ef migrations add <Name> --project main-database --startup-project main-database`.
   Always review the generated migration before committing it.
3. Migrations never drop anything. `NoDropMigrationsModelDiffer` filters out `DropTable`/`DropColumn`, so removing a
   property or entity leaves the column or table in place. Retire data by hand, separately.
4. Do not write `CREATE TRIGGER` for `LatestUpdate`. `LatestUpdateTriggerSqlGenerator` adds it automatically for
   every table that has a `LatestUpdate` column. The trigger calls the shared function `update_latestupdate_column()`,
   which was created by hand in `InitialCreate` and is created again in the test fixture (`ApiFixture`). Never write
   a migration that drops, renames or replaces that function. Every table and every repo on this database depends
   on it.

## 2. Area folders

1. Objects of one logical group (area) go to
   `db-model/migration/<AreaName>/`
   (for example `db-model/migration/Inspections/Inspection.cs`).
2. Ref (lookup / enum) classes of that area go to the `refs` subfolder:
   `db-model/migration/<AreaName>/refs/`
3. Use one class per file, and name the file after the class.

## 3. Namespace

- Entities and refs both use `namespace db_model.<AreaName>`. The `refs` subfolder does **not** add a namespace
  segment (see `db-model/UserManagement/refs/UserStatus.cs`, which is in `db_model.UserManagement`).

## 4. Class naming

1. **An area name is never the same as a class name.** Name the area with the plural of its main entity, or the
   entity plus `Management`, so the singular class names stay free:
   - area `Missions` → class `Mission`; area `Inspections` → classes `Inspection`, `InspectionItem`, `InspectionStatus`
   - area `UserManagement` → class `User`

   Before naming an area, check that no class anywhere in `db-model`, `api-server` or the shared `exs.*` projects has
   that name. On a clash, rename the area; never rename the class to dodge it, never alias it. (A class with the
   area's name collides with the namespace segment: inside `api_server.<Area>` or `db_model.<Area>` the plain name
   means the namespace, and `db_model.<Area>.X` references break.) The same rule for the `api-server` side is in
   `controllers-business-logic.md` §2. The old `db_model.Team` namespace with its class `Team` is an existing
   exception (§0), not a pattern.
2. Use singular PascalCase for class names. Link tables are `<A>2<B>` (for example `User2Company`, `Role2MenuItem`).
3. The table name is snake_case of the class name, set explicitly with `entity.ToTable("snake_case_name")`.
4. **Table prefix per area.** Every table of an area starts with the area's prefix (existing ones: `crm_`, `gps_device_`,
   `mission_`, `team_`, `user_`), for example `inspection_item` and `inspection_status`. Choose the prefix when the area
   is created. Renaming later is expensive: EF renames the table, its keys and indexes, but not the `LatestUpdate`
   trigger or the Id sequence, which then need a hand-written migration (see `20261126162144_CrmTablePrefix.cs`).
5. **Column names are PascalCase, table names snake_case.** No naming convention is configured, so columns keep the
   property name (`"StatusId"`). In any raw SQL (`HasFilter`, `migrationBuilder.Sql`, custom SQL, `ExecuteSqlRaw`),
   always quote column names: `"StatusId" = 1`. An unquoted `statusid` refers to a column that does not exist.

## 5. Entity shape

Every entity:

```csharp
namespace db_model.<AreaName>
{
    public class InspectionItem
    {
        public int Id { get; set; }                    // auto-generated int PK

        public int CompanyId { get; set; }              // FK: <ClassName>Id
        public short StatusId { get; set; }             // ref FK: <RefName>Id, short (refs are short)
        public string Name { get; set; } = default!;
        public string? Notes { get; set; }

        public DateTime LatestUpdate { get; set; }      // mandatory on every object

        public Company? Company { get; set; }           // navigation only where it is actually needed
    }
}
```

1. `public int Id` is the primary key, generated by the database (`ValueGeneratedOnAdd()`).
   Exceptions need a reason, for example shared-PK one-to-one (`UserLocationPrivacy.UserId`) or ref tables (see §6).
2. `public DateTime LatestUpdate` is on **every** object, ref classes included. `BaseDatabaseContext` makes it
   `DEFAULT now()`, DB-generated on add/update and an optimistic concurrency token. Never set it from code.
3. Mark required strings `= default!` and make optional strings `string?`. Nullable reference types are the
   nullability contract for the columns.
4. Give every text column a length limit with `HasMaxLength(n)` in the configuration, unless it is intentionally
   unbounded (long notes or JSON). If so, say why in a comment.

## 6. Ref (lookup / enum) classes

Copy `db-model/UserManagement/refs/UserStatus.cs` as closely as possible:

```csharp
namespace db_model.<AreaName>
{
    public class InspectionStatus
    {
        public const short Draft = 0;
        public const short Active = 1;
        /// <summary>Terminal: cannot be changed or brought back.</summary>
        public const short Archived = 14;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
```

1. Each value is a `public const short` and is the contract with the code. Code compares against the constant
   (`x.StatusId == InspectionStatus.Active`) and never against a number or the `Name`.
2. `short Id` is **not** generated (no `ValueGeneratedOnAdd`): the Id is the constant's value.
3. Never renumber or reuse an Id. To retire a value, add a new one.
4. **Seed every row with `HasData`** in the area's configuration, one row per constant, so the migration carries the
   rows and the test schema (`EnsureCreated`) has them too:
   ```csharp
   modelBuilder.Entity<InspectionStatus>(entity =>
   {
       entity.ToTable("inspection_status");
       entity.HasKey(e => new { e.Id });
       entity.HasData(
           new InspectionStatus { Id = InspectionStatus.Draft, Name = "Draft" },
           new InspectionStatus { Id = InspectionStatus.Active, Name = "Active" },
           new InspectionStatus { Id = InspectionStatus.Archived, Name = "Archived" });
   });
   ```
   Then add the ref table to `TablesToIgnore` in `tests/api-server.IntegrationTests/ApiFixture.cs`, so the test reset
   (Respawn) does not empty it (as `gps_device_type` / `gps_asset_type` are). Do not add new refs to
   `main-database/custom-sql/insert-ref-tables.sql`: that file only covers older refs, and tests never run it.
   Adding a value means a new `const`, a new `HasData` row, and a migration.
5. Ref class names end with what they classify: `...Status`, `...Type`, `...Kind`, `...Source`.

## 7. Reference (FK) fields

1. An FK to another object or ref is named `<ClassName>Id`: `CompanyId`, `UserId`, `MissionId`.
   For an FK to a ref of the same entity, the class prefix can be dropped: `StatusId` (→ `InspectionStatus`),
   `KindId` (→ `UserKind`).
2. When one class is referenced twice, use a role prefix with an `Id` suffix: `CreatorUserId`, `AvatarImageId`
   (→ `UploadedMedia`).
3. FKs to `int` entities are `int` / `int?`, and FKs to refs are `short` / `short?`.
4. Add a navigation property only when queries `Include` it. Otherwise map the FK without a navigation:
   `entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId);`
5. Index every FK column that is filtered on (`entity.HasIndex(e => e.UserId);`).
6. Set `OnDelete(...)` explicitly on every FK (see §11.3).
7. **Ref fields are real FKs.** Every `<Ref>Id` field gets a database FK to its ref table with `Restrict`, as the
   Contacts and Gps areas do:
   `entity.HasOne<InspectionStatus>().WithMany().HasForeignKey(e => e.StatusId).OnDelete(DeleteBehavior.Restrict);`
   This only works together with §6.4: the ref rows are seeded with `HasData` **and** the ref table is in the test
   fixture's `TablesToIgnore`. Otherwise every test that inserts a row fails on the FK. (Older areas, such as
   `User.StatusId`, have no ref FK. Do not copy that.)

## 8. DbContext part per area

1. Each area's configuration goes in its own partial file:
   `main-database/DatabaseContext/migration/MainDatabaseContext.<AreaName>.cs`
2. Use the same namespace and partial class as the rest of the context. Partial classes must share a namespace, so
   do **not** append `.migration`:

```csharp
using Microsoft.EntityFrameworkCore;
using db_model.<AreaName>;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
    public partial class MainDatabaseContext
    {
        private void create<AreaName>Model(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<InspectionItem>(entity =>
            {
                entity.ToTable("inspection_item");
                entity.HasKey(e => new { e.Id });
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                entity.Property(e => e.Name).HasMaxLength(200);
                entity.HasIndex(e => e.CompanyId);
                entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne<InspectionStatus>().WithMany().HasForeignKey(e => e.StatusId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<InspectionStatus>(entity =>
            {
                entity.ToTable("inspection_status");
                entity.HasKey(e => new { e.Id });
                entity.HasData(/* one row per constant, see §6.4 */);
            });
        }
    }
}
```

3. Register the method in `MainDatabaseContext.createModel(...)` (`main-database/DatabaseContext/MainDatabaseContext.cs`):
   add `create<AreaName>Model(modelBuilder);` to the list.
4. Use only `modelBuilder.Entity<T>(...)` fluent configuration. Do not put data annotations on the db-model classes.
5. Larger per-entity configs can go in `IEntityTypeConfiguration<T>` classes, as in
   `main-database/DatabaseContext/Configurations`. Keep them in `DatabaseContext/migration/<AreaName>/` and apply them
   from `create<AreaName>Model`.

## 9. Case-insensitive text matching (PostgreSQL)

1. Case-insensitive text columns use the shared ICU collation `case_insensitive`
   (`MainDatabaseContext.CaseInsensitiveCollation`). It is declared **once**, in `MainDatabaseContext.User.cs`:
   `modelBuilder.HasCollation("case_insensitive", locale: "und-u-ks-level2", provider: "icu", deterministic: false);`
   Do not declare it again in a new area.
2. Every such column sets the collation in its entity configuration and has an index:
   ```csharp
   if (Database.IsNpgsql())
   {
       entity.Property(e => e.Column).UseCollation(CaseInsensitiveCollation);
   }
   entity.HasIndex(e => e.Column);
   ```
   Keep the `Database.IsNpgsql()` guard, as the existing code does. Tests run on PostgreSQL in a container
   (Testcontainers, `tests/api-server.IntegrationTests/ApiFixture.cs`), so the collation is tested for real. The
   guard only protects any non-PostgreSQL provider that builds this model. All new DB tests use the container
   fixture. Do not add SQLite or in-memory providers for main-database tests.
3. Every collation change ships with an EF migration.
4. Equality queries use plain `==`: `e.Column == value`.
5. Never call `ToLower()`/`ToUpper()` on the column, never use `string.Equals(..., StringComparison.*IgnoreCase)`,
   and never use `ILike`/`Like` for equality.
6. Normalize only the input value in C# (for example `Trim()`). Never transform the column.
7. Pattern matching (`StartsWith`, `EndsWith`, `Contains`, `LIKE`) on these columns must switch to a deterministic
   collation and lowercase both sides (PostgreSQL < 18 refuses `LIKE` on a non-deterministic collation):
   `EF.Functions.Collate(e.Column, "default").ToLower().EndsWith(value.ToLower())`

## 10. Other model conventions

1. Store `DateTime` values in UTC. The API serializes them as unix time (`DateTime2UnixSerializer`).
2. Uniqueness that depends on status (for example "only one Active row per name") is **not** a unique index unless it
   is filtered. Say so in a comment, as `User.UserName` does.
3. A table that feeders write with raw upserts at the same time as EF may turn the `LatestUpdate` concurrency token
   off in `MainDatabaseContext.OnModelCreating` (`IsConcurrencyToken(false)`). Do this only when needed, and only
   after the base call.

## 11. Data integrity

1. **Soft delete instead of physical delete.** Rows that other tables reference, or that have business history
   (users, companies, missions, teams, contacts, ...), are not deleted. They move to a terminal status in their
   `...Status` ref, for example `Archived` / `Deleted`. Document in the ref class which statuses are terminal
   (see `UserStatus.Archived`). Physical delete is only for rows with no meaning on their own (link rows, settings,
   expired keys or tokens) and for retention cleanup (§13.4).
2. **Company scoping.** Every table whose rows belong to one company has a **non-null** `int CompanyId`, with an
   FK to `Company` (`Restrict`) and an index. A row of a user who has no real company belongs to the public company
   (`CompanyConsts.PublicCompanyId`), never to `null`. This is how `User`, `UserSession`, `Mission`, `GpsDevice`,
   `GpsDeviceMapState` and `MobileGpsDeviceTrackPoint` work. `int?` is only for real system-wide rows that belong
   to no company at all, such as default rows that every company inherits (`role2menu_item` defaults). The public
   company is a company, not "no company". Child rows that are always reached through their parent may rely on the
   parent's `CompanyId`. If so, say that in a comment. Never design a company-owned table that services can't
   filter by company.
3. **Explicit delete behavior.** Set `OnDelete(...)` on every FK, choosing by ownership (as in
   `MainDatabaseContext.Companies.cs`):
   - `Cascade`: the child is owned by the parent and means nothing without it (link rows such as `User2Company`,
     per-company settings, details and one-to-one rows)
   - `Restrict`: a reference to something the row doesn't own, which must not silently disappear (creator user
     such as `CreatedByUserId`, role, and **every ref table**, see §7.7)
   - `SetNull`: an optional reference that can outlive its target (nullable FK)
   - Never cascade from a parent into rows that have business history of their own. Those are soft-deleted (11.1).
4. **Unique constraints.** If a value must be unique, enforce it with a unique index in the database, not only in
   code. If uniqueness depends on status or scope, use a filtered unique index and say so in a comment:
   `entity.HasIndex(e => new { e.CompanyId, e.Name }).IsUnique().HasFilter($"\"StatusId\" = {XStatus.Active}");`
   (see the filtered indexes in `MainDatabaseContext.AppStructure.cs` / `GpsDeviceConfiguration.cs`). If uniqueness
   is deliberately not enforced, say why in a comment (as `User.UserName` does).

## 12. Column types

1. **Fixed types for value kinds:**
   - Money and exact amounts: `decimal` with explicit precision (`entity.Property(e => e.Amount).HasPrecision(18, 2);`),
     never `double` / `float`.
   - Measurements (speed, voltage, odometer, coordinates as numbers): `double`.
   - Geo positions: NetTopologySuite `Point` (`UseNetTopologySuite()` is already on), WGS84 / SRID 4326, with
     X = longitude and Y = latitude. Set `SRID = 4326` on every value written, and index spatially queried columns
     with GiST (`HasMethod("gist")`).
   - JSON: `HasColumnType("jsonb")`, only when the shape really varies and the content is not filtered or joined
     on in normal queries (as `GpsDeviceStateData.Data` / `SettingsEntry.Value` are). Anything queried gets real
     columns.
   - Ids: `int` for entities, `short` for refs. Use `long` only for high-volume tables that can exceed 2^31 rows
     (track points, logs).
   - Text: `string` with `HasMaxLength` (§5.4). Do not use `char(n)`.
2. **Created vs updated time.** `LatestUpdate` is the technical stamp (concurrency token), not business time. Never
   show it to users as "created" or "modified". Where creation time matters, add `DateTime CreationDate`: UTC, set
   once on insert, never changed (as `UserJoinInvitation.CreationDate` / `Activity.CreationDate`). Do not use the
   other names found in older code (`CreatedDate`, `CreatedAt`, `CreationTime`). Other business times are named
   `<Event>Date` after the event, such as `ClosedDate` or `ExpirationDate`, and are nullable until it happens.
3. **Booleans.** Use non-null `bool` with a database default (`HasDefaultValue(false)`). Use `bool?` only when "not
   known / not answered" is a real third state, and document what `null` means.
4. **Database defaults and `HasSentinel`.** EF sends a value only when it differs from the CLR default (`0`, `false`,
   `null`). So when a non-null column has `HasDefaultValue(X)`:
   - If code may also write the CLR default (for example `0` or `false`), EF would silently skip it and the database
     would store `X`. Add `HasSentinel(...)` with a value that code never writes, or drop the database default.
   - If X itself is the "not set" value, set the sentinel to X, as `GpsDeviceMapStateConfiguration` does:
     `.HasDefaultValue((short)GpsDeviceMapStatus.Visible).HasSentinel((short)GpsDeviceMapStatus.Visible)`
   - A default added only to fill existing rows during a backfill is dropped in a later migration when "unset" must
     not mean X (see the `Notification.Status` comment in `NotificationsModelBuilder`).

## 13. Structure

1. **Link tables (`<A>2<B>`).** Give them their own `int Id` and `DateTime LatestUpdate`, both FKs (`<A>Id`, `<B>Id`),
   `OnDelete(Cascade)` to both sides (§11.3), and a composite unique index on the pair. If the pair can repeat over
   time (status history), use a filtered unique index on the active status:
   `entity.HasIndex(e => new { e.UserId, e.CompanyId }).IsUnique();`
2. **One-to-one detail tables** (`TeamDetails`, `MissionDetails` style). Split a table only when the extra columns
   are large, rarely read, or written on another schedule than the main row. The detail table uses a **shared
   primary key**: `<Main>Id` is both its PK and the FK, with `ValueGeneratedNever()` and `OnDelete(Cascade)` (as
   `UserLocationPrivacy.UserId`). This is the documented exception to the auto-generated `Id` rule (§5.1).
3. **Indexes.** Index every FK and every column that normal queries filter, join or sort on. Do not index anything
   else "just in case". Use composite indexes in the query's filter order (for example `CompanyId, StatusId`).
   Index names:
   - plain (non-unique, unfiltered) indexes keep EF's default name
   - unique and filtered indexes get an explicit name with `HasDatabaseName`: `UX_<table>_<purpose>` for unique,
     `IX_<table>_<purpose>` for filtered (for example `UX_role2menu_item_company`, `IX_notification_outbox_pending`)
4. **High-volume tables** (time series: track points, hourly totals, logs, state snapshots). When the table is
   created, document:
   - the expected growth rate
   - the retention: how long rows are kept, and which hosted service deletes older rows
     (see `ClientLogRetentionService` / `ClientLog` options)
   - the indexes that support that time-range delete (usually `(<Owner>Id, <Time>)`)
   - whether partitioning is needed. If it is, raise it with the user as a separate decision.
5. **Value objects (`ComplexProperty`).** A class mapped with `entity.ComplexProperty(e => e.X)` has no table: its
   properties are columns of the owner's table (`UserSession.Token` / `UserSession.ClientInfo` →
   `SessionClientInfo` columns in `user_session`). So changing such a class changes the owner's table, and for shared
   classes §0 applies. Use `ComplexProperty` for a small group of fields that always belongs to exactly one row,
   is never queried on its own and has no identity. Use a separate table (one-to-one, §13.2) when the group is large,
   optional, or has its own lifecycle. Value-object classes have no `Id` and no `LatestUpdate`.
6. **Queue, outbox and state-machine tables** (rows wait for processing and then move to a final state). Follow the
   notifications model (`NotificationsModelBuilder`):
   - Use a filtered index on the waiting state, so the index holds only outstanding work and not all history
     (`IX_notification_unprocessed` on `"Status" = 0`, `IX_notification_outbox_pending` on `"State" = 0`).
     Index the column the worker sorts by (the creation or due time).
   - A true queue whose rows are deleted after processing needs only a plain index on its sort column (`fcm_queue`).
   - When retries must not create duplicates, add a `Guid` idempotency key, generated once, with a unique index
     (`OutboxMessage.MessageId`, `UX_notification_outbox_MessageId`).
   - Write the outbox row in the same `SaveAsync` as the business change it belongs to (transactional outbox).
   - Append-only logs and outboxes use a `long` Id (§12.1) and have a retention plan (§13.4).
   - Document each state constant (when the row enters it, and whether it is final), as `OutboxState` does.

## 14. Migrations (data and history)

1. **Data changes go in the migration.** Backfills and data fixes needed by a schema change go in the same
   migration as SQL (`migrationBuilder.Sql(...)`):
   - Make them safe to re-run (`WHERE ... IS NULL`, `ON CONFLICT DO NOTHING`).
   - Avoid long locks on large tables. To add a required column, use separate migrations: add it nullable or with a
     default → backfill → make it required.
   - Do not use EF entities or `DbContext` in a migration, only SQL or `migrationBuilder` operations.
2. **Never edit an applied migration.** A migration that is committed, or applied to any shared database (dev,
   staging, prod), is never edited, renamed or deleted. Fix it forward with a new migration. You may only change or
   regenerate a migration that is local and not yet applied anywhere else. One-off repairs of a broken database are
   a separate script in `main-database/custom-sql/` (as `one-time-dev-db-repair-*.sql`), clearly named, and never
   replace a migration.
3. **Model snapshot.** `Migrations/MainDatabaseContextModelSnapshot.cs` and `*.Designer.cs` change only through
   `dotnet ef`, never by hand. On a merge conflict in the snapshot, keep both sides' migrations, take one side of
   the snapshot, and then run `dotnet ef migrations add` to generate a reconciling migration. Do not hand-merge the
   snapshot.
4. **One purpose per migration.** Keep new-area changes, existing-class changes (§0) and data fixes in separate
   migrations. Auto-generated timestamp names (`Update-PendingMigrations.ps1`) are fine for routine changes. Give a
   descriptive name (`dotnet ef migrations add <Name>`) to anything that needs explaining later.

## 15. Hygiene

1. **Document the model.** Add `/// <summary>` to every column whose meaning, units, nullability or rules are not
   obvious from the name, and to every ref constant that has special behavior (see `User.KindId`,
   `UserStatus.Archived`). Put "why" comments on non-obvious configuration (collations, filtered indexes,
   concurrency-token exceptions) at the configuration line.
2. **Secrets are never stored in plain form.** Passwords, reset keys, tokens and API keys are stored only as hashes
   (Argon2 for passwords; a hash for keys, as `UserPasswordResetKey.KeyHash`). Mark these columns with a
   `/// <summary>` saying they must never be mapped into a DTO, logged or returned by an API.
3. **Personal data.** Mark columns with personal data (phone, email, government ID media, location) in the
   summary, so services and DTOs treat them deliberately (privacy settings, no logging).

## 16. Shared tables and ownership

The database is shared with `server-side-notifications`, and `server-side-commons` supplies part of the model.
Which repo creates and changes each table:

| Tables | Model from | Migrated by |
|---|---|---|
| `user_session`, `client_device_platform` | `exs.modelCommons` (`CommonModelBuilder`) | this repo (`main-database/Migrations`) |
| `notification_type`, `notification2user`, the `notification` table itself | `exs.notifications-model` | this repo |
| the `notification.Status` column, `notification_outbox`, `notification_transport_cursor`, `notification_template`, `fcm_queue`, `fcm_sent` | `exs.notifications-model` | `server-side-notifications` (`exs.notifications-database/Migrations`) |
| everything else | `db-model` | this repo |

1. A new area never maps a table that is already mapped (by `CommonModelBuilder`, `NotificationsModelBuilder` or
   another area). Two entity types on one table break both models. Use the existing entity, or a new table that
   references it by `<ClassName>Id`.
2. Do not use the `notification_` or `fcm_` prefixes for new tables. They belong to `server-side-notifications`.
3. Changing any shared table or column goes through §0. It also has to be checked against the other repo's
   migrations, so the two repos never both create or alter the same column.
4. If a generated migration here contains operations on tables that `server-side-notifications` migrates (or the
   reverse), remove those operations and make the change in the owning repo. See the ownership note at the end of
   `NotificationsModelBuilder`.

## 17. Runtime behavior the model must allow for

The context is configured in `exs.dbContextCommons/DatabaseDiHelper.cs`:

1. **Retries on failure** (`EnableRetryOnFailure`). An explicit transaction must run inside the execution strategy, or
   EF throws:
   ```csharp
   await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
   {
       await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
       // ... work, SaveChangesAsync ...
       await transaction.CommitAsync(cancellationToken);
   });
   ```
   (as `AuthService`, `RoleAdminService`, `UploadedMediaTableLock` do). The block can run more than once, so keep
   anything with outside side effects (sending messages, files) out of it.
2. **Split queries by default** (`QuerySplittingBehavior.SplitQuery`). An `Include` of collections runs one SQL query
   per collection. Keep `Include` chains small and project to DTOs where possible.
3. **`ExecuteUpdate` / `ExecuteDelete`** run directly in SQL. They skip the `LatestUpdate` concurrency check and EF's
   change tracking, but the trigger still updates `LatestUpdate`. Use them for set-based status changes and retention
   deletes. Don't use them where a concurrent edit must be detected.
4. **Raw upserts by feeders.** Tables that feeders write with raw SQL at the same time as EF follow §10.3.

## 18. Test schema

Integration tests (`tests/api-server.IntegrationTests`, PostgreSQL in a container) build the schema from the **model**
with `EnsureCreated`, not from migrations, and reset data between tests with Respawn. So:

1. Anything that exists only as SQL in a migration does **not** exist in tests: functions, extra triggers,
   extensions (`postgis`, from `custom-sql/create.sql`), backfilled data and ref rows from `insert-ref-tables.sql`.
   If the feature needs it, also add it to `ApiFixture.InitializeAsync` (as `update_latestupdate_column()` and the
   `LatestUpdate` defaults are).
2. Rows seeded with `HasData` are created by `EnsureCreated`. Their tables must be in `TablesToIgnore`, or Respawn
   empties them after the first test (§6.4).
3. Other data a test needs is seeded by the test or by `ApiFixture.SeedAsync`, never assumed to exist.
   `SeedAsync` inserts the public company (`CompanyConsts.PublicCompanyId`) with its fixed id and then moves the
   `company` id sequence past it (Respawn does not reset sequences). Every FK to `company` depends on that row: tests
   must not delete it, and must not assume that a company they create gets id 1.
4. Every new area gets integration tests for its main write path, run against the container. They catch missing
   ref rows, FK problems and collation behavior that a mocked repository would hide.

## Checklist: new area

- [ ] No existing class changed, or else: stopped, explained what and why, got approval, made it as a separate migration (§0)
- [ ] `db-model/migration/<Area>/*.cs`, namespace `db_model.<Area>`, no class named `<Area>`
- [ ] Refs in `db-model/migration/<Area>/refs/`, shaped like `UserStatus` (short consts + Id + Name + LatestUpdate)
- [ ] Every entity has `int Id` (generated) and `DateTime LatestUpdate`
- [ ] FKs are named `<ClassName>Id`, indexed where filtered
- [ ] `main-database/DatabaseContext/migration/MainDatabaseContext.<Area>.cs` with `create<Area>Model`, registered in `createModel`
- [ ] Text columns have `HasMaxLength`; case-insensitive ones use the shared collation and an index
- [ ] All tables use the area's table prefix; raw SQL quotes PascalCase column names (§4.4–4.5)
- [ ] Ref rows seeded with `HasData`, ref tables added to `TablesToIgnore` in `ApiFixture`, ref fields are FKs with `Restrict` (§6.4, §7.7)
- [ ] No table mapped twice; no `notification_` / `fcm_` tables; shared tables changed only via §0 (§16)
- [ ] `HasSentinel` where a database default meets a CLR default (§12.4)
- [ ] Value objects vs separate tables decided (§13.5); queue/outbox tables have filtered pending indexes (§13.6)
- [ ] Explicit transactions run inside the execution strategy (§17.1)
- [ ] Anything that exists only in migration SQL is also in `ApiFixture`; integration tests on the container (§18)
- [ ] Deletion model decided: soft delete via terminal status, or physical delete for owned rows only (§11.1)
- [ ] Company-owned tables have an indexed `CompanyId` (§11.2)
- [ ] `OnDelete` set explicitly on every FK by ownership (§11.3)
- [ ] Uniqueness enforced by (filtered) unique indexes (§11.4); link tables have a unique pair index (§13.1)
- [ ] Types: `decimal` + precision for money, `Point` SRID 4326 for geo, `jsonb` only for unqueried data (§12.1)
- [ ] `CreationDate` where business creation time matters; booleans non-null unless null has a meaning (§12.2–12.3)
- [ ] High-volume tables: growth, retention and cleanup documented (§13.4)
- [ ] Backfills inside the migration and safe to re-run; no applied migration edited; snapshot not edited by hand (§14)
- [ ] Non-obvious columns documented; secrets hashed; personal data marked (§15)
- [ ] Migration generated and reviewed
