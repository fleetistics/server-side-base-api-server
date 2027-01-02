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
		/// <summary>The seller's accounts with past due invoices and the open order invoices not due yet. Empty for a company that sells nothing and for the public company.</summary>
		Task<PaymentIssuesDto> GetAsync(int companyId, PaymentIssuesQuery query, CancellationToken cancellationToken);

		/// <summary>Marks every invoice the row stands for as resolved, or takes the marks back. False when the row is not what the caller saw. No invoice, balance or account status changes.</summary>
		Task<bool> MarkAsync(int companyId, int userId, PaymentIssueMarkDto request, bool resolve, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Payment Issues: there is no card processor and no dunning in stage 1, so an issue is derived on read: an account with past due above 0, or an open order invoice that is not due yet (watch). One grouped read over <see cref="BillingBalanceReader.PastDue"/>
	/// (the same predicate as the Accounts list and the dashboard), then one read of the companies in it. Stage, search and sort run in memory (one row per account, one per watched invoice).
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
				return new PaymentIssuesDto { Today = DateOnly.FromDateTime(mTime.GetUtcNow().UtcDateTime), Items = [], Summary = new PaymentIssuesSummaryDto { OpenIssues = 0, PastDueTotal = 0m, Critical = 0, SuspendedWithBalance = 0, Watch = 0 } };
			var today = CompanyToday.In(await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken), mTime.GetUtcNow(), out _);
			// Query 2: the past due invoices, grouped by buyer.
			var pastDue = await BillingBalanceReader.PastDue(mRepository.GetQueryable<BillingDocument>().AsNoTracking(), companyId, today)
				.Select(d => new { d.Id, d.BuyerCompanyId, d.DueDate, Balance = d.Total - d.PaidAmount - d.WrittenOffAmount }).ToListAsync(cancellationToken);
			var groups = pastDue.GroupBy(d => d.BuyerCompanyId)
				.Select(g => new { BuyerCompanyId = g.Key, N = g.Count(), Amount = g.Sum(d => d.Balance), Oldest = g.Min(d => d.DueDate), InvoiceId = g.Min(d => d.Id), Ids = g.Select(d => d.Id).ToList() }).ToList();
			// The open marks. A watch mark counts only while its invoice is watched, so it ends when the invoice becomes past due.
			var marks = await mRepository.GetQueryable<BillingPaymentIssueMark>(m => m.SellerCompanyId == companyId && m.ReopenedAt == null).AsNoTracking().ToListAsync(cancellationToken);
			var pastMarks = marks.Where(m => m.KindId == PaymentIssueKind.PastDue).ToDictionary(m => m.InvoiceId);
			var watchMarks = marks.Where(m => m.KindId == PaymentIssueKind.Watch).ToDictionary(m => m.InvoiceId);
			var markers = await PersonNames.ReadAsync(mRepository, marks.Select(m => m.ResolvedByUserId).Distinct().ToList(), cancellationToken);
			// Query 3: the open order invoices that are not past due, one row each.
			var watched = await BillingBalanceReader.Open(mRepository.GetQueryable<BillingDocument>().AsNoTracking(), companyId).Where(d => d.SourceOrderId != null && !(d.DueDate < today))
				.Select(d => new { d.Id, d.Number, d.BuyerCompanyId, OrderId = d.SourceOrderId, d.DueDate, Balance = d.Total - d.PaidAmount - d.WrittenOffAmount }).ToListAsync(cancellationToken);
			// Query 4: the one invoice of the accounts that have exactly one past due.
			var singleIds = groups.Where(g => g.N == 1).Select(g => g.InvoiceId).ToList();
			var singles = singleIds.Count == 0 ? [] : await mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == companyId && singleIds.Contains(d.Id)).AsNoTracking()
				.Select(d => new { d.Id, d.Number, d.SourceOrderId }).ToDictionaryAsync(d => d.Id, cancellationToken);
			var ids = groups.Select(g => g.BuyerCompanyId).Concat(watched.Select(w => w.BuyerCompanyId)).Distinct().ToList();
			// Query 5: the companies' names, status and stored account number.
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
				var single = g.N == 1 ? singles.GetValueOrDefault(g.InvoiceId) : null;
				// An account is resolved only while every past due invoice of it is marked: a new one brings it back.
				var mark = g.Ids.All(pastMarks.ContainsKey) ? g.Ids.Select(id => pastMarks[id]).OrderByDescending(m => m.ResolvedAt).First() : null;
				return new PaymentIssueRowDto
				{
					IsResolved = mark != null, ResolvedAt = mark == null ? null : DateTime.SpecifyKind(mark.ResolvedAt, DateTimeKind.Utc), ResolvedByName = mark == null ? null : markers.GetValueOrDefault(mark.ResolvedByUserId),
					BuyerCompanyId = g.BuyerCompanyId, AccountName = c.Name, AccountNumber = CompanyAccountRules.NumberOf(g.BuyerCompanyId, c.Stored), Stage = PurchaseRules.StageOf(days, suspended), InvoiceCount = g.N,
					PastDueAmount = g.Amount, OldestDueDate = oldest, OldestDaysPastDue = days, IsSuspended = suspended,
					OpenAmount = g.Amount, InvoiceId = single?.Id, InvoiceNumber = single?.Number, OrderId = single?.SourceOrderId, DueDate = oldest,
				};
			}).ToList();
			var watch = watched.Where(w => companies.ContainsKey(w.BuyerCompanyId)).Select(w =>
			{
				var c = companies[w.BuyerCompanyId];
				var mark = watchMarks.GetValueOrDefault(w.Id);
				return new PaymentIssueRowDto
				{
					IsResolved = mark != null, ResolvedAt = mark == null ? null : DateTime.SpecifyKind(mark.ResolvedAt, DateTimeKind.Utc), ResolvedByName = mark == null ? null : markers.GetValueOrDefault(mark.ResolvedByUserId),
					BuyerCompanyId = w.BuyerCompanyId, AccountName = c.Name, AccountNumber = CompanyAccountRules.NumberOf(w.BuyerCompanyId, c.Stored), Stage = PurchaseRules.StageWatch, InvoiceCount = 1,
					PastDueAmount = 0m, OldestDueDate = w.DueDate ?? today, OldestDaysPastDue = 0, IsSuspended = c.StatusId == CompanyStatus.Suspended,
					OpenAmount = w.Balance, InvoiceId = w.Id, InvoiceNumber = w.Number, OrderId = w.OrderId, DueDate = w.DueDate,
				};
			}).ToList();
			// One condition for the list and the figures: an issue is open until it is resolved.
			var open = all.Concat(watch).Where(r => !r.IsResolved).ToList();
			var rows = query.Stage == PurchaseRules.StageResolved ? all.Concat(watch).Where(r => r.IsResolved) : open;
			if (query.Stage != null && query.Stage != PurchaseRules.FilterAll && query.Stage != PurchaseRules.StageResolved) rows = rows.Where(r => r.Stage == query.Stage);
			var term = PurchaseRules.Normalize(query.Search)?.ToLowerInvariant();
			if (term != null) rows = rows.Where(r => r.AccountName.ToLowerInvariant().Contains(term) || r.AccountNumber.ToLowerInvariant().Contains(term));
			return new PaymentIssuesDto
			{
				Today = today,
				// Watch rows have no days past due, so they come last, the next one due first.
				Items = rows.OrderByDescending(r => r.OldestDaysPastDue).ThenBy(r => r.Stage == PurchaseRules.StageWatch ? r.DueDate : null).ThenBy(r => r.AccountName, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.BuyerCompanyId).ToList(),
				Summary = new PaymentIssuesSummaryDto
				{
					OpenIssues = open.Count, Watch = open.Count(r => r.Stage == PurchaseRules.StageWatch), PastDueTotal = open.Sum(r => r.PastDueAmount), Critical = open.Count(r => r.Stage == PurchaseRules.StageCritical),
					SuspendedWithBalance = open.Count(r => r.IsSuspended && r.Stage != PurchaseRules.StageWatch),
				},
			};
		}

		public async Task<bool> MarkAsync(int companyId, int userId, PaymentIssueMarkDto request, bool resolve, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return false;
			var today = CompanyToday.In(await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken), mTime.GetUtcNow(), out _);
			var buyerId = request.BuyerCompanyId;
			var documents = mRepository.GetQueryable<BillingDocument>().AsNoTracking();
			var (kind, ids) = request.WatchInvoiceId is { } watched
				? (PaymentIssueKind.Watch, await BillingBalanceReader.Open(documents, companyId).Where(d => d.Id == watched && d.BuyerCompanyId == buyerId && d.SourceOrderId != null && !(d.DueDate < today)).Select(d => d.Id).ToListAsync(cancellationToken))
				: (PaymentIssueKind.PastDue, await BillingBalanceReader.PastDue(documents, companyId, today).Where(d => d.BuyerCompanyId == buyerId).Select(d => d.Id).ToListAsync(cancellationToken));
			if (ids.Count == 0 || ids.Count != request.InvoiceCount) return false;
			var now = mTime.GetUtcNow().UtcDateTime;
			var open = await mRepository.GetQueryable<BillingPaymentIssueMark>(m => m.SellerCompanyId == companyId && m.KindId == kind && m.ReopenedAt == null && ids.Contains(m.InvoiceId)).ToListAsync(cancellationToken);
			if (resolve)
				foreach (var invoiceId in ids.Where(id => open.All(m => m.InvoiceId != id)))
					mRepository.Create(new BillingPaymentIssueMark { SellerCompanyId = companyId, InvoiceId = invoiceId, KindId = kind, ResolvedByUserId = userId, ResolvedAt = now });
			else
				foreach (var mark in open)
				{
					mark.ReopenedAt = now;
					mark.ReopenedByUserId = userId;
				}
			try
			{
				await mRepository.SaveAsync(cancellationToken);
			}
			// Someone marked the same invoice at the same time.
			catch (DbUpdateException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return false;
			}
			return true;
		}

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
	}
}
