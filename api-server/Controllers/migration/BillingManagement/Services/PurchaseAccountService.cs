using System.Globalization;
using System.Text;
using api_server.CompanySettings;
using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Contacts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface IPurchaseAccountService
	{
		/// <summary>The seller's statement of the caller's account (item 15's statement, unchanged). NoCompany, SellerNotFound or Invalid (Month) on failure. No seller given means the oldest book row.</summary>
		Task<PurchaseResult<StatementDto>> GetStatementAsync(int companyId, int? sellerCompanyId, DateOnly? month, CancellationToken cancellationToken);

		/// <summary>The caller's recurring charges from one seller. SellerNotFound on failure.</summary>
		Task<PurchaseResult<PurchaseSubscriptionDto>> GetSubscriptionAsync(int companyId, int? sellerCompanyId, CancellationToken cancellationToken);

		/// <summary>The monthly total and the number of the caller's active recurring charges, per seller.</summary>
		Task<Dictionary<int, (decimal MonthlyTotal, int ActiveCount)>> PlansAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>The caller's account with one seller: plans, next invoice, billing details and open balance. SellerNotFound on failure.</summary>
		Task<PurchaseResult<PurchaseAccountDto>> GetAccountAsync(int companyId, int? sellerCompanyId, CancellationToken cancellationToken);

		/// <summary>All the caller's payments to one seller, of one year or of all, as CSV. SellerNotFound on failure.</summary>
		Task<PurchaseResult<byte[]>> ExportPaymentsAsync(int companyId, PurchasePaymentExportQuery query, CancellationToken cancellationToken);

		/// <summary>One page of the caller's payments to one seller. SellerNotFound on failure.</summary>
		Task<PurchaseResult<PurchasePaymentListDto>> GetPaymentsAsync(int companyId, PurchasePaymentsQuery query, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The buyer's account page, statement and subscription. The account page calculates no figure again: plans come from the subscription read, the next invoice from the run's code and the open invoices from
	/// <see cref="BillingBalanceReader"/>. The statement is <see cref="IStatementsService"/> called with (seller, caller), so the buyer's and the seller's figures come from one code path.
	/// The subscription reads the charges of (seller, caller) with their order line and product category in one query, and the claimed months in a second.
	/// </summary>
	public sealed class PurchaseAccountService : IPurchaseAccountService
	{
		private const int OpenInvoiceLimit = 50;

		public PurchaseAccountService(IRepository repository, IStatementsService statements, IRecurringBillingService recurring, IPurchasesService purchases, ICompanySettingsService settings, TimeProvider time)
		{
			mRepository = repository;
			mStatements = statements;
			mRecurring = recurring;
			mPurchases = purchases;
			mSettings = settings;
			mTime = time;
		}

		/// <summary>The seller asked for, when the caller is in its book; else the oldest book row; null when there is none.</summary>
		private async Task<(int Id, string Name)?> SellerAsync(int companyId, int? sellerCompanyId, CancellationToken cancellationToken)
		{
			var books = mRepository.GetQueryable<CompanyAccount>(a => a.CompanyId == companyId).AsNoTracking();
			if (sellerCompanyId != null) books = books.Where(a => a.OwnerCompanyId == sellerCompanyId);
			var row = await (from a in books
							 join s in mRepository.GetQueryable<Company>().AsNoTracking() on a.OwnerCompanyId equals s.Id
							 orderby a.Id
							 select new { s.Id, s.Name }).FirstOrDefaultAsync(cancellationToken);
			return row == null ? null : (row.Id, row.Name);
		}

		public async Task<PurchaseResult<StatementDto>> GetStatementAsync(int companyId, int? sellerCompanyId, DateOnly? month, CancellationToken cancellationToken)
		{
			var seller = await SellerAsync(companyId, sellerCompanyId, cancellationToken);
			if (seller == null) return PurchaseResult<StatementDto>.Fail(PurchaseOutcome.SellerNotFound);
			var r = await mStatements.GetAsync(seller.Value.Id, companyId, month, cancellationToken);
			return r.Outcome switch
			{
				InvoiceOutcome.Done => PurchaseResult<StatementDto>.Ok(r.Value!),
				InvoiceOutcome.Invalid => PurchaseResult<StatementDto>.Fail(PurchaseOutcome.Invalid, r.Errors),
				InvoiceOutcome.NoCompany => PurchaseResult<StatementDto>.Fail(PurchaseOutcome.NoCompany),
				_ => PurchaseResult<StatementDto>.Fail(PurchaseOutcome.SellerNotFound),
			};
		}

		public async Task<PurchaseResult<PurchaseSubscriptionDto>> GetSubscriptionAsync(int companyId, int? sellerCompanyId, CancellationToken cancellationToken)
		{
			var seller = await SellerAsync(companyId, sellerCompanyId, cancellationToken);
			if (seller == null) return PurchaseResult<PurchaseSubscriptionDto>.Fail(PurchaseOutcome.SellerNotFound);
			var sellerId = seller.Value.Id;
			// Query 2: the charges with the order line (price, yearly amount) and the product's category.
			var charges = await (from c in mRepository.GetQueryable<BillingRecurringCharge>(c => c.SellerCompanyId == sellerId && c.BuyerCompanyId == companyId).AsNoTracking()
								 join l in mRepository.GetQueryable<BillingDocumentLine>().AsNoTracking() on c.OrderLineId equals l.Id
								 join p0 in mRepository.GetQueryable<Product>().AsNoTracking() on c.ProductId equals (int?)p0.Id into ps
								 from p in ps.DefaultIfEmpty()
								 select new { c.Id, c.Sku, c.Name, c.Quantity, c.Unit, c.MonthlyAmount, c.StartMonth, c.StoppedFrom, l.UnitPrice, l.LineAmount, CategoryId = p == null ? (short?)null : p.CategoryId }).ToListAsync(cancellationToken);
			// Query 3: the claimed months of those charges.
			var ids = charges.Select(c => c.Id).ToList();
			var claims = ids.Count == 0 ? [] : (await mRepository.GetQueryable<BillingRecurringChargeMonth>(m => ids.Contains(m.ChargeId)).AsNoTracking().Select(m => new { m.ChargeId, m.Month }).ToListAsync(cancellationToken))
				.GroupBy(m => m.ChargeId).ToDictionary(g => g.Key, g => g.Select(m => m.Month).ToHashSet());
			var pauses = ids.Count == 0 ? [] : (await mRepository.GetQueryable<BillingRecurringPause>(p => ids.Contains(p.ChargeId)).AsNoTracking().ToListAsync(cancellationToken))
				.GroupBy(p => p.ChargeId).ToDictionary(g => g.Key, g => g.ToList());
			var rows = charges.Select(c =>
			{
				var period = PurchaseRules.PeriodOf(c.Unit);
				return new PurchaseChargeDto
				{
					Id = c.Id, Sku = c.Sku, Name = c.Name, Quantity = c.Quantity, Unit = c.Unit, UnitPrice = c.UnitPrice, Period = period, Amount = period == PurchaseRules.PeriodYear ? c.LineAmount : c.MonthlyAmount,
					MonthlyAmount = c.MonthlyAmount, StartMonth = c.StartMonth, NextBill = PurchaseRules.NextBill(c.StartMonth, c.StoppedFrom, claims.GetValueOrDefault(c.Id) ?? [], pauses.GetValueOrDefault(c.Id)), IsActive = PurchaseRules.IsActiveCharge(c.StoppedFrom), StoppedFrom = c.StoppedFrom,
				};
			}).OrderByDescending(c => c.IsActive).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Id).ToList();
			var active = charges.Where(c => PurchaseRules.IsActiveCharge(c.StoppedFrom)).ToList();
			return PurchaseResult<PurchaseSubscriptionDto>.Ok(new PurchaseSubscriptionDto
			{
				SellerCompanyId = sellerId, SellerName = seller.Value.Name, MonthlyTotal = active.Sum(c => c.MonthlyAmount),
				Licenses = active.Where(c => c.CategoryId == ProductCategory.Subscription).Sum(c => c.Quantity), ActiveCount = active.Count, Charges = rows,
			});
		}

		public async Task<Dictionary<int, (decimal MonthlyTotal, int ActiveCount)>> PlansAsync(int companyId, CancellationToken cancellationToken)
		{
			// The charges of the subscription read: those with their order line.
			var rows = await (from c in mRepository.GetQueryable<BillingRecurringCharge>(c => c.BuyerCompanyId == companyId).AsNoTracking().Where(PurchaseRules.ChargeIsActive)
							  join l in mRepository.GetQueryable<BillingDocumentLine>().AsNoTracking() on c.OrderLineId equals l.Id
							  group c.MonthlyAmount by c.SellerCompanyId into g
							  select new { g.Key, Total = g.Sum(), Count = g.Count() }).ToListAsync(cancellationToken);
			return rows.ToDictionary(r => r.Key, r => (r.Total, r.Count));
		}

		public async Task<PurchaseResult<PurchaseAccountDto>> GetAccountAsync(int companyId, int? sellerCompanyId, CancellationToken cancellationToken)
		{
			var seller = await SellerAsync(companyId, sellerCompanyId, cancellationToken);
			if (seller == null) return PurchaseResult<PurchaseAccountDto>.Fail(PurchaseOutcome.SellerNotFound);
			var sellerId = seller.Value.Id;
			var zone = await mSettings.GetTimeZoneIdAsync(sellerId, cancellationToken);
			var today = CompanyToday.In(zone, mTime.GetUtcNow(), out _);
			var book = await (from a in mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == sellerId && a.CompanyId == companyId).AsNoTracking()
							  join c in mRepository.GetQueryable<Company>().AsNoTracking() on a.CompanyId equals c.Id
							  join t in mRepository.GetQueryable<BillingPaymentTerm>().AsNoTracking() on a.PaymentTermId equals t.Id
							  orderby a.Id
							  select new { c.Name, c.StatusId, a.TaxExempt, TermName = t.Name }).FirstAsync(cancellationToken);

			var documents = mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == sellerId && d.BuyerCompanyId == companyId).AsNoTracking();
			var orders = documents.Where(PurchaseRules.OrderVisible);
			var invoices = documents.Where(PurchaseRules.InvoiceVisible);

			// Customer since: the contact link's day in the seller's zone, the first order and the first visible invoice.
			var linked = await mRepository.GetQueryable<CompanyContact>(l => l.OwnerCompanyId == sellerId && l.ContactCompanyId == companyId).AsNoTracking().Select(l => (DateTime?)l.CreationDate).MinAsync(cancellationToken);
			var since = new[] { linked is { } at ? CompanyToday.DateOf(zone, at) : (DateOnly?)null, await orders.Select(d => (DateOnly?)d.IssueDate).MinAsync(cancellationToken), await invoices.Select(d => (DateOnly?)d.IssueDate).MinAsync(cancellationToken) }.Min();

			// The contact of the newest order or invoice: an issued invoice keeps its own copy, an order names a user.
			var newest = new[]
			{
				await orders.OrderByDescending(d => d.IssueDate).ThenByDescending(d => d.Id).Select(d => new ContactRow(d.IssueDate, d.Id, d.BuyerContactUserId, d.BuyerContactName, d.BuyerContactEmail)).FirstOrDefaultAsync(cancellationToken),
				await invoices.OrderByDescending(d => d.IssueDate).ThenByDescending(d => d.Id).Select(d => new ContactRow(d.IssueDate, d.Id, d.BuyerContactUserId, d.BuyerContactName, d.BuyerContactEmail)).FirstOrDefaultAsync(cancellationToken),
			}.OfType<ContactRow>().OrderByDescending(r => r.IssueDate).ThenByDescending(r => r.Id).FirstOrDefault();
			var (contactName, contactEmail) = (newest?.Name, newest?.Email);
			if (contactName == null && contactEmail == null && newest?.UserId is { } userId)
			{
				var person = await (from u in mRepository.GetQueryable<User>(u => u.Id == userId).AsNoTracking()
									join i0 in mRepository.GetQueryable<UserInfo>().AsNoTracking() on u.Id equals i0.UserId into infos
									from i in infos.DefaultIfEmpty()
									select new { u.DisplayName, u.FirstName, u.LastName, u.UserName, u.Email, InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName }).FirstOrDefaultAsync(cancellationToken);
				if (person != null) (contactName, contactEmail) = (QuoteRules.PersonName(person.InfoFirst, person.InfoLast, person.DisplayName, person.FirstName, person.LastName, person.UserName), person.Email);
			}
			// The billing address, by the rule Issue uses.
			var location = await mRepository.GetQueryable<CompanyLocation>(l => l.CompanyId == companyId && l.IsBilling).AsNoTracking().OrderBy(l => l.Id).Select(l => new { l.Street, l.City, l.State, l.Zip }).FirstOrDefaultAsync(cancellationToken);
			var address = location == null ? null : InvoiceRules.Cut(InvoiceRules.Address(location.Street, location.City, location.State, location.Zip), InvoiceLimits.BuyerAddress);

			// The billing contact wins where it is filled in; name and email then both come from it.
			var billing = await BuyerContactReader.ReadAsync(mRepository, companyId, cancellationToken);
			if (billing != null && (billing.Name != null || billing.Email != null)) (contactName, contactEmail) = (billing.Name, billing.Email);
			address = billing?.Address ?? address;
			var lastPayment = await Payments(sellerId, companyId).Where(p => p.HasReceipt).OrderByDescending(p => p.PaymentDate).ThenByDescending(p => p.Id)
				.Select(p => new PurchaseLastPaymentDto { PaymentDate = p.PaymentDate, Amount = p.Amount }).FirstOrDefaultAsync(cancellationToken);
			var remitTo = await RemitToReader.ReadAsync(mRepository, sellerId, cancellationToken);

			var open = await BillingBalanceReader.Open(mRepository.GetQueryable<BillingDocument>().AsNoTracking(), sellerId).Where(d => d.BuyerCompanyId == companyId).Where(PurchaseRules.InvoiceVisible)
				.OrderBy(d => d.DueDate).ThenBy(d => d.Id)
				.Select(d => new { d.Id, d.Number, d.IssueDate, d.DueDate, d.Total, Balance = d.Total - d.PaidAmount - d.WrittenOffAmount }).ToListAsync(cancellationToken);

			var subscription = (await GetSubscriptionAsync(companyId, sellerId, cancellationToken)).Value!;
			var next = await mRecurring.NextAsync(sellerId, companyId, cancellationToken);
			var quotes = await mPurchases.ListQuotesAsync(companyId, sellerId, cancellationToken);

			return PurchaseResult<PurchaseAccountDto>.Ok(new PurchaseAccountDto
			{
				SellerCompanyId = sellerId, SellerName = seller.Value.Name, BuyerName = book.Name, CustomerSince = since,
				Status = book.StatusId == CompanyStatus.Suspended ? "suspended" : book.StatusId == CompanyStatus.Archived ? "archived" : "active",
				Plans = subscription.Charges.Where(c => c.IsActive).ToList(), MonthlyTotal = subscription.MonthlyTotal,
				NextInvoice = next == null ? null : new PurchaseNextInvoiceDto
				{
					Month = next.Month, IsCurrentMonth = next.IsCurrentMonth, Amount = next.Invoices.Sum(i => i.Subtotal), InvoiceCount = next.Invoices.Count,
					Lines = next.Invoices.SelectMany(i => i.Lines).Select(l => new PurchaseNextLineDto { Name = l.Name, Description = l.Description, Amount = l.Amount }).ToList(),
				},
				ContactName = contactName, ContactEmail = contactEmail, Address = string.IsNullOrWhiteSpace(address) ? null : address, PaymentTermName = book.TermName, TaxExempt = book.TaxExempt,
				ContactPhone = billing?.Phone, PurchaseOrderNumber = billing?.PurchaseOrderNumber, RemitTo = remitTo, LastPayment = lastPayment,
				OpenBalance = open.Sum(i => i.Balance), OverdueAmount = open.Where(i => i.DueDate < today).Sum(i => i.Balance), OpenInvoiceCount = open.Count,
				OpenInvoices = open.Take(OpenInvoiceLimit).Select(i => new PurchaseOpenInvoiceDto
				{
					Id = i.Id, Number = i.Number, IssueDate = i.IssueDate, DueDate = i.DueDate!.Value, Total = i.Total, Balance = i.Balance, DaysOverdue = Math.Max(0, today.DayNumber - i.DueDate.Value.DayNumber),
				}).ToList(),
				QuotesToSign = quotes.Items.Count(q => q.IsSalesQuote && q.ShownStatus == PurchaseRules.QuoteSent),
			});
		}

		private sealed record ContactRow(DateOnly IssueDate, int Id, int? UserId, string? Name, string? Email);

		/// <summary>Every payment of the caller to the seller on a visible invoice: the one query of the history and its total.</summary>
		private IQueryable<PurchaseAccountPaymentDto> Payments(int sellerId, int companyId) =>
			from p in mRepository.GetQueryable<BillingPayment>(p => p.SellerCompanyId == sellerId && p.BuyerCompanyId == companyId).AsNoTracking()
			join d in mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == sellerId && d.BuyerCompanyId == companyId).AsNoTracking().Where(PurchaseRules.InvoiceVisible) on p.InvoiceId equals d.Id
			join m in mRepository.GetQueryable<BillingPaymentMethod>().AsNoTracking() on p.MethodId equals m.Id
			select new PurchaseAccountPaymentDto
			{
				Id = p.Id, Number = p.Number, PaymentDate = p.PaymentDate, Amount = p.Amount, MethodName = m.Name, InvoiceId = d.Id, InvoiceNumber = d.Number, IsVoid = p.IsVoid,
				IsCredit = p.MethodId == BillingPaymentMethod.AccountCredit, Status = p.IsVoid ? "Void" : p.MethodId == BillingPaymentMethod.AccountCredit ? "Credit" : "Received",
				HasReceipt = !p.IsVoid && p.MethodId != BillingPaymentMethod.AccountCredit,
			};

		public async Task<PurchaseResult<PurchasePaymentListDto>> GetPaymentsAsync(int companyId, PurchasePaymentsQuery query, CancellationToken cancellationToken)
		{
			var seller = await SellerAsync(companyId, query.SellerCompanyId, cancellationToken);
			if (seller == null) return PurchaseResult<PurchasePaymentListDto>.Fail(PurchaseOutcome.SellerNotFound);
			var all = Payments(seller.Value.Id, companyId);
			var years = await all.Select(p => p.PaymentDate.Year).Distinct().ToListAsync(cancellationToken);
			var payments = OfYear(all, query.Year);
			var total = await payments.CountAsync(cancellationToken);
			var received = await payments.Where(p => p.HasReceipt).SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;
			var skip = (int)Math.Min((long)(query.Page - 1) * query.PageSize, int.MaxValue);
			var items = await payments.OrderByDescending(p => p.PaymentDate).ThenByDescending(p => p.Id).Skip(skip).Take(query.PageSize).ToListAsync(cancellationToken);
			return PurchaseResult<PurchasePaymentListDto>.Ok(new PurchasePaymentListDto { Items = items, TotalMatching = total, Page = query.Page, PageSize = query.PageSize, Received = received, Years = years.OrderDescending().ToList() });
		}

		private static IQueryable<PurchaseAccountPaymentDto> OfYear(IQueryable<PurchaseAccountPaymentDto> payments, int? year)
		{
			if (year is not { } y) return payments;
			var (from, to) = (new DateOnly(y, 1, 1), new DateOnly(y, 12, 31));
			return payments.Where(p => p.PaymentDate >= from && p.PaymentDate <= to);
		}

		public async Task<PurchaseResult<byte[]>> ExportPaymentsAsync(int companyId, PurchasePaymentExportQuery query, CancellationToken cancellationToken)
		{
			var seller = await SellerAsync(companyId, query.SellerCompanyId, cancellationToken);
			if (seller == null) return PurchaseResult<byte[]>.Fail(PurchaseOutcome.SellerNotFound);
			var rows = await OfYear(Payments(seller.Value.Id, companyId), query.Year).OrderByDescending(p => p.PaymentDate).ThenByDescending(p => p.Id).ToListAsync(cancellationToken);
			var csv = new StringBuilder("Payment,Date,Method,Invoice,Amount,Status\r\n");
			foreach (var r in rows)
				csv.AppendJoin(',', new[]
				{
					r.Number, r.PaymentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), r.MethodName, r.InvoiceNumber, r.Amount.ToString("0.00", CultureInfo.InvariantCulture), r.Status,
				}.Select(api_server.Inventory.StockService.CsvField)).Append("\r\n");
			// With the byte order mark, so that a spreadsheet reads it as UTF-8.
			return PurchaseResult<byte[]>.Ok([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())]);
		}

		private readonly IRepository mRepository;
		private readonly IStatementsService mStatements;
		private readonly IRecurringBillingService mRecurring;
		private readonly IPurchasesService mPurchases;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
	}
}
