using db_model.AccountManagement;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.Contacts;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>The account books a customer company is in.</summary>
	public static class CustomerBooks
	{
		public sealed record Book(int SellerCompanyId, string SellerName, bool TaxExempt);

		/// <summary>Oldest first (one query). Empty when the company is suspended, archived or the public company.</summary>
		public static async Task<List<Book>> ReadAsync(IRepository repository, int companyId, CancellationToken cancellationToken) =>
			await (from a in repository.GetQueryable<CompanyAccount>(a => a.CompanyId == companyId).AsNoTracking()
				   join b in repository.GetQueryable<Company>(b => b.Id == companyId && b.Id != CompanyConsts.PublicCompanyId && b.StatusId != CompanyStatus.Suspended && b.StatusId != CompanyStatus.Archived).AsNoTracking() on a.CompanyId equals b.Id
				   join s in repository.GetQueryable<Company>().AsNoTracking() on a.OwnerCompanyId equals s.Id
				   orderby a.Id
				   select new Book(s.Id, s.Name, a.TaxExempt)).ToListAsync(cancellationToken);
	}
}
