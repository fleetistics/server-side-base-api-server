using db_model.DemoAccounts;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.DemoAccounts
{
	/// <summary>Which companies are demos. Nothing leaves a demo company, in any state: whoever sends without the request of a user asks here first.</summary>
	public static class DemoCompanies
	{
		public const string NothingSent = "Demo company: nothing is sent.";

		/// <summary>For use inside a query.</summary>
		public static IQueryable<int> Ids(IRepository repository) => repository.GetQueryable<DemoAccount>().Select(d => d.CompanyId);

		public static bool IsDemo(IRepository repository, int companyId) => repository.GetQueryable<DemoAccount>(d => d.CompanyId == companyId).Any();

		public static Task<bool> IsDemoAsync(IRepository repository, int companyId, CancellationToken cancellationToken) =>
			repository.GetQueryable<DemoAccount>(d => d.CompanyId == companyId).AnyAsync(cancellationToken);

		/// <summary>The demos among the companies of a batch.</summary>
		public static async Task<HashSet<int>> AmongAsync(IRepository repository, IReadOnlyCollection<int> companyIds, CancellationToken cancellationToken) =>
			(await repository.GetQueryable<DemoAccount>(d => companyIds.Contains(d.CompanyId)).Select(d => d.CompanyId).ToListAsync(cancellationToken)).ToHashSet();
	}
}
