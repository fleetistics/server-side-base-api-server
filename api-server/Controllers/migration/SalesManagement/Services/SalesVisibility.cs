using db_model.Contacts;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.SalesManagement
{
	/// <summary>The one place of the Contacts privacy rule for Sales: a company is the caller's when a CompanyContact link of the caller's company exists that is company-wide or private to the caller.</summary>
	public static class SalesVisibility
	{
		public static IQueryable<CompanyContact> Links(IRepository repository, int ownerCompanyId, int userId) =>
			repository.GetQueryable<CompanyContact>(c => c.OwnerCompanyId == ownerCompanyId && (c.OwnerUserId == null || c.OwnerUserId == userId)).AsNoTracking();
	}
}
