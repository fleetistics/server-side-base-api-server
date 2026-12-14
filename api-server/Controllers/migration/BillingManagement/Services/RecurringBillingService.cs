using api_server.CompanySettings;
using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.BillingManagement
{
	public interface IRecurringBillingService
	{
		/// <summary>Called by the order's complete, inside its transaction: one charge for every recurring line of the order, starting in <paramref name="startMonth"/>. The unique OrderLineId index is the backstop.</summary>
		Task CreateChargesAsync(int sellerCompanyId, int orderId, DateOnly startMonth, CancellationToken cancellationToken);

		/// <summary>Bills one month for at most 200 buyers. Invalid (Month) or NoCompany on failure.</summary>
		Task<InvoiceResult<RecurringRunResultDto>> RunAsync(int companyId, int userId, RecurringRunDto request, CancellationToken cancellationToken);

		/// <summary>OrderNotFound on failure.</summary>
		Task<InvoiceResult<List<RecurringChargeDto>>> ListChargesAsync(int companyId, int orderId, CancellationToken cancellationToken);

		/// <summary>Stop takes effect from the current month. NoCompany, ChargeNotFound or ChargeStatusChanged on failure.</summary>
		Task<InvoiceResult<RecurringChargeDto>> StopAsync(int companyId, int chargeId, CancellationToken cancellationToken);

		Task<InvoiceResult<RecurringChargeDto>> ResumeAsync(int companyId, int chargeId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Recurring billing: a charge per recurring line of a completed order, and the run that turns the due charges of one month into draft invoices, one per buyer. A month of a charge is claimed once
	/// (unique (ChargeId, Month)); one seller's runs queue on the INV counter row, so a second run meets the first's committed claims and creates nothing. One call bills at most 200 buyers and
	/// the caller repeats it while HasMore: there is no background service, and a stopped or failed run is safe to start again.
	/// </summary>
	public sealed class RecurringBillingService : IRecurringBillingService
	{
		public RecurringBillingService(IRepository repository, ICompanySettingsService settings, IDocumentNumberService numbers, TimeProvider time)
		{
			mRepository = repository;
			mSettings = settings;
			mNumbers = numbers;
			mTime = time;
		}

		public async Task CreateChargesAsync(int sellerCompanyId, int orderId, DateOnly startMonth, CancellationToken cancellationToken)
		{
			var order = await mRepository.GetQueryable<BillingDocument>(d => d.Id == orderId && d.SellerCompanyId == sellerCompanyId).AsNoTracking().Select(d => new { d.BuyerCompanyId, d.BuyerContactUserId }).SingleAsync(cancellationToken);
			var lines = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == orderId && l.IsRecurring).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
			if (lines.Count == 0) return;
			var now = mTime.GetUtcNow().UtcDateTime;
			foreach (var l in lines)
				mRepository.Create(new BillingRecurringCharge
				{
					SellerCompanyId = sellerCompanyId, BuyerCompanyId = order.BuyerCompanyId, BuyerContactUserId = order.BuyerContactUserId, OrderId = orderId, OrderLineId = l.Id, ProductId = l.ProductId,
					Sku = l.Sku, Name = l.Name, Quantity = l.Quantity, Unit = l.Unit, MonthlyAmount = DocumentRules.MonthlyOf(l.LineAmount, l.Unit), StartMonth = startMonth, CreationDate = now,
				});
			await mRepository.SaveAsync(cancellationToken);
		}

		private IQueryable<BillingRecurringCharge> DueCharges(int companyId, DateOnly month) =>
			mRepository.GetQueryable<BillingRecurringCharge>(c => c.SellerCompanyId == companyId && c.StartMonth <= month && (c.StoppedFrom == null || c.StoppedFrom > month));

		public async Task<InvoiceResult<RecurringRunResultDto>> RunAsync(int companyId, int userId, RecurringRunDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return InvoiceResult<RecurringRunResultDto>.Fail(InvoiceOutcome.NoCompany);
			var zone = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var today = CompanyToday.In(zone, mTime.GetUtcNow(), out _);
			var month = DocumentRules.FirstOfMonth(request.Month);
			if (month > DocumentRules.FirstOfMonth(today)) return InvoiceResult<RecurringRunResultDto>.Fail(InvoiceOutcome.Invalid, new Dictionary<string, string[]> { ["Month"] = ["Month must not be after the current month."] });
			var (rate, _) = await BillingTaxReader.ReadAsync(mRepository, companyId, cancellationToken);
			var now = mTime.GetUtcNow().UtcDateTime;

			// Reads without a lock. The buyers that still have a due, unclaimed charge (one more than a batch, to know if there are more), and the due charges that already have their claim.
			var claims = mRepository.GetQueryable<BillingRecurringChargeMonth>(m => m.Month == month);
			var buyerIds = await DueCharges(companyId, month).Where(c => !claims.Any(m => m.ChargeId == c.Id)).Select(c => c.BuyerCompanyId).Distinct().OrderBy(b => b).Take(InvoiceLimits.RecurringBatch + 1).ToListAsync(cancellationToken);
			var alreadyBilled = await DueCharges(companyId, month).CountAsync(c => claims.Any(m => m.ChargeId == c.Id), cancellationToken);
			var batch = buyerIds.Take(InvoiceLimits.RecurringBatch).ToList();
			var books = batch.Count == 0 ? [] : await mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == companyId && batch.Contains(a.CompanyId)).AsNoTracking()
				.Select(a => new { a.CompanyId, a.TaxExempt, a.PaymentTermId }).ToDictionaryAsync(a => a.CompanyId, cancellationToken);

			var db = mRepository.DbContext;
			var created = 0;
			var billed = 0;
			foreach (var buyerId in batch)
			{
				var done = false;
				var billedHere = 0;
				books.TryGetValue(buyerId, out var book);
				var termId = book?.PaymentTermId ?? BillingPaymentTerm.Net30;
				var taxRate = book is { TaxExempt: true } ? 0m : rate;
				await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					done = false;
					billedHere = 0;
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					// (1) The INV counter row: it serialises this seller's runs. (2) Then the buyer's due, unclaimed charges again: whatever a parallel run committed meanwhile is seen now.
					var number = await mNumbers.NextAsync(companyId, BillingDocumentType.Invoice, today.Year, cancellationToken);
					var charges = await DueCharges(companyId, month).Where(c => c.BuyerCompanyId == buyerId && !claims.Any(m => m.ChargeId == c.Id)).AsNoTracking().OrderBy(c => c.Id).ToListAsync(cancellationToken);
					if (charges.Count == 0) return;   // nothing to bill: leaving without a commit rolls the number back
					// (3) One line per charge, quantity 1 at the monthly amount (exact); the description keeps the quantity and unit.
					var lines = charges.Select((c, i) => new BillingDocumentLine
					{
						Position = i + 1, ProductId = c.ProductId, Sku = c.Sku, Name = c.Name, Description = Describe(c), Unit = "month", Quantity = 1m, UnitPrice = c.MonthlyAmount, LineAmount = c.MonthlyAmount, IsRecurring = false,
					}).ToList();
					var totals = DocumentRules.Totals(lines.Select(l => new DocumentRules.MoneyLine(l.LineAmount, false, l.Unit)).ToList(), 0m, 0m, taxRate);
					var contact = charges.OrderByDescending(c => c.OrderId).Select(c => c.BuyerContactUserId).FirstOrDefault();
					var doc = new BillingDocument
					{
						SellerCompanyId = companyId, DocumentTypeId = BillingDocumentType.Invoice, ContextId = BillingDocumentContext.Platform, Number = number, StatusId = BillingDocumentStatus.Draft,
						BuyerCompanyId = buyerId, BuyerContactUserId = contact, IssueDate = today, TaxRate = taxRate, Subtotal = totals.Subtotal, TaxAmount = totals.TaxAmount, Total = totals.Total, RecurringMonthly = 0m,
						CreatedByUserId = userId, CreationDate = now, DiscountPercent = 0m, DiscountAmount = 0m, ShippingCost = 0m, PaymentTermId = termId, BilledMonth = month, Lines = lines,
					};
					mRepository.Create(doc);
					await mRepository.SaveAsync(cancellationToken);
					// (4) The claims. The unique (ChargeId, Month) index is the backstop: a charge claimed meanwhile is not returned, and then nothing is committed.
					var ids = charges.Select(c => c.Id).ToArray();
					var claimed = await db.Database.SqlQuery<int>($"""
						INSERT INTO bill_recurring_charge_month ("ChargeId", "Month", "InvoiceId")
						SELECT unnest({ids}), {month}, {doc.Id}
						ON CONFLICT DO NOTHING
						RETURNING "ChargeId" AS "Value"
						""").ToListAsync(cancellationToken);
					if (claimed.Count != ids.Length) return;
					mRepository.Create(new BillingDocumentEvent { DocumentId = doc.Id, EventTypeId = BillingDocumentEventType.Created, UserId = userId, CreationDate = now });
					await mRepository.SaveAsync(cancellationToken);
					await transaction.CommitAsync(cancellationToken);
					done = true;
					billedHere = ids.Length;
				});
				db.ChangeTracker.Clear();
				if (done) { created++; billed += billedHere; }
			}
			return InvoiceResult<RecurringRunResultDto>.Ok(new RecurringRunResultDto
			{
				Month = month, InvoicesCreated = created, ChargesBilled = billed, ChargesAlreadyBilled = alreadyBilled,
				// A call that created nothing never says "more": the caller's loop cannot spin.
				HasMore = buyerIds.Count > InvoiceLimits.RecurringBatch && created > 0,
			});
		}

		private static string Describe(BillingRecurringCharge c) =>
			$"{c.Quantity:0.##} × {c.Unit}" + (c.Unit.Trim().EndsWith("/yr", StringComparison.OrdinalIgnoreCase) ? ", 1/12 of yearly" : "");

		public async Task<InvoiceResult<List<RecurringChargeDto>>> ListChargesAsync(int companyId, int orderId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return InvoiceResult<List<RecurringChargeDto>>.Fail(InvoiceOutcome.OrderNotFound);
			if (!await mRepository.GetQueryable<BillingDocument>(d => d.Id == orderId && d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Order).AnyAsync(cancellationToken))
				return InvoiceResult<List<RecurringChargeDto>>.Fail(InvoiceOutcome.OrderNotFound);
			// Query 1: the charges. Query 2: the last billed month of each, one grouped read of the claims.
			var charges = await mRepository.GetQueryable<BillingRecurringCharge>(c => c.OrderId == orderId && c.SellerCompanyId == companyId).AsNoTracking().OrderBy(c => c.Id).ToListAsync(cancellationToken);
			var ids = charges.Select(c => c.Id).ToList();
			var last = ids.Count == 0 ? [] : await mRepository.GetQueryable<BillingRecurringChargeMonth>(m => ids.Contains(m.ChargeId)).AsNoTracking()
				.GroupBy(m => m.ChargeId).Select(g => new { ChargeId = g.Key, Month = g.Max(m => m.Month) }).ToDictionaryAsync(r => r.ChargeId, r => r.Month, cancellationToken);
			return InvoiceResult<List<RecurringChargeDto>>.Ok(charges.Select(c => ToDto(c, last.TryGetValue(c.Id, out var m) ? m : null)).ToList());
		}

		private static RecurringChargeDto ToDto(BillingRecurringCharge c, DateOnly? lastBilled) => new()
		{
			Id = c.Id, Sku = c.Sku, Name = c.Name, Quantity = c.Quantity, Unit = c.Unit, MonthlyAmount = c.MonthlyAmount, StartMonth = c.StartMonth, StoppedFrom = c.StoppedFrom,
			IsActive = c.StoppedFrom == null, LastBilledMonth = lastBilled,
		};

		public async Task<InvoiceResult<RecurringChargeDto>> StopAsync(int companyId, int chargeId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return InvoiceResult<RecurringChargeDto>.Fail(InvoiceOutcome.NoCompany);
			var charge = await mRepository.GetQueryable<BillingRecurringCharge>(c => c.Id == chargeId && c.SellerCompanyId == companyId).AsNoTracking().Select(c => new { c.StartMonth }).FirstOrDefaultAsync(cancellationToken);
			if (charge == null) return InvoiceResult<RecurringChargeDto>.Fail(InvoiceOutcome.ChargeNotFound);
			var today = CompanyToday.In(await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken), mTime.GetUtcNow(), out _);
			// D-6: no billing from the current month on; claims already made stay. Never before the start month (the check requires StoppedFrom >= StartMonth).
			var from = DocumentRules.FirstOfMonth(today);
			if (from < charge.StartMonth) from = charge.StartMonth;
			var rows = await mRepository.GetQueryable<BillingRecurringCharge>(c => c.Id == chargeId && c.SellerCompanyId == companyId && c.StoppedFrom == null)
				.ExecuteUpdateAsync(s => s.SetProperty(c => c.StoppedFrom, (DateOnly?)from), cancellationToken);
			if (rows != 1) return InvoiceResult<RecurringChargeDto>.Fail(InvoiceOutcome.ChargeStatusChanged);
			return InvoiceResult<RecurringChargeDto>.Ok((await ReadAsync(companyId, chargeId, cancellationToken))!);
		}

		public async Task<InvoiceResult<RecurringChargeDto>> ResumeAsync(int companyId, int chargeId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return InvoiceResult<RecurringChargeDto>.Fail(InvoiceOutcome.NoCompany);
			if (!await mRepository.GetQueryable<BillingRecurringCharge>(c => c.Id == chargeId && c.SellerCompanyId == companyId).AnyAsync(cancellationToken)) return InvoiceResult<RecurringChargeDto>.Fail(InvoiceOutcome.ChargeNotFound);
			var rows = await mRepository.GetQueryable<BillingRecurringCharge>(c => c.Id == chargeId && c.SellerCompanyId == companyId && c.StoppedFrom != null)
				.ExecuteUpdateAsync(s => s.SetProperty(c => c.StoppedFrom, (DateOnly?)null), cancellationToken);
			if (rows != 1) return InvoiceResult<RecurringChargeDto>.Fail(InvoiceOutcome.ChargeStatusChanged);
			return InvoiceResult<RecurringChargeDto>.Ok((await ReadAsync(companyId, chargeId, cancellationToken))!);
		}

		private async Task<RecurringChargeDto?> ReadAsync(int companyId, int chargeId, CancellationToken cancellationToken)
		{
			var c = await mRepository.GetQueryable<BillingRecurringCharge>(c => c.Id == chargeId && c.SellerCompanyId == companyId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (c == null) return null;
			var last = await mRepository.GetQueryable<BillingRecurringChargeMonth>(m => m.ChargeId == chargeId).AsNoTracking().MaxAsync(m => (DateOnly?)m.Month, cancellationToken);
			return ToDto(c, last);
		}

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly IDocumentNumberService mNumbers;
		private readonly TimeProvider mTime;
	}
}
