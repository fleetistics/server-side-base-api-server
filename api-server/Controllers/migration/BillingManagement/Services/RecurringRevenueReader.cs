using db_model.BillingManagement;
using db_model.Companies;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>The seller's recurring revenue. Read by the Billing Dashboard and the Revenue Growth dashboard.</summary>
	public static class RecurringRevenueReader
	{
		public sealed record Product(int? ProductId, string Name, decimal Amount);
		public sealed record AccountMrr(int BuyerCompanyId, string Name, decimal Mrr);
		public sealed record AccountGrowth(int BuyerCompanyId, string Name, decimal Before, decimal Now);

		private static IQueryable<BillingRecurringCharge> Charges(IRepository repository, int sellerCompanyId) =>
			repository.GetQueryable<BillingRecurringCharge>(c => c.SellerCompanyId == sellerCompanyId).AsNoTracking();

		private static IQueryable<BillingRecurringCharge> Active(IRepository repository, int sellerCompanyId) => Charges(repository, sellerCompanyId).Where(PurchaseRules.ChargeIsActive);

		/// <summary>The monthly amount and the number of the active charges.</summary>
		public static async Task<(decimal Mrr, int Active)> MrrAsync(IRepository repository, int sellerCompanyId, CancellationToken cancellationToken)
		{
			var mrr = await Active(repository, sellerCompanyId).GroupBy(c => 1).Select(g => new { Mrr = g.Sum(c => c.MonthlyAmount), N = g.Count() }).FirstOrDefaultAsync(cancellationToken);
			return (mrr?.Mrr ?? 0m, mrr?.N ?? 0);
		}

		/// <summary>The charge months claimed by invoices that are not void, from the first to the last month.</summary>
		private static IQueryable<BillingRecurringChargeMonth> Invoiced(IRepository repository, int sellerCompanyId, DateOnly first, DateOnly last) =>
			from m in repository.GetQueryable<BillingRecurringChargeMonth>(m => m.Month >= first && m.Month <= last).AsNoTracking()
			join i in repository.GetQueryable<BillingDocument>(i => i.SellerCompanyId == sellerCompanyId && i.StatusId != BillingDocumentStatus.Void).AsNoTracking() on m.InvoiceId equals i.Id
			select m;

		/// <summary>The invoiced recurring amount per month; a month with none is missing.</summary>
		public static async Task<Dictionary<DateOnly, decimal>> TrendAsync(IRepository repository, int sellerCompanyId, DateOnly first, DateOnly last, CancellationToken cancellationToken)
		{
			var rows = await (from m in Invoiced(repository, sellerCompanyId, first, last)
							  join c in Charges(repository, sellerCompanyId) on m.ChargeId equals c.Id
							  group c by m.Month into g
							  select new { Month = g.Key, Amount = g.Sum(c => c.MonthlyAmount) }).ToListAsync(cancellationToken);
			return rows.ToDictionary(r => r.Month, r => r.Amount);
		}

		/// <summary>The invoiced recurring amount per buyer in two months, and only in those.</summary>
		public static async Task<List<(int BuyerCompanyId, DateOnly Month, decimal Amount)>> ByBuyerAsync(IRepository repository, int sellerCompanyId, DateOnly before, DateOnly now, CancellationToken cancellationToken)
		{
			var rows = await (from m in Invoiced(repository, sellerCompanyId, before, now).Where(m => m.Month == before || m.Month == now)
							  join c in Charges(repository, sellerCompanyId) on m.ChargeId equals c.Id
							  group c.MonthlyAmount by new { c.BuyerCompanyId, m.Month } into g
							  select new { g.Key.BuyerCompanyId, g.Key.Month, Amount = g.Sum() }).ToListAsync(cancellationToken);
			return rows.Select(r => (r.BuyerCompanyId, r.Month, r.Amount)).ToList();
		}

		/// <summary>This month's monthly amount by product under the products' current names, the five largest and "Other".</summary>
		public static async Task<List<Product>> ByProductAsync(IRepository repository, int sellerCompanyId, CancellationToken cancellationToken)
		{
			var byProduct = await Active(repository, sellerCompanyId).GroupBy(c => new { c.ProductId, c.Name }).Select(g => new { g.Key.ProductId, g.Key.Name, Amount = g.Sum(c => c.MonthlyAmount) }).ToListAsync(cancellationToken);
			var productIds = byProduct.Where(p => p.ProductId != null).Select(p => p.ProductId!.Value).Distinct().ToList();
			var names = productIds.Count == 0 ? [] : await repository.GetQueryable<db_model.BillingManagement.Product>(p => productIds.Contains(p.Id)).AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
			var slices = byProduct.GroupBy(p => p.ProductId != null ? (object)p.ProductId.Value : "n:" + p.Name)
				.Select(g => new Product(g.First().ProductId, g.First().ProductId is { } pid && names.TryGetValue(pid, out var n) ? n : g.First().Name, g.Sum(p => p.Amount)))
				.OrderByDescending(s => s.Amount).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
			return slices.Count <= 5 ? slices : slices.Take(5).Append(new Product(null, "Other", slices.Skip(5).Sum(s => s.Amount))).ToList();
		}

		/// <summary>The largest accounts by active monthly amount (names from the join, so ties break by name).</summary>
		public static async Task<List<AccountMrr>> TopAccountsAsync(IRepository repository, int sellerCompanyId, int count, CancellationToken cancellationToken)
		{
			var top = await (from c in Active(repository, sellerCompanyId)
							 join b in repository.GetQueryable<Company>().AsNoTracking() on c.BuyerCompanyId equals b.Id
							 group c by new { c.BuyerCompanyId, b.Name } into g
							 select new { g.Key.BuyerCompanyId, g.Key.Name, Mrr = g.Sum(c => c.MonthlyAmount) })
							.OrderByDescending(a => a.Mrr).ThenBy(a => a.Name).Take(count).ToListAsync(cancellationToken);
			return top.Select(a => new AccountMrr(a.BuyerCompanyId, a.Name, a.Mrr)).ToList();
		}

		/// <summary>The accounts with an invoiced amount in both months whose amount grew most, by share.</summary>
		public static async Task<List<AccountGrowth>> GrowthAsync(IRepository repository, int sellerCompanyId, DateOnly before, DateOnly now, int count, CancellationToken cancellationToken)
		{
			var rows = await (from m in Invoiced(repository, sellerCompanyId, before, now)
							  join c in Charges(repository, sellerCompanyId) on m.ChargeId equals c.Id
							  group c.MonthlyAmount by new { c.BuyerCompanyId, m.Month } into g
							  select new { g.Key.BuyerCompanyId, g.Key.Month, Amount = g.Sum() }).ToListAsync(cancellationToken);
			var grown = rows.GroupBy(r => r.BuyerCompanyId)
				.Select(g => (Id: g.Key, Before: g.Where(r => r.Month == before).Sum(r => r.Amount), Now: g.Where(r => r.Month == now).Sum(r => r.Amount)))
				.Where(a => a.Before > 0 && a.Now > a.Before).OrderByDescending(a => a.Now / a.Before).ThenByDescending(a => a.Now).Take(count).ToList();
			var ids = grown.Select(a => a.Id).ToList();
			var names = await repository.GetQueryable<Company>(c => ids.Contains(c.Id)).AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
			return grown.Select(a => new AccountGrowth(a.Id, names.GetValueOrDefault(a.Id) ?? "Unknown account", a.Before, a.Now)).ToList();
		}
	}
}
