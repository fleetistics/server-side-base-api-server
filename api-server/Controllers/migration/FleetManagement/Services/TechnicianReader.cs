using db_model.FleetManagement;
using db_model.OrgStructure;
using db_model.UserManagement;
using db_model.Companies;
using exs.Database.Commons.Interfaces;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace api_server.FleetManagement
{
	public sealed record TechnicianPerson(int UserId, string Name, string? Email, string? Phone, int? DepotId, string? DepotName);

	/// <summary>Who is a technician, and which completed order counts for whom: read the same way by every part of Fleet ▸ Technicians.</summary>
	public static class TechnicianReader
	{
		/// <summary>The company's active members who hold the Organization role Technician at any unit, each once; the depot is the unit of the person's main row.</summary>
		public static async Task<List<TechnicianPerson>> TechniciansAsync(IRepository repository, int companyId, int? userId, CancellationToken cancellationToken, Func<IQueryable<User>, IQueryable<User>>? seen = null)
		{
			var members = repository.GetQueryable<User2Company>(m => m.CompanyId == companyId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).Select(m => m.UserId);
			var holders = repository.GetQueryable<User2OrgUnit>(r => r.CompanyId == companyId && r.OrgRoleId == OrgRole.Technician).Select(r => r.UserId);
			var query = repository.GetQueryable<User>(u => u.StatusId == UserStatus.Active && members.Contains(u.Id) && holders.Contains(u.Id));
			if (userId is { } one) query = query.Where(u => u.Id == one);
			if (seen != null) query = seen(query);
			var users = await query.AsNoTracking().Select(u => new { u.Id, u.DisplayName, u.Email, u.Phone }).ToListAsync(cancellationToken);
			if (users.Count == 0) return [];

			var ids = users.Select(u => u.Id).ToList();
			var units = repository.GetQueryable<OrgUnit>(o => o.CompanyId == companyId);
			var depots = (await (from r in repository.GetQueryable<User2OrgUnit>(r => r.CompanyId == companyId && r.IsMain && ids.Contains(r.UserId))
					join o in units on r.OrgUnitId equals o.Id
					select new { r.UserId, o.Id, o.Name }).AsNoTracking().ToListAsync(cancellationToken))
				.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => g.First());
			return users.Select(u =>
				{
					var depot = depots.GetValueOrDefault(u.Id);
					return new TechnicianPerson(u.Id, u.DisplayName.Trim(), u.Email?.Trim(), u.Phone?.Trim(), depot?.Id, depot?.Name);
				})
				.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.UserId).ToList();
		}

		/// <summary>The completed orders of the period (the shared reader of Fleet) with who they count for. Two queries, whatever the number of orders.</summary>
		public static async Task<List<CompletedOrder>> CompletedAsync(IRepository repository, int companyId, DateTime from, DateTime before, CancellationToken cancellationToken, Func<IQueryable<FleetWorkOrder>, IQueryable<FleetWorkOrder>>? seen = null)
		{
			var completed = (seen ?? (q => q))(FleetOrderReader.Completed(repository, companyId, from, before));
			var orders = await completed.Select(o => new
			{
				o.Id, o.CompanyAssetId, o.CategoryId, o.CreationDate, o.CompletedDate, o.AssigneeUserId, o.ActualParts, o.ActualLabor, o.ActualHours, o.EstimatedHours,
			}).ToListAsync(cancellationToken);
			var changes = (await (from c in repository.GetQueryable<FleetWorkOrderStatusChange>(c => c.ToStatusId == WorkOrderStatus.Completed)
					join o in completed on c.WorkOrderId equals o.Id
					select new CompletionChange(c.Id, c.WorkOrderId, c.ChangedDate, c.AssigneeUserId)).ToListAsync(cancellationToken))
				.ToLookup(c => c.WorkOrderId);
			return orders.Select(o => new CompletedOrder(o.Id, o.CompanyAssetId, o.CategoryId, o.CreationDate, o.CompletedDate!.Value,
				TechnicianReportMath.Credit(changes[o.Id], o.AssigneeUserId), o.ActualParts, o.ActualLabor, o.ActualHours, o.EstimatedHours)).ToList();
		}

		/// <summary>The names of people on the company's orders, also of those who are no longer members.</summary>
		public static async Task<Dictionary<int, string>> NamesAsync(IRepository repository, IReadOnlyCollection<int> userIds, CancellationToken cancellationToken) =>
			(await repository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking().Select(u => new { u.Id, u.DisplayName }).ToListAsync(cancellationToken))
				.ToDictionary(u => u.Id, u => u.DisplayName.Trim());

		/// <summary>All time, for the figures without a period.</summary>
		public static readonly DateTime Ever = new(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);
		public static readonly DateTime Never = new(9000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
	}
}
