using api_server.CompanySettings;
using db_model.BillingManagement;
using db_model.Contacts;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>
	/// Since when a company is a seller's customer: the earliest of the day the contact link was made (seller's zone), the first order and the first invoice the buyer can see.
	/// Shared by the buyer's account page and the seller's Accounts list, so both show the same date. Three grouped reads, whatever the number of companies.
	/// </summary>
	public static class CustomerSince
	{
		public static async Task<Dictionary<int, DateOnly>> ReadAsync(IRepository repository, int sellerId, string zone, IReadOnlyCollection<int> companyIds, CancellationToken cancellationToken)
		{
			if (companyIds.Count == 0) return [];
			var linked = await repository.GetQueryable<CompanyContact>(l => l.OwnerCompanyId == sellerId && companyIds.Contains(l.ContactCompanyId)).AsNoTracking()
				.GroupBy(l => l.ContactCompanyId).Select(g => new { Id = g.Key, At = g.Min(l => l.CreationDate) }).ToListAsync(cancellationToken);
			var documents = repository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == sellerId && companyIds.Contains(d.BuyerCompanyId)).AsNoTracking();
			var orders = await documents.Where(PurchaseRules.OrderVisible).GroupBy(d => d.BuyerCompanyId).Select(g => new { Id = g.Key, Day = g.Min(d => d.IssueDate) }).ToListAsync(cancellationToken);
			var invoices = await documents.Where(PurchaseRules.InvoiceVisible).GroupBy(d => d.BuyerCompanyId).Select(g => new { Id = g.Key, Day = g.Min(d => d.IssueDate) }).ToListAsync(cancellationToken);
			return linked.Select(l => (l.Id, Day: CompanyToday.DateOf(zone, l.At))).Concat(orders.Select(o => (o.Id, o.Day))).Concat(invoices.Select(i => (i.Id, i.Day)))
				.GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.Min(x => x.Day));
		}
	}
}
