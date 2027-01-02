using api_server.AccountManagement;
using api_server.CompanySettings;
using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Contacts;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface ILedgerService
	{
		/// <summary>Everything one buyer was charged and paid, oldest first, with the running balance of the statement. No account row is needed.</summary>
		Task<List<StatementLineDto>> LinesAsync(int companyId, int buyerCompanyId, CancellationToken cancellationToken);
	}

	public interface IStatementsService
	{
		/// <summary>The statement of one buyer account for the month of <paramref name="month"/> (default the current month). NoCompany, AccountNotFound or Invalid (Month) on failure.</summary>
		Task<InvoiceResult<StatementDto>> GetAsync(int companyId, int buyerCompanyId, DateOnly? month, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The seller's statement of one buyer: opening balance, the month's invoices, payments and write-offs with a running balance, and the aging of what is still open. It reads the buyer's issued and closed
	/// invoices and valid payments (a buyer has at most a few hundred) and computes in memory. Charges are dated by the invoice's issue date, payments by their payment date, write-offs by the date of the close in the seller's zone.
	/// Void invoices and void payments are left out of every period, past ones included.
	/// </summary>
	public sealed class StatementsService : IStatementsService, ILedgerService
	{
		public StatementsService(IRepository repository, ICompanySettingsService settings, TimeProvider time)
		{
			mRepository = repository;
			mSettings = settings;
			mTime = time;
		}

		private sealed record Charge(int Id, string Number, DateOnly IssueDate, DateOnly DueDate, decimal Total, decimal WrittenOff, DateOnly? WriteOffDate);
		private sealed record Pay(int InvoiceId, string InvoiceNumber, string Number, decimal Amount, DateOnly Date, string Label);

		public async Task<InvoiceResult<StatementDto>> GetAsync(int companyId, int buyerCompanyId, DateOnly? month, CancellationToken cancellationToken)
		{
			// Query 1: the zone.
			var zone = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var today = CompanyToday.In(zone, mTime.GetUtcNow(), out _);
			var first = DocumentRules.FirstOfMonth(month ?? today);
			if (!InvoiceRules.YearOk(first) || first > DocumentRules.FirstOfMonth(today)) return InvoiceResult<StatementDto>.Fail(InvoiceOutcome.Invalid, new Dictionary<string, string[]> { ["Month"] = ["Month must not be after the current month."] });

			// Query 2: the book row with the buyer's name, account number and terms, and the seller's name.
			var head = await (from a in mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == companyId && a.CompanyId == buyerCompanyId).AsNoTracking()
							  join c in mRepository.GetQueryable<Company>().AsNoTracking() on a.CompanyId equals c.Id
							  join i0 in mRepository.GetQueryable<CompanyInfo>().AsNoTracking() on c.Id equals i0.CompanyId into infos
							  from i in infos.DefaultIfEmpty()
							  join t in mRepository.GetQueryable<BillingPaymentTerm>().AsNoTracking() on a.PaymentTermId equals t.Id
							  join s in mRepository.GetQueryable<Company>().AsNoTracking() on a.OwnerCompanyId equals s.Id
							  select new { c.Name, Stored = i == null ? null : i.AccountNumber, TermName = t.Name, SellerName = s.Name }).FirstOrDefaultAsync(cancellationToken);
			if (head == null) return InvoiceResult<StatementDto>.Fail(InvoiceOutcome.AccountNotFound);

			var (invoices, payments) = await LoadAsync(companyId, buyerCompanyId, zone, cancellationToken);

			var periodStart = first;
			var periodEnd = first.AddMonths(1).AddDays(-1);
			var asOf = periodEnd > today ? today : periodEnd;

			var opening = invoices.Where(i => i.IssueDate < periodStart).Sum(i => i.Total)
				- payments.Where(p => p.Date < periodStart).Sum(p => p.Amount)
				- invoices.Where(i => i.WriteOffDate is { } w && w < periodStart).Sum(i => i.WrittenOff);

			var lines = Running(invoices, payments, periodStart, periodEnd, opening);
			var running = lines.Count > 0 ? lines[^1].Balance : opening;

			// Aging as of the period's last day (today for the current month): each invoice's balance at that date, by days past its due date.
			var buckets = new decimal[5];
			DateOnly? nextDue = null;
			foreach (var i in invoices.Where(i => i.IssueDate <= asOf))
			{
				var balance = i.Total - payments.Where(p => p.InvoiceId == i.Id && p.Date <= asOf).Sum(p => p.Amount) - (i.WriteOffDate is { } w && w <= asOf ? i.WrittenOff : 0m);
				if (balance <= 0) continue;
				buckets[DocumentRules.AgeBucket(asOf.DayNumber - i.DueDate.DayNumber)] += balance;
				if (nextDue == null || i.DueDate < nextDue) nextDue = i.DueDate;
			}
			return InvoiceResult<StatementDto>.Ok(new StatementDto
			{
				SellerCompanyId = companyId, BuyerCompanyId = buyerCompanyId, BuyerName = head.Name, AccountNumber = CompanyAccountRules.NumberOf(buyerCompanyId, head.Stored), SellerName = head.SellerName, PaymentTermName = head.TermName,
				Month = first, PeriodStart = periodStart, PeriodEnd = periodEnd, AsOf = asOf, Opening = opening,
				Charges = lines.Sum(l => l.Charge), Credits = lines.Sum(l => l.Credit), Closing = running, NextDueDate = nextDue, Lines = lines,
				Aging = new StatementAgingDto { Current = buckets[0], Days1To30 = buckets[1], Days31To60 = buckets[2], Days61To90 = buckets[3], Over90 = buckets[4], Total = buckets.Sum() },
			});
		}

		public async Task<List<StatementLineDto>> LinesAsync(int companyId, int buyerCompanyId, CancellationToken cancellationToken)
		{
			var zone = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var (invoices, payments) = await LoadAsync(companyId, buyerCompanyId, zone, cancellationToken);
			return Running(invoices, payments, DateOnly.MinValue, DateOnly.MaxValue, 0m);
		}

		private async Task<(List<Charge> Invoices, List<Pay> Payments)> LoadAsync(int companyId, int buyerCompanyId, string? zone, CancellationToken cancellationToken)
		{
			// Query 3: the buyer's issued and closed invoices of this seller (by the buyer index). Query 4: the buyer's valid payments.
			var invoices = (await mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == companyId && d.BuyerCompanyId == buyerCompanyId && d.DocumentTypeId == BillingDocumentType.Invoice
					&& (d.StatusId == BillingDocumentStatus.Issued || d.StatusId == BillingDocumentStatus.Closed)).AsNoTracking()
				.Select(d => new { d.Id, d.Number, d.IssueDate, d.DueDate, d.Total, d.WrittenOffAmount, d.ClosedAt, d.StatusId }).ToListAsync(cancellationToken))
				.Select(d => new Charge(d.Id, d.Number, d.IssueDate, d.DueDate!.Value, d.Total, d.StatusId == BillingDocumentStatus.Closed ? d.WrittenOffAmount : 0m,
					d.StatusId == BillingDocumentStatus.Closed && d.ClosedAt != null ? CompanyToday.DateOf(zone, d.ClosedAt.Value) : null)).ToList();
			var payments = (await (from p in mRepository.GetQueryable<BillingPayment>(p => p.SellerCompanyId == companyId && p.BuyerCompanyId == buyerCompanyId && !p.IsVoid).AsNoTracking()
								   join d in mRepository.GetQueryable<BillingDocument>().AsNoTracking() on p.InvoiceId equals d.Id
								   select new { p.InvoiceId, InvoiceNumber = d.Number, p.Number, p.Amount, p.PaymentDate, p.MethodId }).ToListAsync(cancellationToken))
				.Select(p => new Pay(p.InvoiceId, p.InvoiceNumber, p.Number, p.Amount, p.PaymentDate, p.MethodId == BillingPaymentMethod.AccountCredit ? "Account credit" : p.MethodId == BillingPaymentMethod.Return ? "Return" : "Payment")).ToList();
			return (invoices, payments);
		}

		/// <summary>The rows of a period with the balance after each, from the balance it opens with.</summary>
		private static List<StatementLineDto> Running(List<Charge> invoices, List<Pay> payments, DateOnly periodStart, DateOnly periodEnd, decimal opening)
		{
			// The period's rows by date, then charge, payment, write-off, then number.
			var rows = new List<(DateOnly Date, int Order, string Number, StatementLineDto Line)>();
			foreach (var i in invoices.Where(i => i.IssueDate >= periodStart && i.IssueDate <= periodEnd))
				rows.Add((i.IssueDate, 0, i.Number, new StatementLineDto { Date = i.IssueDate, Kind = "invoice", InvoiceId = i.Id, Description = $"Invoice {i.Number}", Charge = i.Total, Credit = 0m, Balance = 0m }));
			foreach (var p in payments.Where(p => p.Date >= periodStart && p.Date <= periodEnd))
				rows.Add((p.Date, 1, p.Number, new StatementLineDto { Date = p.Date, Kind = "payment", InvoiceId = p.InvoiceId, Description = $"{p.Label} {p.Number} for {p.InvoiceNumber}", Charge = 0m, Credit = p.Amount, Balance = 0m }));
			foreach (var i in invoices.Where(i => i.WriteOffDate is { } w && w >= periodStart && w <= periodEnd))
				rows.Add((i.WriteOffDate!.Value, 2, i.Number, new StatementLineDto { Date = i.WriteOffDate!.Value, Kind = "writeoff", InvoiceId = i.Id, Description = $"Written off, invoice {i.Number}", Charge = 0m, Credit = i.WrittenOff, Balance = 0m }));
			var lines = new List<StatementLineDto>();
			var running = opening;
			foreach (var r in rows.OrderBy(r => r.Date).ThenBy(r => r.Order).ThenBy(r => r.Number, StringComparer.Ordinal))
			{
				running += r.Line.Charge - r.Line.Credit;
				r.Line.Balance = running;
				lines.Add(r.Line);
			}
			return lines;
		}

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
	}
}
