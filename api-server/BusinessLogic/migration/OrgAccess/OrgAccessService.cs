using System.Linq.Expressions;
using db_model.Assets;
using db_model.FleetManagement;
using db_model.OrgStructure;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.OrgAccess
{
	/// <summary>
	/// The one rule of "people see their organization level and below". Every read and write of vehicles, people or records with a unit asks it; no service writes its own
	/// condition. The conditions are parts of the query, so lists, totals and pages are filtered before they are counted. A failed read of the level fails the request:
	/// it never answers with everything.
	/// </summary>
	public interface IOrgAccessService
	{
		/// <summary>The reach of a person in a company, read once per request.</summary>
		Task<OrgReach> ReachAsync(int companyId, int userId, CancellationToken cancellationToken);

		/// <summary>
		/// For the rest of the request the caller sees only this unit and everything below it, also not their own records elsewhere: the level picker of a report.
		/// False for a unit the caller does not reach.
		/// </summary>
		Task<bool> NarrowAsync(int companyId, int userId, int unitId, CancellationToken cancellationToken);

		/// <summary>The assets the reach sees: on one of its units, or on loan now to one of them.</summary>
		IQueryable<CompanyAsset> Vehicles(OrgReach reach, IQueryable<CompanyAsset> assets);

		/// <summary>The ids of the assets the reach sees, as a subquery.</summary>
		IQueryable<int> VehicleIds(OrgReach reach);

		/// <summary>The GPS devices held by an asset the reach sees, as a subquery. A device without an asset is not among them.</summary>
		IQueryable<int> DeviceIds(OrgReach reach);

		/// <summary>The asset groups the reach sees: with an asset it sees, or with no asset at all.</summary>
		IQueryable<FleetGroup> Groups(OrgReach reach, IQueryable<FleetGroup> groups);

		/// <summary>The ids of the users whose main unit the reach has, as a subquery. The caller is not in it unless their main unit is.</summary>
		IQueryable<int> PersonIds(OrgReach reach);

		/// <summary>Rows of people: the main unit is in reach, or the row is the caller.</summary>
		IQueryable<T> People<T>(OrgReach reach, IQueryable<T> rows, Expression<Func<T, int?>> userId);

		/// <summary>
		/// Records with a vehicle and or a person. With a vehicle the vehicle decides, without one the person; without both the record is hidden from a limited person.
		/// The caller's own records (<paramref name="userId"/> or <paramref name="ownerId"/>) are always visible.
		/// </summary>
		IQueryable<T> Records<T>(OrgReach reach, IQueryable<T> rows, Expression<Func<T, int?>> assetId, Expression<Func<T, int?>>? userId = null, Expression<Func<T, int?>>? ownerId = null);

		/// <summary>Records that carry a unit. Without a unit they are only for people who are not limited.</summary>
		IQueryable<T> OnUnits<T>(OrgReach reach, IQueryable<T> rows, Expression<Func<T, int?>> unitId);

		Task<bool> SeesVehicleAsync(OrgReach reach, int assetId, CancellationToken cancellationToken);
		Task<bool> SeesPersonAsync(OrgReach reach, int userId, CancellationToken cancellationToken);

		/// <summary>False when one of the ids is outside: a batch is refused as a whole.</summary>
		Task<bool> SeesAllVehiclesAsync(OrgReach reach, IReadOnlyCollection<int> assetIds, CancellationToken cancellationToken);
		Task<bool> SeesAllPeopleAsync(OrgReach reach, IReadOnlyCollection<int> userIds, CancellationToken cancellationToken);
	}

	public sealed class OrgAccessService(IRepository repository, IConfiguration configuration) : IOrgAccessService
	{
		private readonly Dictionary<(int CompanyId, int UserId), OrgReach> mReach = [];
		private readonly int[] mSuperUserIds = configuration.GetSection(Controllers.Menu.Services.MenuService.SuperUserIdsKey).Get<int[]>() ?? [];

		public async Task<OrgReach> ReachAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			if (mReach.TryGetValue((companyId, userId), out var known)) return known;
			return mReach[(companyId, userId)] = await ReadAsync(companyId, userId, cancellationToken);
		}

		public async Task<bool> NarrowAsync(int companyId, int userId, int unitId, CancellationToken cancellationToken)
		{
			var reach = await ReachAsync(companyId, userId, cancellationToken);
			var units = await repository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).AsNoTracking().Select(u => new { u.Id, u.ParentId, u.OrgUnitLevelId }).ToListAsync(cancellationToken);
			var unit = units.FirstOrDefault(u => u.Id == unitId);
			if (unit == null || !reach.SeesUnit(unitId)) return false;
			// Corporate is everything the caller has already.
			if (unit.OrgUnitLevelId == OrgUnitLevel.Corporate) return true;
			var byParent = units.Where(u => u.ParentId != null).ToLookup(u => u.ParentId!.Value, u => u.Id);
			var reached = new HashSet<int>();
			var queue = new Queue<int>([unitId]);
			while (queue.Count > 0)
			{
				var id = queue.Dequeue();
				if (!reached.Add(id)) continue;
				foreach (var child in byParent[id]) queue.Enqueue(child);
			}
			mReach[(companyId, userId)] = OrgReach.Units(companyId, 0, reached);
			return true;
		}

		private async Task<OrgReach> ReadAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var limited = await repository.GetQueryable<OrgSettings>(s => s.CompanyId == companyId).AsNoTracking().Select(s => s.LimitToLevel).FirstOrDefaultAsync(cancellationToken);
			if (!limited || mSuperUserIds.Contains(userId)) return OrgReach.All(companyId, userId);
			var own = await repository.GetQueryable<User2OrgUnit>(a => a.CompanyId == companyId && a.UserId == userId).AsNoTracking().Select(a => a.OrgUnitId).ToListAsync(cancellationToken);
			if (own.Count == 0) return OrgReach.All(companyId, userId);
			var units = await repository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).AsNoTracking().Select(u => new { u.Id, u.ParentId, u.OrgUnitLevelId }).ToListAsync(cancellationToken);
			if (units.Any(u => u.OrgUnitLevelId == OrgUnitLevel.Corporate && own.Contains(u.Id))) return OrgReach.All(companyId, userId);
			var byParent = units.Where(u => u.ParentId != null).ToLookup(u => u.ParentId!.Value, u => u.Id);
			var reached = new HashSet<int>();
			var queue = new Queue<int>(own);
			while (queue.Count > 0)
			{
				var id = queue.Dequeue();
				if (!reached.Add(id)) continue;
				foreach (var child in byParent[id]) queue.Enqueue(child);
			}
			return OrgReach.Units(companyId, userId, reached);
		}

		public IQueryable<CompanyAsset> Vehicles(OrgReach reach, IQueryable<CompanyAsset> assets)
		{
			if (reach.UnitIds is not { } units) return assets;
			var companyId = reach.CompanyId;
			var loans = repository.GetQueryable<OrgTransfer>(t => t.CompanyId == companyId && t.KindId == OrgTransferKind.Loan && t.ReturnedDate == null && t.AssetId != null).AsNoTracking();
			return assets.Where(a => (a.OrgUnitId != null && units.Contains(a.OrgUnitId.Value)) || loans.Any(t => t.AssetId == a.Id && units.Contains(t.ToOrgUnitId)));
		}

		public IQueryable<int> VehicleIds(OrgReach reach)
		{
			var companyId = reach.CompanyId;
			return Vehicles(reach, repository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId).AsNoTracking()).Select(a => a.Id);
		}

		public IQueryable<int> DeviceIds(OrgReach reach)
		{
			var companyId = reach.CompanyId;
			return Vehicles(reach, repository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.GpsDeviceId != null).AsNoTracking()).Select(a => a.GpsDeviceId!.Value);
		}

		public IQueryable<FleetGroup> Groups(OrgReach reach, IQueryable<FleetGroup> groups)
		{
			if (reach.IsAll) return groups;
			var vehicles = VehicleIds(reach);
			var links = repository.GetQueryable<FleetGroup2CompanyAsset>(l => l.CompanyAssetId > 0).AsNoTracking();
			return groups.Where(g => !links.Any(l => l.FleetGroupId == g.Id) || links.Any(l => l.FleetGroupId == g.Id && vehicles.Contains(l.CompanyAssetId)));
		}

		public IQueryable<int> PersonIds(OrgReach reach)
		{
			var companyId = reach.CompanyId;
			var rows = repository.GetQueryable<User2OrgUnit>(a => a.CompanyId == companyId && a.IsMain).AsNoTracking();
			if (reach.UnitIds is { } units) rows = rows.Where(a => units.Contains(a.OrgUnitId));
			return rows.Select(a => a.UserId);
		}

		public IQueryable<T> People<T>(OrgReach reach, IQueryable<T> rows, Expression<Func<T, int?>> userId)
		{
			if (reach.IsAll) return rows;
			var me = reach.UserId;
			var persons = PersonIds(reach);
			Expression<Func<int?, bool>> visible = id => id != null && (id == me || persons.Contains(id.Value));
			return rows.Where(Expression.Lambda<Func<T, bool>>(On(visible, userId.Body), userId.Parameters));
		}

		public IQueryable<T> Records<T>(OrgReach reach, IQueryable<T> rows, Expression<Func<T, int?>> assetId, Expression<Func<T, int?>>? userId = null, Expression<Func<T, int?>>? ownerId = null)
		{
			if (reach.IsAll) return rows;
			var me = reach.UserId;
			var vehicles = VehicleIds(reach);
			var persons = PersonIds(reach);
			var row = assetId.Parameters[0];
			Expression<Func<int?, bool>> vehicle = id => id != null && vehicles.Contains(id.Value);
			var body = On(vehicle, assetId.Body);
			if (userId != null)
			{
				var person = new Swap(userId.Parameters[0], row).Visit(userId.Body);
				Expression<Func<int?, bool>> mine = id => id == me;
				Expression<Func<int?, bool>> theirs = id => id != null && persons.Contains(id.Value);
				Expression<Func<int?, bool>> none = id => id == null;
				body = Expression.OrElse(Expression.OrElse(body, On(mine, person)), Expression.AndAlso(On(none, assetId.Body), On(theirs, person)));
			}
			if (ownerId != null)
			{
				Expression<Func<int?, bool>> mine = id => id == me;
				body = Expression.OrElse(body, On(mine, new Swap(ownerId.Parameters[0], row).Visit(ownerId.Body)));
			}
			return rows.Where(Expression.Lambda<Func<T, bool>>(body, row));
		}

		public IQueryable<T> OnUnits<T>(OrgReach reach, IQueryable<T> rows, Expression<Func<T, int?>> unitId)
		{
			if (reach.UnitIds is not { } units) return rows;
			Expression<Func<int?, bool>> visible = id => id != null && units.Contains(id.Value);
			return rows.Where(Expression.Lambda<Func<T, bool>>(On(visible, unitId.Body), unitId.Parameters));
		}

		public async Task<bool> SeesVehicleAsync(OrgReach reach, int assetId, CancellationToken cancellationToken) =>
			reach.IsAll || await VehicleIds(reach).AnyAsync(id => id == assetId, cancellationToken);

		public async Task<bool> SeesPersonAsync(OrgReach reach, int userId, CancellationToken cancellationToken) =>
			reach.IsAll || userId == reach.UserId || await PersonIds(reach).AnyAsync(id => id == userId, cancellationToken);

		public async Task<bool> SeesAllVehiclesAsync(OrgReach reach, IReadOnlyCollection<int> assetIds, CancellationToken cancellationToken)
		{
			if (reach.IsAll) return true;
			var ids = assetIds.Distinct().ToList();
			return await VehicleIds(reach).CountAsync(id => ids.Contains(id), cancellationToken) == ids.Count;
		}

		public async Task<bool> SeesAllPeopleAsync(OrgReach reach, IReadOnlyCollection<int> userIds, CancellationToken cancellationToken)
		{
			if (reach.IsAll) return true;
			var ids = userIds.Where(id => id != reach.UserId).Distinct().ToList();
			return await PersonIds(reach).Where(id => ids.Contains(id)).Distinct().CountAsync(cancellationToken) == ids.Count;
		}

		/// <summary>The body of a condition over an id, applied to the id expression of a row.</summary>
		private static Expression On(Expression<Func<int?, bool>> condition, Expression id) => new Swap(condition.Parameters[0], id).Visit(condition.Body);

		private sealed class Swap(ParameterExpression from, Expression to) : ExpressionVisitor
		{
			protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
		}
	}
}
