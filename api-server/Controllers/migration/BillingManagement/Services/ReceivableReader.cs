using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>What a seller is owed and what it has invoiced. Read by the A/R aging report and the Financial dashboard.</summary>
	public static class ReceivableReader
	{
		public sealed record Account(int BuyerCompanyId, decimal Total, decimal PastDue, decimal First, decimal Second, decimal Third, decimal Older);

		/// <summary>The open invoices of the Invoices page per account, by how long past due (the limits of <see cref="DocumentRules"/>).</summary>
		public static async Task<List<Account>> AgingAsync(IRepository repository, int sellerCompanyId, DateOnly today, CancellationToken cancellationToken)
		{
			var first = today.AddDays(-DocumentRules.AgeFirstDays);
			var second = today.AddDays(-DocumentRules.AgeSecondDays);
			var third = today.AddDays(-DocumentRules.AgeThirdDays);
			var accounts = await BillingBalanceReader.Open(repository.GetQueryable<BillingDocument>().AsNoTracking(), sellerCompanyId)
				.GroupBy(d => d.BuyerCompanyId).Select(g => new
				{
					g.Key,
					Total = g.Sum(d => d.Total - d.PaidAmount - d.WrittenOffAmount),
					PastDue = g.Sum(d => d.DueDate < today ? d.Total - d.PaidAmount - d.WrittenOffAmount : 0m),
					First = g.Sum(d => d.DueDate < today && d.DueDate >= first ? d.Total - d.PaidAmount - d.WrittenOffAmount : 0m),
					Second = g.Sum(d => d.DueDate < first && d.DueDate >= second ? d.Total - d.PaidAmount - d.WrittenOffAmount : 0m),
					Third = g.Sum(d => d.DueDate < second && d.DueDate >= third ? d.Total - d.PaidAmount - d.WrittenOffAmount : 0m),
					Older = g.Sum(d => d.DueDate < third ? d.Total - d.PaidAmount - d.WrittenOffAmount : 0m),
				}).ToListAsync(cancellationToken);
			return accounts.Select(a => new Account(a.Key, a.Total, a.PastDue, a.First, a.Second, a.Third, a.Older)).ToList();
		}

		/// <summary>"Billed" of the Invoices page (issued and closed invoices) by the month of the issue date, from <paramref name="from"/> to before <paramref name="before"/>.</summary>
		public static async Task<Dictionary<DateOnly, decimal>> InvoicedByMonthAsync(IRepository repository, int sellerCompanyId, DateOnly from, DateOnly before, CancellationToken cancellationToken)
		{
			var sums = await repository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == sellerCompanyId && d.DocumentTypeId == BillingDocumentType.Invoice).AsNoTracking()
				.Where(d => (d.StatusId == BillingDocumentStatus.Issued || d.StatusId == BillingDocumentStatus.Closed) && d.IssueDate >= from && d.IssueDate < before)
				.GroupBy(d => new { d.IssueDate.Year, d.IssueDate.Month }).Select(g => new { g.Key.Year, g.Key.Month, Total = g.Sum(d => d.Total) }).ToListAsync(cancellationToken);
			return sums.ToDictionary(s => new DateOnly(s.Year, s.Month, 1), s => s.Total);
		}
	}
}
