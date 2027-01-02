using db_model.Assets;
using db_model.OrgStructure;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.OrgAssets
{
	/// <summary>An active loan: the asset on loan, the branch it is lent to and the return-by date.</summary>
	public sealed class ActiveLoanRow
	{
		public int AssetId { get; set; }
		public int ToOrgUnitId { get; set; }
		public string ToOrgUnitName { get; set; } = default!;
		public DateOnly Until { get; set; }
	}

	/// <summary>The result of <see cref="IOrgAssetsService.CheckBranchAsync"/>.</summary>
	public enum BranchCheck
	{
		/// <summary>The unit is a Branch or a Department of the company and may be used.</summary>
		Ok,
		/// <summary>No such unit in the company.</summary>
		NotFound,
		/// <summary>The unit's level is too high.</summary>
		NotBranch,
		/// <summary>The unit is a Branch but inactive (a new or changed branch must be active).</summary>
		Inactive,
	}

	/// <summary>
	/// Mixed area of organization units and assets: what needs both. Areas OrgStructure (unit list, delete, re-level) and Assets (the branch of an asset) call it; it calls no
	/// area service. It also owns the company's org write lock (<see cref="OrgWriteLock"/>), which every writer of the org tables and every asset write that changes the branch takes.
	/// </summary>
	public interface IOrgAssetsService
	{
		/// <summary>The ids of the company's units that hold at least one asset, as a query to join or use in a subquery (the unit list's "has assets" is one SQL statement).</summary>
		IQueryable<int> UnitIdsWithAssets(int companyId);

		/// <summary>True when at least one asset of the company is on the unit.</summary>
		Task<bool> UnitHasAssetsAsync(int companyId, int unitId, CancellationToken cancellationToken);

		/// <summary>The company's active loans (one row per asset on loan, with the borrowing branch and the return-by date), as a query to left-join to assets. The filtered unique index on org_transfer guarantees at most one row per asset.</summary>
		IQueryable<ActiveLoanRow> ActiveLoans(int companyId);

		/// <summary>True when the asset of the company has an active loan (a loan that has not been returned).</summary>
		Task<bool> AssetOnLoanAsync(int companyId, int assetId, CancellationToken cancellationToken);

		/// <summary>Whether the unit may be set on an asset or a stock record: a Branch or a Department of the company. <paramref name="mustBeActive"/> is true for a new or changed branch (an unchanged inactive branch may stay). Transfers and loans pass <paramref name="branchOnly"/>.</summary>
		Task<BranchCheck> CheckBranchAsync(int companyId, int unitId, bool mustBeActive, CancellationToken cancellationToken, bool branchOnly = false);

		/// <summary>Runs <paramref name="work"/> under the company's org write lock in one transaction, committed only when it returns true. See <see cref="OrgWriteLock"/>.</summary>
		Task RunUnderOrgLockAsync(int companyId, Func<Task<bool>> work, CancellationToken cancellationToken);
	}

	public sealed class OrgAssetsService : IOrgAssetsService
	{
		private readonly IRepository mRepository;

		public OrgAssetsService(IRepository repository)
		{
			mRepository = repository;
		}

		public IQueryable<int> UnitIdsWithAssets(int companyId) =>
			mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.OrgUnitId != null).AsNoTracking().Select(a => a.OrgUnitId!.Value);

		public Task<bool> UnitHasAssetsAsync(int companyId, int unitId, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.OrgUnitId == unitId).AsNoTracking().AnyAsync(cancellationToken);

		public IQueryable<ActiveLoanRow> ActiveLoans(int companyId) =>
			from t in mRepository.GetQueryable<OrgTransfer>(t => t.CompanyId == companyId && t.KindId == OrgTransferKind.Loan && t.ReturnedDate == null && t.AssetId != null).AsNoTracking()
			join u in mRepository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).AsNoTracking() on t.ToOrgUnitId equals u.Id
			select new ActiveLoanRow { AssetId = t.AssetId!.Value, ToOrgUnitId = t.ToOrgUnitId, ToOrgUnitName = u.Name, Until = t.Until!.Value };

		public Task<bool> AssetOnLoanAsync(int companyId, int assetId, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<OrgTransfer>(t => t.CompanyId == companyId && t.AssetId == assetId && t.KindId == OrgTransferKind.Loan && t.ReturnedDate == null).AsNoTracking().AnyAsync(cancellationToken);

		public async Task<BranchCheck> CheckBranchAsync(int companyId, int unitId, bool mustBeActive, CancellationToken cancellationToken, bool branchOnly = false)
		{
			var unit = await mRepository.GetQueryable<OrgUnit>(u => u.Id == unitId && u.CompanyId == companyId).AsNoTracking()
				.Select(u => new { u.OrgUnitLevelId, u.IsActive }).FirstOrDefaultAsync(cancellationToken);
			if (unit == null) return BranchCheck.NotFound;
			if (unit.OrgUnitLevelId != OrgUnitLevel.Branch && (branchOnly || unit.OrgUnitLevelId != OrgUnitLevel.Department)) return BranchCheck.NotBranch;
			if (mustBeActive && !unit.IsActive) return BranchCheck.Inactive;
			return BranchCheck.Ok;
		}

		public Task RunUnderOrgLockAsync(int companyId, Func<Task<bool>> work, CancellationToken cancellationToken) =>
			OrgWriteLock.RunAsync(mRepository, companyId, work, cancellationToken);
	}
}
