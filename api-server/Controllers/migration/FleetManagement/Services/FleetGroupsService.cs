using db_model.Assets;
using db_model.FleetManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.FleetManagement
{
	public enum FleetGroupOutcome
	{
		Done,
		/// <summary>There is no such group in the caller's company.</summary>
		FleetGroupNotFound,
		/// <summary>There is no such asset in the caller's company.</summary>
		AssetNotFound,
		/// <summary>Someone else changed the group while it was being saved.</summary>
		FleetGroupChanged,
	}

	public sealed record FleetGroupResult(FleetGroupOutcome Outcome, FleetGroupDto? Value = null);

	public interface IFleetGroupsService
	{
		/// <summary>The company's groups by id, each with its asset ids.</summary>
		Task<List<FleetGroupDto>> ListAsync(int companyId, int userId, CancellationToken cancellationToken);

		/// <summary>Never fails for a valid body. A repeat is caught by the idempotency filter, not here.</summary>
		Task<FleetGroupDto> CreateAsync(int companyId, FleetGroupCreateDto request, CancellationToken cancellationToken);

		/// <summary>FleetGroupNotFound or FleetGroupChanged on failure. An empty body answers the unchanged group and writes nothing.</summary>
		Task<FleetGroupResult> PatchAsync(int companyId, int userId, int groupId, FleetGroupPatchDto request, CancellationToken cancellationToken);

		/// <summary>FleetGroupNotFound (also a repeated delete). The assets of the group become unassigned in the same statement.</summary>
		Task<FleetGroupOutcome> DeleteAsync(int companyId, int userId, int groupId, CancellationToken cancellationToken);

		/// <summary>Puts the asset in the group, taking it out of any other. FleetGroupNotFound or AssetNotFound on failure; Done when it is already there.</summary>
		Task<FleetGroupOutcome> AssignAsync(int companyId, int userId, int groupId, int assetId, CancellationToken cancellationToken);

		/// <summary>Takes the asset out of its group. AssetNotFound on failure; Done when it is in none.</summary>
		Task<FleetGroupOutcome> UnassignAsync(int companyId, int userId, int assetId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The asset groups of a company. An asset is in at most one group (unique index), so the last move wins when two users move it.
	/// A Sold asset keeps its assignment; the portal hides it, as everywhere else.
	/// </summary>
	public sealed class FleetGroupsService : IFleetGroupsService
	{
		public FleetGroupsService(IRepository repository, api_server.OrgAccess.IOrgAccessService access)
		{
			mAccess = access;
			mRepository = repository;
		}

		public async Task<List<FleetGroupDto>> ListAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var groups = await mAccess.Groups(reach, mRepository.GetQueryable<FleetGroup>(g => g.CompanyId == companyId)).AsNoTracking().OrderBy(g => g.Id).ToListAsync(cancellationToken);
			var linked = mRepository.GetQueryable<FleetGroup2CompanyAsset>().AsNoTracking();
			if (!reach.IsAll)
			{
				var vehicles = mAccess.VehicleIds(reach);
				linked = linked.Where(l => vehicles.Contains(l.CompanyAssetId));
			}
			var links = await (from l in linked
					join g in mRepository.GetQueryable<FleetGroup>(g => g.CompanyId == companyId).AsNoTracking() on l.FleetGroupId equals g.Id
					orderby l.CompanyAssetId
					select new { l.FleetGroupId, l.CompanyAssetId })
				.ToListAsync(cancellationToken);
			var assets = links.ToLookup(l => l.FleetGroupId, l => l.CompanyAssetId);
			return groups.Select(g => ToDto(g, assets[g.Id])).ToList();
		}

		public async Task<FleetGroupDto> CreateAsync(int companyId, FleetGroupCreateDto request, CancellationToken cancellationToken)
		{
			var row = new FleetGroup
			{
				CompanyId = companyId,
				Name = request.Name!.Trim(),
				Description = Optional(request.Description),
				Color = request.Color ?? FleetGroupColors.Blue,
			};
			mRepository.Create(row);
			await mRepository.SaveAsync(cancellationToken);
			return ToDto(row, []);
		}

		public async Task<FleetGroupResult> PatchAsync(int companyId, int userId, int groupId, FleetGroupPatchDto request, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var row = await mAccess.Groups(reach, mRepository.GetQueryable<FleetGroup>(g => g.Id == groupId && g.CompanyId == companyId)).AsTracking().SingleOrDefaultAsync(cancellationToken);
			if (row == null) return new(FleetGroupOutcome.FleetGroupNotFound);

			// A value equal to the stored one is not a change, so EF issues no UPDATE.
			if (request.Name.IsSet) row.Name = request.Name.Value!.Trim();
			if (request.Description.IsSet) row.Description = Optional(request.Description.Value);
			if (request.Color.IsSet) row.Color = request.Color.Value!;
			try
			{
				await mRepository.SaveAsync(cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return new(FleetGroupOutcome.FleetGroupChanged);
			}
			var kept = mRepository.GetQueryable<FleetGroup2CompanyAsset>(l => l.FleetGroupId == groupId).AsNoTracking();
			if (!reach.IsAll)
			{
				var vehicles = mAccess.VehicleIds(reach);
				kept = kept.Where(l => vehicles.Contains(l.CompanyAssetId));
			}
			var assets = await kept
				.OrderBy(l => l.CompanyAssetId).Select(l => l.CompanyAssetId).ToListAsync(cancellationToken);
			return new(FleetGroupOutcome.Done, ToDto(row, assets));
		}

		public async Task<FleetGroupOutcome> DeleteAsync(int companyId, int userId, int groupId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			if (!reach.IsAll)
			{
				if (!await mAccess.Groups(reach, mRepository.GetQueryable<FleetGroup>(g => g.Id == groupId && g.CompanyId == companyId)).AnyAsync(cancellationToken))
					return FleetGroupOutcome.FleetGroupNotFound;
				// A group shared with other levels keeps their assets: only the caller's leave it, and it stays for the others.
				var vehicles = mAccess.VehicleIds(reach);
				await mRepository.GetQueryable<FleetGroup2CompanyAsset>(l => l.FleetGroupId == groupId).Where(l => vehicles.Contains(l.CompanyAssetId)).ExecuteDeleteAsync(cancellationToken);
				if (await mRepository.GetQueryable<FleetGroup2CompanyAsset>(l => l.FleetGroupId == groupId).AnyAsync(cancellationToken)) return FleetGroupOutcome.Done;
			}
			var deleted = await mRepository.GetQueryable<FleetGroup>(g => g.Id == groupId && g.CompanyId == companyId).ExecuteDeleteAsync(cancellationToken);
			return deleted == 0 ? FleetGroupOutcome.FleetGroupNotFound : FleetGroupOutcome.Done;
		}

		public async Task<FleetGroupOutcome> AssignAsync(int companyId, int userId, int groupId, int assetId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			if (!await mAccess.SeesVehicleAsync(reach, assetId, cancellationToken)) return FleetGroupOutcome.AssetNotFound;
			if (!reach.IsAll && !await mAccess.Groups(reach, mRepository.GetQueryable<FleetGroup>(g => g.Id == groupId && g.CompanyId == companyId)).AnyAsync(cancellationToken))
				return FleetGroupOutcome.FleetGroupNotFound;
			int affected;
			try
			{
				// One statement: it inserts or moves only when the group and the asset are both the company's.
				affected = await mRepository.DbContext.Database.ExecuteSqlInterpolatedAsync($"""
					INSERT INTO fleet_group2company_asset ("FleetGroupId", "CompanyAssetId")
					SELECT g."Id", a."Id" FROM fleet_group g, asset_company_asset a
					WHERE g."Id" = {groupId} AND g."CompanyId" = {companyId} AND a."Id" = {assetId} AND a."CompanyId" = {companyId}
					ON CONFLICT ("CompanyAssetId") DO UPDATE SET "FleetGroupId" = EXCLUDED."FleetGroupId"
					""", cancellationToken);
			}
			// The group was deleted between the statement's read and its write.
			catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
			{
				return FleetGroupOutcome.FleetGroupNotFound;
			}
			if (affected > 0) return FleetGroupOutcome.Done;
			return await mRepository.GetQueryable<FleetGroup>(g => g.Id == groupId && g.CompanyId == companyId).AnyAsync(cancellationToken)
				? FleetGroupOutcome.AssetNotFound
				: FleetGroupOutcome.FleetGroupNotFound;
		}

		public async Task<FleetGroupOutcome> UnassignAsync(int companyId, int userId, int assetId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			if (!await mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.Id == assetId && a.CompanyId == companyId)).AnyAsync(cancellationToken))
				return FleetGroupOutcome.AssetNotFound;
			await mRepository.GetQueryable<FleetGroup2CompanyAsset>(l => l.CompanyAssetId == assetId).ExecuteDeleteAsync(cancellationToken);
			return FleetGroupOutcome.Done;
		}

		private static string? Optional(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

		private static FleetGroupDto ToDto(FleetGroup g, IEnumerable<int> assetIds) => new()
		{
			Id = g.Id, Name = g.Name, Description = g.Description, Color = g.Color, AssetIds = assetIds.ToList(),
		};

		private readonly IRepository mRepository;
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;
	}
}
