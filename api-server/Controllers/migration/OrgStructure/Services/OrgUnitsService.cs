using api_server.OrgAccess;
using api_server.OrgAssets;
using db_model.Inventory;
using db_model.OrgStructure;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.OrgStructure
{
	public enum OrgOutcome
	{
		Done,
		/// <summary>No such unit in the caller's company. 404 <c>OrgUnitNotFound</c>.</summary>
		NotFound,
		/// <summary>The company already has a unit, so no second root. 409.</summary>
		RootExists,
		/// <summary>The root cannot be moved, re-levelled, deactivated or deleted. 400.</summary>
		RootLocked,
		/// <summary>A unit other than the root needs a parent. 400, field ParentId.</summary>
		ParentRequired,
		/// <summary>The parent is not a unit of the company. 400, field ParentId.</summary>
		ParentNotFound,
		/// <summary>The parent's level is not higher than the unit's (a Branch cannot be a parent). 400, field ParentId.</summary>
		ParentLevelTooLow,
		/// <summary>The new parent is inactive. 400, field ParentId.</summary>
		ParentInactive,
		/// <summary>The new parent is the unit itself or below it. 400, field ParentId.</summary>
		ParentIsDescendant,
		/// <summary>A child has a level at or above the unit's new level. 400, field LevelId.</summary>
		ChildLevelTooHigh,
		/// <summary>The unit has children (inactive ones count). 409.</summary>
		HasChildren,
		/// <summary>The unit has role assignments (step 6). 409 <c>HasMembers</c>: remove them first.</summary>
		HasMembers,
		/// <summary>The unit has an admin-role assignment, so its level cannot change (the admin role must stay at its level). 409, field LevelId.</summary>
		HasAdminAssignments,
		/// <summary>The unit holds assets (step 8). 409 <c>HasAssets</c>: move them first.</summary>
		HasAssets,
		/// <summary>The unit holds stock items. 409 <c>HasStock</c>.</summary>
		HasStock,
		/// <summary>The unit is named as From or To in a transfer or loan (step 7). 409 <c>HasTransfers</c>: the history refers to it.</summary>
		HasTransfers,
		/// <summary>The unit holds assets, which need a Branch, so its level cannot change away from Branch (step 8). 409, field LevelId.</summary>
		AssetsNeedBranch,
		/// <summary>A sibling already has the name. 409, field Name.</summary>
		NameTaken,
		/// <summary>Another unit of the company has the code. 409, field Code.</summary>
		CodeTaken,
		/// <summary>The row changed while it was being saved. 409 <c>OrgUnitChanged</c>.</summary>
		Changed,
		/// <summary>The caller may not change the organization (<see cref="IOrgStructureRights"/>). 403 <c>OrgChangeNotAllowed</c>.</summary>
		NotAllowed,
	}

	/// <summary><paramref name="Level"/> is the Id or temporary key of the level a refused draft save stopped at.</summary>
	public sealed record OrgResult<T>(OrgOutcome Outcome, T? Value = default, string? Message = null, string? Level = null, string? LevelName = null)
	{
		public static OrgResult<T> Ok(T value) => new(OrgOutcome.Done, value);
		public static OrgResult<T> Fail(OrgOutcome outcome, string? message = null) => new(outcome, default, message);
	}

	public interface IOrgUnitsService
	{
		/// <summary>All units of the company, active and inactive, ordered by Id. Empty when it has no tree yet.</summary>
		/// A person limited to their level gets their units and below, and the units above as a path only.
		Task<List<OrgUnitDto>> ListAsync(int companyId, int userId, CancellationToken cancellationToken);

		/// <summary>
		/// Creates the root (no parent, level Corporate) when the company has no unit, otherwise a child. Fails with RootExists, ParentRequired, ParentNotFound,
		/// ParentLevelTooLow, ParentInactive, NameTaken or CodeTaken.
		/// </summary>
		Task<OrgResult<OrgUnitDto>> CreateAsync(int companyId, int userId, OrgUnitCreateDto request, CancellationToken cancellationToken);

		/// <summary>Changes the fields that are set. NotFound for an unknown id or another company's unit; the other outcomes are the tree rules.</summary>
		Task<OrgResult<OrgUnitDto>> PatchAsync(int companyId, int userId, int unitId, OrgUnitPatchDto request, CancellationToken cancellationToken);

		/// <summary>NotFound, RootLocked (the root) or HasChildren; Done deletes the unit.</summary>
		Task<OrgOutcome> DeleteAsync(int companyId, int userId, int unitId, CancellationToken cancellationToken);

		/// <summary>Saves a whole draft of the tree in one transaction, by the rules of create, patch and delete. Anything refused saves nothing.</summary>
		Task<OrgResult<OrgUnitDto>> SaveDraftAsync(int companyId, int userId, OrgUnitDraftDto request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Owns the organization tree of a company. Every write runs in one transaction that first takes the company's advisory lock, so two edits of one tree
	/// run one after the other and the second reads the committed result of the first: the cycle, level and "has children" checks cannot be raced. The unique
	/// indexes, check constraints and FKs of org_unit are the backstop for anything that writes around this service.
	/// </summary>
	public sealed partial class OrgUnitsService : IOrgUnitsService
	{
		public OrgUnitsService(IRepository repository, IOrgAssetsService orgAssets, IOrgAccessService access, IOrgStructureRights rights)
		{
			mAccess = access;
			mRights = rights;
			mRepository = repository;
			mOrgAssets = orgAssets;
		}

		public async Task<List<OrgUnitDto>> ListAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			// The assets per unit come from one grouped query on asset_company_asset (indexed on OrgUnitId), through the OrgAssets mixed area.
			var assets = await mOrgAssets.UnitIdsWithAssets(companyId).GroupBy(id => id).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
			// HasTransfers is an EXISTS on org_transfer (indexed on FromOrgUnitId and ToOrgUnitId); the table is in this area.
			var transfers = mRepository.GetQueryable<OrgTransfer>(t => t.CompanyId == companyId).AsNoTracking();
			var rows = await mRepository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).AsNoTracking().OrderBy(u => u.Id)
				.Select(u => new { Unit = u, HasTransfers = transfers.Any(t => t.FromOrgUnitId == u.Id || t.ToOrgUnitId == u.Id) }).ToListAsync(cancellationToken);
			OrgUnitDto Full(OrgUnit unit, bool hasTransfers) => new(unit) { HasAssets = assets.ContainsKey(unit.Id), AssetCount = assets.GetValueOrDefault(unit.Id), HasTransfers = hasTransfers };
			if (reach.IsAll) return rows.Select(r => Full(r.Unit, r.HasTransfers)).ToList();
			var byId = rows.ToDictionary(r => r.Unit.Id, r => r.Unit);
			var above = new HashSet<int>();
			foreach (var unit in rows.Where(r => reach.SeesUnit(r.Unit.Id)).Select(r => r.Unit))
			{
				for (var parent = unit.ParentId; parent is { } id && !reach.SeesUnit(id) && above.Add(id); parent = byId[id].ParentId) { }
			}
			return rows.Where(r => reach.SeesUnit(r.Unit.Id) || above.Contains(r.Unit.Id))
				.Select(r => above.Contains(r.Unit.Id)
					? new OrgUnitDto { Id = r.Unit.Id, ParentId = r.Unit.ParentId, LevelId = r.Unit.OrgUnitLevelId, Name = r.Unit.Name, IsActive = r.Unit.IsActive, IsPathOnly = true }
					: Full(r.Unit, r.HasTransfers))
				.ToList();
		}

		public Task<OrgResult<OrgUnitDto>> CreateAsync(int companyId, int userId, OrgUnitCreateDto request, CancellationToken cancellationToken)
		{
			var name = OrgUnitText.NormalizeName(request.Name)!;
			var code = OrgUnitText.NormalizeCode(request.Code);
			var location = OrgUnitText.NormalizeLocation(request.Location);
			return WriteAsync(companyId, userId, async (units, reach) =>
			{
				if (request.ParentId is { } outside && !reach.SeesUnit(outside)) return OrgResult<OrgUnitDto>.Fail(OrgOutcome.ParentNotFound);
				if (request.ParentId == null)
				{
					if (units.Count > 0) return OrgResult<OrgUnitDto>.Fail(OrgOutcome.RootExists);
					if (request.LevelId != OrgUnitLevel.Corporate) return OrgResult<OrgUnitDto>.Fail(OrgOutcome.ParentRequired);
				}
				else if (OrgTreeRules.CheckParent(units, null, request.LevelId, request.ParentId, parentIsNew: true) is { } problem)
				{
					return OrgResult<OrgUnitDto>.Fail(problem);
				}
				if (request.ParentId != null && await NameTakenAsync(companyId, request.ParentId, name, null, cancellationToken)) return OrgResult<OrgUnitDto>.Fail(OrgOutcome.NameTaken);
				if (code != null && await CodeTakenAsync(companyId, code, null, cancellationToken)) return OrgResult<OrgUnitDto>.Fail(OrgOutcome.CodeTaken);

				var unit = new OrgUnit { CompanyId = companyId, ParentId = request.ParentId, OrgUnitLevelId = request.LevelId, Name = name, Code = code, Location = location, IsActive = true,
					Street = OrgUnitText.NormalizeLocation(request.Street), City = OrgUnitText.NormalizeLocation(request.City), State = OrgUnitText.NormalizeState(request.State), Zip = OrgUnitText.NormalizeLocation(request.Zip) };
				OrgUnitText.DeriveLocation(unit, false);
				mRepository.Create(unit);
				await mRepository.SaveAsync(cancellationToken);
				return OrgResult<OrgUnitDto>.Ok(new OrgUnitDto(unit));
			}, cancellationToken);
		}

		public Task<OrgResult<OrgUnitDto>> PatchAsync(int companyId, int userId, int unitId, OrgUnitPatchDto request, CancellationToken cancellationToken)
		{
			return WriteAsync(companyId, userId, async (units, reach) =>
			{
				var unit = units.FirstOrDefault(u => u.Id == unitId && reach.SeesUnit(u.Id));
				if (unit != null && request.ParentId.IsSet && request.ParentId.Value is { } outside && outside != unit.ParentId && !reach.SeesUnit(outside)) return OrgResult<OrgUnitDto>.Fail(OrgOutcome.ParentNotFound);
				if (unit == null) return OrgResult<OrgUnitDto>.Fail(OrgOutcome.NotFound);

				var newLevel = request.LevelId.IsSet ? request.LevelId.Value : unit.OrgUnitLevelId;
				var newParent = request.ParentId.IsSet ? request.ParentId.Value : unit.ParentId;
				var newName = request.Name.IsSet ? OrgUnitText.NormalizeName(request.Name.Value)! : unit.Name;
				var newCode = request.Code.IsSet ? OrgUnitText.NormalizeCode(request.Code.Value) : unit.Code;
				var newLocation = request.Location.IsSet ? OrgUnitText.NormalizeLocation(request.Location.Value) : unit.Location;
				var newActive = request.IsActive.IsSet ? request.IsActive.Value : unit.IsActive;

				var isRoot = unit.ParentId == null;
				if (isRoot)
				{
					// Repeating the current value is accepted; only a change is refused.
					if (newLevel != unit.OrgUnitLevelId || newParent != null || newActive != unit.IsActive) return OrgResult<OrgUnitDto>.Fail(OrgOutcome.RootLocked);
				}
				else
				{
					if (request.LevelId.IsSet || request.ParentId.IsSet)
					{
						if (OrgTreeRules.CheckParent(units, unit.Id, newLevel, newParent, parentIsNew: newParent != unit.ParentId) is { } parentProblem) return OrgResult<OrgUnitDto>.Fail(parentProblem);
					}
					if (request.LevelId.IsSet && OrgTreeRules.CheckChildren(units, unit.Id, newLevel) is { } childProblem) return OrgResult<OrgUnitDto>.Fail(childProblem);
					if (await LevelProblemAsync(companyId, unit, newLevel, cancellationToken) is { } levelProblem) return OrgResult<OrgUnitDto>.Fail(levelProblem);
					if ((newName != unit.Name || newParent != unit.ParentId) && await NameTakenAsync(companyId, newParent, newName, unit.Id, cancellationToken)) return OrgResult<OrgUnitDto>.Fail(OrgOutcome.NameTaken);
				}
				if (newCode != unit.Code && newCode != null && await CodeTakenAsync(companyId, newCode, unit.Id, cancellationToken)) return OrgResult<OrgUnitDto>.Fail(OrgOutcome.CodeTaken);

				unit.OrgUnitLevelId = newLevel;
				unit.ParentId = newParent;
				unit.Name = newName;
				unit.Code = newCode;
				unit.Location = newLocation;
				var hadCity = unit.City != null;
				if (request.Street.IsSet) unit.Street = OrgUnitText.NormalizeLocation(request.Street.Value);
				if (request.City.IsSet) unit.City = OrgUnitText.NormalizeLocation(request.City.Value);
				if (request.State.IsSet) unit.State = OrgUnitText.NormalizeState(request.State.Value);
				if (request.Zip.IsSet) unit.Zip = OrgUnitText.NormalizeLocation(request.Zip.Value);
				OrgUnitText.DeriveLocation(unit, hadCity);
				unit.IsActive = newActive;
				await mRepository.SaveAsync(cancellationToken);
				return OrgResult<OrgUnitDto>.Ok(new OrgUnitDto(unit) { HasAssets = await mOrgAssets.UnitHasAssetsAsync(companyId, unit.Id, cancellationToken), HasTransfers = await UnitHasTransfersAsync(companyId, unit.Id, cancellationToken) });
			}, cancellationToken);
		}

		/// <remarks>
		/// A unit is deleted for real, not soft-deleted, although other tables will refer to units (db-structure.md 11.1). That is safe because every table that
		/// points at a unit (members, transfers, assets, stock items: steps 6 to 8 and AID-68) does so with a Restrict FK: a unit that anything refers to can never be deleted, only
		/// deactivated. So only a unit with no history can be deleted. Today the only reference is a child unit (HasChildren, inactive children count).
		/// </remarks>
		public async Task<OrgOutcome> DeleteAsync(int companyId, int userId, int unitId, CancellationToken cancellationToken)
		{
			var result = await WriteAsync(companyId, userId, async (units, reach) =>
			{
				var unit = units.FirstOrDefault(u => u.Id == unitId && reach.SeesUnit(u.Id));
				if (unit == null) return OrgResult<OrgUnitDto>.Fail(OrgOutcome.NotFound);
				if (unit.ParentId == null) return OrgResult<OrgUnitDto>.Fail(OrgOutcome.RootLocked);
				if (units.Any(u => u.ParentId == unitId)) return OrgResult<OrgUnitDto>.Fail(OrgOutcome.HasChildren);
				if (await InUseAsync(companyId, unitId, cancellationToken) is { } inUse) return OrgResult<OrgUnitDto>.Fail(inUse);
				mRepository.Delete(unit);
				await mRepository.SaveAsync(cancellationToken);
				return OrgResult<OrgUnitDto>.Ok(new OrgUnitDto(unit));
			}, cancellationToken);
			return result.Outcome;
		}

		/// <summary>What keeps a unit at its level: null when it may change to <paramref name="newLevel"/>.</summary>
		private async Task<OrgOutcome?> LevelProblemAsync(int companyId, OrgUnit unit, short newLevel, CancellationToken cancellationToken)
		{
			if (newLevel == unit.OrgUnitLevelId) return null;
			// An admin role must stay at its level, so a unit that holds one cannot change level (standard roles do not block it).
			if (await mRepository.GetQueryable<User2OrgUnit>(a => a.OrgUnitId == unit.Id && OrgAssignmentRules.AdminRoleIds.Contains(a.OrgRoleId)).AnyAsync(cancellationToken))
				return OrgOutcome.HasAdminAssignments;
			// Assets sit on Branches and Departments only, so a unit that holds assets cannot move above them.
			if (newLevel is not (OrgUnitLevel.Branch or OrgUnitLevel.Department) && unit.OrgUnitLevelId is OrgUnitLevel.Branch or OrgUnitLevel.Department && await mOrgAssets.UnitHasAssetsAsync(companyId, unit.Id, cancellationToken)) return OrgOutcome.AssetsNeedBranch;
			return null;
		}

		/// <summary>What keeps a unit without child levels from being deleted: null when nothing refers to it.</summary>
		private async Task<OrgOutcome?> InUseAsync(int companyId, int unitId, CancellationToken cancellationToken)
		{
			if (await mRepository.GetQueryable<User2OrgUnit>(a => a.OrgUnitId == unitId).AnyAsync(cancellationToken)) return OrgOutcome.HasMembers;
			if (await mOrgAssets.UnitHasAssetsAsync(companyId, unitId, cancellationToken)) return OrgOutcome.HasAssets;
			// Archived items count too, as for the foreign key.
			if (await mRepository.GetQueryable<StockItem>(s => s.CompanyId == companyId && s.OrgUnitId == unitId).AsNoTracking().AnyAsync(cancellationToken)) return OrgOutcome.HasStock;
			if (await UnitHasTransfersAsync(companyId, unitId, cancellationToken)) return OrgOutcome.HasTransfers;
			return null;
		}

		/// <summary>
		/// One write: a transaction (inside the execution strategy, which may run the block again, hence the cleared tracker), the company's advisory lock, then
		/// the company's units loaded after the lock so they include everything committed before it. Only a Done result is committed.
		/// </summary>
		private async Task<OrgResult<OrgUnitDto>> WriteAsync(int companyId, int userId, Func<List<OrgUnit>, OrgReach, Task<OrgResult<OrgUnitDto>>> work, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			OrgResult<OrgUnitDto> result = OrgResult<OrgUnitDto>.Fail(OrgOutcome.Changed);
			try
			{
				await mOrgAssets.RunUnderOrgLockAsync(companyId, async () =>
				{
					// Asked after the lock: a right taken away by the write before this one counts.
					if (!await mRights.CanChangeAsync(companyId, userId, cancellationToken)) { result = OrgResult<OrgUnitDto>.Fail(OrgOutcome.NotAllowed); return false; }
					var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
					var units = await mRepository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).ToListAsync(cancellationToken);
					result = await work(units, reach);
					return result.Outcome == OrgOutcome.Done;
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				db.ChangeTracker.Clear();
				return OrgResult<OrgUnitDto>.Fail(OrgOutcome.Changed);
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && MapConstraint(pg) is { } outcome)
			{
				// Only reachable when something writes around the lock: the indexes and FKs still refuse the bad state.
				db.ChangeTracker.Clear();
				return OrgResult<OrgUnitDto>.Fail(outcome);
			}
			return result;
		}

		/// <summary>The outcome a violated constraint stands for; null for any other database error (it stays a 500).</summary>
		public static OrgOutcome? MapConstraint(PostgresException pg) => (pg.SqlState, pg.ConstraintName) switch
		{
			(PostgresErrorCodes.UniqueViolation, "UX_org_unit_root") => OrgOutcome.RootExists,
			(PostgresErrorCodes.UniqueViolation, "UX_org_unit_code") => OrgOutcome.CodeTaken,
			(PostgresErrorCodes.UniqueViolation, "UX_org_unit_sibling_name") => OrgOutcome.NameTaken,
			(PostgresErrorCodes.ForeignKeyViolation, "FK_org_unit_org_unit_ParentId") => OrgOutcome.HasChildren,
			(PostgresErrorCodes.ForeignKeyViolation, "FK_org_user2org_unit_org_unit_OrgUnitId") => OrgOutcome.HasMembers,
			(PostgresErrorCodes.ForeignKeyViolation, "FK_asset_company_asset_org_unit_OrgUnitId") => OrgOutcome.HasAssets,
			(PostgresErrorCodes.ForeignKeyViolation, "FK_stock_item_org_unit_OrgUnitId") => OrgOutcome.HasStock,
			(PostgresErrorCodes.ForeignKeyViolation, "FK_org_transfer_org_unit_FromOrgUnitId") => OrgOutcome.HasTransfers,
			(PostgresErrorCodes.ForeignKeyViolation, "FK_org_transfer_org_unit_ToOrgUnitId") => OrgOutcome.HasTransfers,
			_ => null,
		};

		/// <summary>True when a transfer or loan of the company names the unit as From or To.</summary>
		private Task<bool> UnitHasTransfersAsync(int companyId, int unitId, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<OrgTransfer>(t => t.CompanyId == companyId && (t.FromOrgUnitId == unitId || t.ToOrgUnitId == unitId)).AsNoTracking().AnyAsync(cancellationToken);

		// Name is on the case-insensitive collation, so a plain == compares case-insensitively.
		private Task<bool> NameTakenAsync(int companyId, int? parentId, string name, int? exceptId, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId && u.ParentId == parentId && u.Name == name && u.Id != exceptId).AsNoTracking().AnyAsync(cancellationToken);

		private Task<bool> CodeTakenAsync(int companyId, string code, int? exceptId, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId && u.Code == code && u.Id != exceptId).AsNoTracking().AnyAsync(cancellationToken);

		private readonly IRepository mRepository;
		private readonly IOrgAssetsService mOrgAssets;
		private readonly IOrgAccessService mAccess;
		private readonly IOrgStructureRights mRights;
	}
}
