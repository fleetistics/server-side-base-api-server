using api_server.OrgAccess;
using db_model.FleetManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FleetManagement
{
	/// <summary>The organization level rule for expenses, which can name several assets. Shared by the expense and its files.</summary>
	public static class ExpenseReach
	{
		/// <summary>The asset links whose asset the reach sees.</summary>
		public static IQueryable<FleetExpenseAsset> SeenLinks(IRepository repository, IOrgAccessService access, OrgReach reach)
		{
			var links = repository.GetQueryable<FleetExpenseAsset>().AsNoTracking();
			if (reach.IsAll) return links;
			var vehicles = access.VehicleIds(reach);
			return links.Where(l => vehicles.Contains(l.CompanyAssetId));
		}

		/// <summary>An expense is seen through one of its assets; without assets through the person who logged it. The caller's own are always seen.</summary>
		public static IQueryable<FleetExpense> Seen(IRepository repository, IOrgAccessService access, OrgReach reach, IQueryable<FleetExpense> expenses) =>
			Seen(access, reach, expenses, repository.GetQueryable<FleetExpenseAsset>().AsNoTracking());

		/// <summary>The same rule with the asset links given: a save asks it about the links it would leave.</summary>
		public static IQueryable<FleetExpense> Seen(IOrgAccessService access, OrgReach reach, IQueryable<FleetExpense> expenses, IQueryable<FleetExpenseAsset> links)
		{
			if (reach.IsAll) return expenses;
			var me = reach.UserId;
			var persons = access.PersonIds(reach);
			var vehicles = access.VehicleIds(reach);
			var seen = links.Where(l => vehicles.Contains(l.CompanyAssetId));
			return expenses.Where(e => e.CreatedByUserId == me || seen.Any(l => l.ExpenseId == e.Id)
				|| (!links.Any(l => l.ExpenseId == e.Id) && persons.Contains(e.CreatedByUserId)));
		}
	}
}
