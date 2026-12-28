using db_model.FleetManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FleetManagement
{
	/// <summary>What Fleet > Maintenance and the reports read from the orders alike.</summary>
	public static class FleetOrderReader
	{
		/// <summary>The company's orders completed from the first instant to before the second, with or without actual costs.</summary>
		public static IQueryable<FleetWorkOrder> Completed(IRepository repository, int companyId, DateTime from, DateTime before) =>
			repository.GetQueryable<FleetWorkOrder>(o => o.CompanyId == companyId && o.CompletedDate >= from && o.CompletedDate < before).AsNoTracking();

		/// <summary>Those of them that have an actual cost: parts, labor or both.</summary>
		public static IQueryable<FleetWorkOrder> CompletedWithCost(IRepository repository, int companyId, DateTime from, DateTime before) =>
			Completed(repository, companyId, from, before).Where(o => o.ActualParts != null || o.ActualLabor != null);
	}
}
