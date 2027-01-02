using api_server.CompanySettings;
using api_server.OrgStructure;
using db_model.Assets;
using db_model.OrgStructure;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.OrgAssets
{
	public enum TransferOutcome
	{
		Done,
		/// <summary>No such transfer or loan in the caller's company. 404 <c>TransferNotFound</c>.</summary>
		NotFound,
		/// <summary>The asset is not an asset of the caller's company. 400, field AssetId.</summary>
		AssetNotFound,
		/// <summary>The asset is Sold, so it cannot be transferred or lent. 400 <c>AssetSold</c>, field AssetId.</summary>
		AssetSold,
		/// <summary>The user is not an active member of the company. 400, field UserId.</summary>
		UserNotMember,
		/// <summary>The user has no main row (no role assignment) in the company, so there is no unit to move from. 400, field UserId.</summary>
		UserHasNoMainUnit,
		/// <summary>A loan is made from a branch, and the asset has none. 400, field AssetId.</summary>
		AssetHasNoBranch,
		/// <summary>To is not a unit of the company. 400, field ToOrgUnitId.</summary>
		OrgUnitNotFound,
		/// <summary>To is not Branch level. 400, field ToOrgUnitId.</summary>
		OrgUnitNotBranch,
		/// <summary>To is inactive. 400, field ToOrgUnitId.</summary>
		OrgUnitInactive,
		/// <summary>To is the unit the item is already on. 400, field ToOrgUnitId.</summary>
		SameBranch,
		/// <summary>The user's main row holds an admin role whose level is not Branch, which cannot sit on a Branch. 400, field ToOrgUnitId.</summary>
		RoleLevelMismatch,
		/// <summary>A loan's return-by date is not later than today in the company's time zone. 400 <c>ValidationFailed</c>, field Until.</summary>
		InvalidUntil,
		/// <summary>The asset has an active loan, so it cannot be transferred or lent again. 409, field AssetId.</summary>
		AssetOnLoan,
		/// <summary>The user already has the same role at To. 409, field UserId.</summary>
		AssignmentExists,
		/// <summary>The row is not an active loan: a transfer, or a loan that was already returned. 409.</summary>
		LoanNotActive,
		/// <summary>The data changed while it was being saved. 409 <c>OrgTransferChanged</c>.</summary>
		Changed,
	}

	public sealed record TransferResult<T>(TransferOutcome Outcome, T? Value = default, string? Message = null)
	{
		public static TransferResult<T> Ok(T value) => new(TransferOutcome.Done, value);
		public static TransferResult<T> Fail(TransferOutcome outcome, string? message = null) => new(outcome, default, message);
	}

	public interface IOrgTransfersService
	{
		/// <summary>The company's transfers and loans, newest first, with names and the computed IsOverdue. One statement for the rows, after one read of the company's time zone.</summary>
		Task<List<OrgTransferDto>> ListAsync(int companyId, int userId, CancellationToken cancellationToken);

		/// <summary>
		/// Transfers or lends an asset, or transfers a user's main row, under the org write lock. Fails with AssetNotFound, AssetSold, AssetHasNoBranch, UserNotMember, UserHasNoMainUnit,
		/// OrgUnitNotFound, OrgUnitNotBranch, OrgUnitInactive, SameBranch, RoleLevelMismatch, InvalidUntil, then AssetOnLoan or AssignmentExists (in that order).
		/// </summary>
		Task<TransferResult<OrgTransferDto>> CreateAsync(int companyId, int callerUserId, OrgTransferCreateDto request, CancellationToken cancellationToken);

		/// <summary>Closes an active loan. NotFound for an unknown id or another company's row; LoanNotActive for a transfer or a loan that was already returned. The asset is not written.</summary>
		Task<TransferResult<OrgTransferDto>> ReturnAsync(int companyId, int callerUserId, int transferId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Owns the transfers and loans of a company (mixed area OrgAssets: a transfer writes org units' assignments, assets and the history row together). Every write runs under the
	/// company's org write lock (<see cref="OrgWriteLock"/>), so its checks read what the previous write committed. A loan does not touch the asset (its home branch stays); a user
	/// transfer moves the user's main row. The filtered unique index (one active loan per asset), the check constraints and the Restrict FKs of org_transfer are the backstop for
	/// anything that writes around the service.
	/// </summary>
	public sealed class OrgTransfersService : IOrgTransfersService
	{
		public OrgTransfersService(IRepository repository, IOrgAssetsService orgAssets, IOrgAssignmentsService assignments, ICompanySettingsService settings, api_server.OrgAccess.IOrgAccessService access, TimeProvider time, ILogger<OrgTransfersService> logger)
		{
			mRepository = repository;
			mOrgAssets = orgAssets;
			mAssignments = assignments;
			mAccess = access;
			mSettings = settings;
			mTime = time;
			mLogger = logger;
		}

		public async Task<List<OrgTransferDto>> ListAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var rows = Rows(companyId, null, today);
			// A limited person sees what leaves or reaches their level.
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			if (reach.UnitIds is { } units) rows = rows.Where(r => units.Contains(r.ToOrgUnitId) || (r.FromOrgUnitId != null && units.Contains(r.FromOrgUnitId.Value)));
			return await rows.OrderByDescending(r => r.Id).ToListAsync(cancellationToken);
		}

		public async Task<TransferResult<OrgTransferDto>> CreateAsync(int companyId, int callerUserId, OrgTransferCreateDto request, CancellationToken cancellationToken)
		{
			var outcome = TransferOutcome.Done;
			var newId = 0;
			var loan = request.KindId == OrgTransferKind.Loan;
			try
			{
				await OrgWriteLock.RunAsync(mRepository, companyId, async () =>
				{
					outcome = TransferOutcome.Done;   // the execution strategy may run this block again
					var row = new OrgTransfer
					{
						CompanyId = companyId,
						KindId = request.KindId,
						ToOrgUnitId = request.ToOrgUnitId,
						Until = loan ? request.Until : null,
						Reason = OrgTransferRules.NormalizeReason(request.Reason),
						CreatedByUserId = callerUserId,
						CreationDate = mTime.GetUtcNow().UtcDateTime,
					};

					// Both ends of a move must be within the caller's level.
					var reach = await mAccess.ReachAsync(companyId, callerUserId, cancellationToken);
					if (request.AssetId is { } assetId)
					{
						var asset = await mRepository.GetQueryable<CompanyAsset>(a => a.Id == assetId && a.CompanyId == companyId).FirstOrDefaultAsync(cancellationToken);
						if (asset == null || !(reach.IsAll || reach.SeesUnit(asset.OrgUnitId))) { outcome = TransferOutcome.AssetNotFound; return false; }
						if (!reach.SeesUnit(request.ToOrgUnitId)) { outcome = TransferOutcome.OrgUnitNotFound; return false; }
						if (asset.StatusId == AssetStatus.Sold) { outcome = TransferOutcome.AssetSold; return false; }
						if (loan && asset.OrgUnitId == null) { outcome = TransferOutcome.AssetHasNoBranch; return false; }
						if (BranchOutcome(await mOrgAssets.CheckBranchAsync(companyId, request.ToOrgUnitId, true, cancellationToken, branchOnly: true)) is { } branchProblem) { outcome = branchProblem; return false; }
						if (asset.OrgUnitId == request.ToOrgUnitId) { outcome = TransferOutcome.SameBranch; return false; }
						if (loan && request.Until!.Value <= await TodayAsync(companyId, cancellationToken)) { outcome = TransferOutcome.InvalidUntil; return false; }
						if (await mOrgAssets.AssetOnLoanAsync(companyId, assetId, cancellationToken)) { outcome = TransferOutcome.AssetOnLoan; return false; }

						row.AssetId = assetId;
						row.FromOrgUnitId = asset.OrgUnitId;
						// A transfer moves the asset; a loan leaves it on its home branch (the row holds the borrowing branch).
						if (!loan) asset.OrgUnitId = request.ToOrgUnitId;
					}
					else
					{
						var userId = request.UserId!.Value;
						if (!await mAssignments.IsActiveMemberAsync(companyId, userId, cancellationToken)) { outcome = TransferOutcome.UserNotMember; return false; }
						var main = await mRepository.GetQueryable<User2OrgUnit>(a => a.CompanyId == companyId && a.UserId == userId && a.IsMain).FirstOrDefaultAsync(cancellationToken);
						if (main == null) { outcome = TransferOutcome.UserHasNoMainUnit; return false; }
						if (!reach.SeesUnit(main.OrgUnitId)) { outcome = TransferOutcome.UserNotMember; return false; }
						if (!reach.SeesUnit(request.ToOrgUnitId)) { outcome = TransferOutcome.OrgUnitNotFound; return false; }
						if (BranchOutcome(await mOrgAssets.CheckBranchAsync(companyId, request.ToOrgUnitId, true, cancellationToken, branchOnly: true)) is { } branchProblem) { outcome = branchProblem; return false; }
						if (main.OrgUnitId == request.ToOrgUnitId) { outcome = TransferOutcome.SameBranch; return false; }
						if (!OrgAssignmentRules.RoleFitsUnit(main.OrgRoleId, OrgUnitLevel.Branch)) { outcome = TransferOutcome.RoleLevelMismatch; return false; }
						if (await mRepository.GetQueryable<User2OrgUnit>(a => a.UserId == userId && a.OrgUnitId == request.ToOrgUnitId && a.OrgRoleId == main.OrgRoleId).AsNoTracking().AnyAsync(cancellationToken))
						{
							outcome = TransferOutcome.AssignmentExists;
							return false;
						}

						row.UserId = userId;
						row.FromOrgUnitId = main.OrgUnitId;
						// The main row moves with its role and main flag. To is a Branch and a role "applies below" never on a Branch (step 6), so that flag becomes false.
						main.OrgUnitId = request.ToOrgUnitId;
						main.IsAppliedBelow = false;
					}

					mRepository.Create(row);
					await mRepository.SaveAsync(cancellationToken);
					newId = row.Id;
					return true;
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return TransferResult<OrgTransferDto>.Fail(TransferOutcome.Changed);
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && MapConstraint(pg) is { } mapped)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return TransferResult<OrgTransferDto>.Fail(mapped);
			}
			if (outcome != TransferOutcome.Done) return TransferResult<OrgTransferDto>.Fail(outcome);
			return await ReadBackAsync(companyId, newId, cancellationToken);
		}

		public async Task<TransferResult<OrgTransferDto>> ReturnAsync(int companyId, int callerUserId, int transferId, CancellationToken cancellationToken)
		{
			var outcome = TransferOutcome.Done;
			try
			{
				await OrgWriteLock.RunAsync(mRepository, companyId, async () =>
				{
					outcome = TransferOutcome.Done;
					var row = await mRepository.GetQueryable<OrgTransfer>(t => t.Id == transferId && t.CompanyId == companyId).FirstOrDefaultAsync(cancellationToken);
					var reach = await mAccess.ReachAsync(companyId, callerUserId, cancellationToken);
					if (row == null || !(reach.IsAll || (reach.SeesUnit(row.FromOrgUnitId) && reach.SeesUnit(row.ToOrgUnitId)))) { outcome = TransferOutcome.NotFound; return false; }
					if (row.KindId != OrgTransferKind.Loan || row.ReturnedDate != null) { outcome = TransferOutcome.LoanNotActive; return false; }
					row.ReturnedDate = mTime.GetUtcNow().UtcDateTime;
					row.ReturnedByUserId = callerUserId;
					await mRepository.SaveAsync(cancellationToken);
					return true;
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return TransferResult<OrgTransferDto>.Fail(TransferOutcome.Changed);
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && MapConstraint(pg) is { } mapped)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return TransferResult<OrgTransferDto>.Fail(mapped);
			}
			if (outcome != TransferOutcome.Done) return TransferResult<OrgTransferDto>.Fail(outcome);
			return await ReadBackAsync(companyId, transferId, cancellationToken);
		}

		/// <summary>The outcome a violated constraint stands for; null for any other database error (it stays a 500).</summary>
		public static TransferOutcome? MapConstraint(PostgresException pg) => (pg.SqlState, pg.ConstraintName) switch
		{
			(PostgresErrorCodes.UniqueViolation, "UX_org_transfer_active_loan") => TransferOutcome.AssetOnLoan,
			(PostgresErrorCodes.UniqueViolation, "UX_org_user2org_unit_assignment") => TransferOutcome.AssignmentExists,
			(PostgresErrorCodes.ForeignKeyViolation, "FK_org_transfer_asset_company_asset_AssetId") => TransferOutcome.AssetNotFound,
			(PostgresErrorCodes.ForeignKeyViolation, "FK_org_transfer_user_UserId") => TransferOutcome.UserNotMember,
			(PostgresErrorCodes.ForeignKeyViolation, "FK_org_transfer_org_unit_ToOrgUnitId") => TransferOutcome.OrgUnitNotFound,
			(PostgresErrorCodes.CheckViolation, "CK_org_transfer_different_units") => TransferOutcome.SameBranch,
			(PostgresErrorCodes.CheckViolation, "CK_org_transfer_from_required") => TransferOutcome.AssetHasNoBranch,
			_ => null,
		};

		private static TransferOutcome? BranchOutcome(BranchCheck check) => check switch
		{
			BranchCheck.Ok => null,
			BranchCheck.NotFound => TransferOutcome.OrgUnitNotFound,
			BranchCheck.NotBranch => TransferOutcome.OrgUnitNotBranch,
			BranchCheck.Inactive => TransferOutcome.OrgUnitInactive,
			_ => throw new InvalidOperationException($"Unhandled branch check {check}"),
		};

		/// <summary>The company's "today": the date now in its time zone (its setting, or the default of the CompanySettings area). An id the machine does not know counts as UTC and is logged.</summary>
		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken)
		{
			var zoneId = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var today = OrgTransferRules.TodayIn(zoneId, mTime.GetUtcNow(), out var known);
			if (!known) mLogger.LogWarning("Time zone {TimeZoneId} of company {CompanyId} is not known on this machine; UTC is used for transfers and loans.", zoneId, companyId);
			return today;
		}

		/// <summary>A row just written is read back with the list projection. It is never overdue (a new loan ends after today, a returned one is closed), so today is not needed.</summary>
		private async Task<TransferResult<OrgTransferDto>> ReadBackAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var dto = await Rows(companyId, id, DateOnly.MinValue).FirstOrDefaultAsync(cancellationToken);
			return dto == null ? TransferResult<OrgTransferDto>.Fail(TransferOutcome.Changed) : TransferResult<OrgTransferDto>.Ok(dto);
		}

		// One statement: the row joined to the asset, user, From, To, creator and returner. IsOverdue is computed in SQL against the company's today.
		private IQueryable<OrgTransferDto> Rows(int companyId, int? id, DateOnly today) =>
			from t in mRepository.GetQueryable<OrgTransfer>(t => t.CompanyId == companyId && (id == null || t.Id == id)).AsNoTracking()
			join a in mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId).AsNoTracking() on t.AssetId equals (int?)a.Id into assets
			from a in assets.DefaultIfEmpty()
			join pu in mRepository.GetQueryable<User>().AsNoTracking() on t.UserId equals (int?)pu.Id into people
			from pu in people.DefaultIfEmpty()
			join f in mRepository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).AsNoTracking() on t.FromOrgUnitId equals (int?)f.Id into froms
			from f in froms.DefaultIfEmpty()
			join dst in mRepository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).AsNoTracking() on t.ToOrgUnitId equals dst.Id
			join cb in mRepository.GetQueryable<User>().AsNoTracking() on t.CreatedByUserId equals cb.Id
			join rb in mRepository.GetQueryable<User>().AsNoTracking() on t.ReturnedByUserId equals (int?)rb.Id into returners
			from rb in returners.DefaultIfEmpty()
			select new OrgTransferDto
			{
				Id = t.Id,
				KindId = t.KindId,
				AssetId = t.AssetId,
				AssetCode = a == null ? null : a.AssetCode,
				UserId = t.UserId,
				UserDisplayName = pu == null ? null : pu.DisplayName,
				FromOrgUnitId = t.FromOrgUnitId,
				FromOrgUnitName = f == null ? null : f.Name,
				ToOrgUnitId = t.ToOrgUnitId,
				ToOrgUnitName = dst.Name,
				Until = t.Until,
				Reason = t.Reason,
				CreationDate = t.CreationDate,
				CreatedByUserId = t.CreatedByUserId,
				CreatedByName = cb.DisplayName,
				ReturnedDate = t.ReturnedDate,
				ReturnedByUserId = t.ReturnedByUserId,
				ReturnedByName = rb == null ? null : rb.DisplayName,
				IsOverdue = t.KindId == OrgTransferKind.Loan && t.ReturnedDate == null && t.Until != null && t.Until < today,
			};

		private readonly IRepository mRepository;
		private readonly IOrgAssetsService mOrgAssets;
		private readonly IOrgAssignmentsService mAssignments;
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
		private readonly ILogger<OrgTransfersService> mLogger;
	}
}
