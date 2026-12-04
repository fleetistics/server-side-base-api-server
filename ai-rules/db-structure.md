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
   every table that has a `LatestUpdate` column.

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

1. A class name must **not** be the same as the area name. For example, area `Missions` → `Mission` is fine, and a class
   `Missions` is not. Area `Inspection` → use `InspectionRecord` / `InspectionItem`, not `Inspection`.
   (A class with the area's name hides the namespace segment and breaks `db_model.<Area>.X` references.)
2. Use singular PascalCase for class names. Link tables are `<A>2<B>` (for example `User2Company`, `Role2MenuItem`).
3. The table name is snake_case of the class name, set explicitly with `entity.ToTable("snake_case_name")`.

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
4. Add a row per constant to `main-database/custom-sql/insert-ref-tables.sql`, under a `-- ===== <AreaName> =====`
   header, using `ON CONFLICT ("Id") DO NOTHING`. Alternatively seed it with `HasData` in the configuration so the
   migration carries it. Pick one way per ref table, not both.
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
6. Set `OnDelete(...)` explicitly when a cascade is wanted (`DeleteBehavior.Cascade`). Otherwise leave the default.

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
                entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId);
            });
            modelBuilder.Entity<InspectionStatus>(entity =>
            {
                entity.ToTable("inspection_status");
                entity.HasKey(e => new { e.Id });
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
   The `Database.IsNpgsql()` guard is required: unit tests run on SQLite, which has no ICU collations.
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
2. **Company scoping.** Every table whose rows belong to one company has `int CompanyId` (or `int?` when a row can
   also be global or system-wide), with an FK to `Company` and an index. Child rows that are always reached through
   their parent may rely on the parent's `CompanyId`. If so, say that in a comment. Never design a company-owned
   table that services can't filter by company.
3. **Explicit delete behavior.** Set `OnDelete(...)` on every FK, choosing by ownership (as in
   `MainDatabaseContext.Companies.cs`):
   - `Cascade`: the child is owned by the parent and means nothing without it (link rows such as `User2Company`,
     per-company settings, details and one-to-one rows)
   - `Restrict`: a reference to something the row doesn't own, which must not silently disappear (creator user
     such as `CreatedByUserId`, role, ref tables)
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
   show it to users as "created" or "modified". Where creation time matters, add `DateTime CreatedDate`: UTC, set
   once on insert, never changed (as `Mission.CreatedDate`). Other business times are named after the event, such as
   `ClosedDate` or `ExpirationDate`, and are nullable until it happens.
3. **Booleans.** Use non-null `bool` with a database default (`HasDefaultValue(false)`). Use `bool?` only when "not
   known / not answered" is a real third state, and document what `null` means.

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
   Use EF's default index names. Do not set custom names with `HasDatabaseName` unless they clash.
4. **High-volume tables** (time series: track points, hourly totals, logs, state snapshots). When the table is
   created, document:
   - the expected growth rate
   - the retention: how long rows are kept, and which hosted service deletes older rows
     (see `ClientLogRetentionService` / `ClientLog` options)
   - the indexes that support that time-range delete (usually `(<Owner>Id, <Time>)`)
   - whether partitioning is needed. If it is, raise it with the user as a separate decision.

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

## Checklist: new area

- [ ] No existing class changed, or else: stopped, explained what and why, got approval, made it as a separate migration (§0)
- [ ] `db-model/migration/<Area>/*.cs`, namespace `db_model.<Area>`, no class named `<Area>`
- [ ] Refs in `db-model/migration/<Area>/refs/`, shaped like `UserStatus` (short consts + Id + Name + LatestUpdate)
- [ ] Every entity has `int Id` (generated) and `DateTime LatestUpdate`
- [ ] FKs are named `<ClassName>Id`, indexed where filtered
- [ ] `main-database/DatabaseContext/migration/MainDatabaseContext.<Area>.cs` with `create<Area>Model`, registered in `createModel`
- [ ] Text columns have `HasMaxLength`; case-insensitive ones use the shared collation and an index
- [ ] Ref rows seeded (`insert-ref-tables.sql` or `HasData`)
- [ ] Deletion model decided: soft delete via terminal status, or physical delete for owned rows only (§11.1)
- [ ] Company-owned tables have an indexed `CompanyId` (§11.2)
- [ ] `OnDelete` set explicitly on every FK by ownership (§11.3)
- [ ] Uniqueness enforced by (filtered) unique indexes (§11.4); link tables have a unique pair index (§13.1)
- [ ] Types: `decimal` + precision for money, `Point` SRID 4326 for geo, `jsonb` only for unqueried data (§12.1)
- [ ] `CreatedDate` where business creation time matters; booleans non-null unless null has a meaning (§12.2–12.3)
- [ ] High-volume tables: growth, retention and cleanup documented (§13.4)
- [ ] Backfills inside the migration and safe to re-run; no applied migration edited; snapshot not edited by hand (§14)
- [ ] Non-obvious columns documented; secrets hashed; personal data marked (§15)
- [ ] Migration generated and reviewed
