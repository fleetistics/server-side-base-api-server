using api_server.AccountManagement;
using api_server.CompanySettings;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Contacts;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface IPaymentIssuesService
	{
		/// <summary>The seller's accounts with past due invoices. Empty for a company that sells nothing and for the public company.</summary>
		Task<PaymentIssuesDto> GetAsync(int companyId, PaymentIssuesQuery query, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Payment Issues: there is no card processor and no dunning in stage 1, so an issue is derived on read: an account with past due above 0. One grouped read over <see cref="BillingBalanceReader.PastDue"/>
	/// (the same predicate as the Accounts list and the dashboard), then one read of the companies in it. Stage, search and sort run in memory (one row per account).
	/// </summary>
	public sealed class PaymentIssuesService : IPaymentIssuesService
	{
		public PaymentIssuesService(IRepository repository, ICompanySettingsService settings, TimeProvider time)
		{
			mRepository = repository;
			mSettings = settings;
			mTime = time;
		}

		public async Task<PaymentIssuesDto> GetAsync(int companyId, PaymentIssuesQuery query, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId)
				return new PaymentIssuesDto { Today = DateOnly.FromDateTime(mTime.GetUtcNow().UtcDateTime), Items = [], Summary = new PaymentIssuesSummaryDto { OpenIssues = 0, PastDueTotal = 0m, Critical = 0, SuspendedWithBalance = 0 } };
			var today = CompanyToday.In(await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken), mTime.GetUtcNow(), out _);
			// Query 2: past due by buyer.
			var groups = await BillingBalanceReader.PastDue(mRepository.GetQueryable<BillingDocument>().AsNoTracking(), companyId, today).GroupBy(d => d.BuyerCompanyId)
				.Select(g => new { BuyerCompanyId = g.Key, N = g.Count(), Amount = g.Sum(d => d.Total - d.PaidAmount - d.WrittenOffAmount), Oldest = g.Min(d => d.DueDate) }).ToListAsync(cancellationToken);
			var ids = groups.Select(g => g.BuyerCompanyId).ToList();
			// Query 3: the companies' names, status and stored account number.
			var companies = ids.Count == 0 ? [] : await (from c in mRepository.GetQueryable<Company>(c => ids.Contains(c.Id)).AsNoTracking()
														 join i0 in mRepository.GetQueryable<CompanyInfo>().AsNoTracking() on c.Id equals i0.CompanyId into infos
														 from i in infos.DefaultIfEmpty()
														 select new { c.Id, c.Name, c.StatusId, Stored = i == null ? null : i.AccountNumber }).ToDictionaryAsync(c => c.Id, cancellationToken);
			var all = groups.Where(g => companies.ContainsKey(g.BuyerCompanyId)).Select(g =>
			{
				var c = companies[g.BuyerCompanyId];
				var oldest = g.Oldest!.Value;
				var days = today.DayNumber - oldest.DayNumber;
				var suspended = c.StatusId == CompanyStatus.Suspended;
				return new PaymentIssueRowDto
				{
					BuyerCompanyId = g.BuyerCompanyId, AccountName = c.Name, AccountNumber = CompanyAccountRules.NumberOf(g.BuyerCompanyId, c.Stored), Stage = PurchaseRules.StageOf(days, suspended), InvoiceCount = g.N,
					PastDueAmount = g.Amount, OldestDueDate = oldest, OldestDaysPastDue = days, IsSuspended = suspended,
				};
			}).ToList();
			var rows = all.AsEnumerable();
			if (query.Stage != null && query.Stage != PurchaseRules.FilterAll) rows = rows.Where(r => r.Stage == query.Stage);
			var term = PurchaseRules.Normalize(query.Search)?.ToLowerInvariant();
			if (term != null) rows = rows.Where(r => r.AccountName.ToLowerInvariant().Contains(term) || r.AccountNumber.ToLowerInvariant().Contains(term));
			return new PaymentIssuesDto
			{
				Today = today,
				Items = rows.OrderByDescending(r => r.OldestDaysPastDue).ThenBy(r => r.AccountName, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.BuyerCompanyId).ToList(),
				Summary = new PaymentIssuesSummaryDto { OpenIssues = all.Count, PastDueTotal = all.Sum(r => r.PastDueAmount), Critical = all.Count(r => r.Stage == PurchaseRules.StageCritical), SuspendedWithBalance = all.Count(r => r.IsSuspended) },
			};
		}

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
	}
}
