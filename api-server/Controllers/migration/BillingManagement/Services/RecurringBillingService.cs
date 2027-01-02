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

		/// <summary>Bills one month for at most 200 buyers. Invalid (Month) on failure.</summary>
		Task<InvoiceResult<RecurringRunResultDto>> RunAsync(int companyId, int userId, RecurringRunDto request, CancellationToken cancellationToken);

		/// <summary>The invoices a run of that month would make now, for at most 200 buyers. Writes nothing and takes no number. Invalid (Month) on failure.</summary>
		Task<InvoiceResult<RecurringPreviewDto>> PreviewAsync(int companyId, DateOnly month, CancellationToken cancellationToken);

		/// <summary>
		/// What a run would bill one buyer next: the current month while something is due for it, else the next month, else the first later start of a plan that is not stopped. Reads this buyer only; writes nothing.
		/// Null when nothing is due.
		/// </summary>
		Task<RecurringNext?> NextAsync(int sellerCompanyId, int buyerCompanyId, CancellationToken cancellationToken);

		/// <summary>OrderNotFound on failure.</summary>
		Task<InvoiceResult<List<RecurringChargeDto>>> ListChargesAsync(int companyId, int orderId, CancellationToken cancellationToken);

		/// <summary>Stop takes effect from the current month. ChargeNotFound or ChargeStatusChanged on failure.</summary>
		Task<InvoiceResult<RecurringChargeDto>> StopAsync(int companyId, int chargeId, CancellationToken cancellationToken);

		Task<InvoiceResult<RecurringChargeDto>> ResumeAsync(int companyId, int chargeId, CancellationToken cancellationToken);
	}

	/// <summary>The invoices of one buyer's next billed month.</summary>
	public sealed record RecurringNext(DateOnly Month, bool IsCurrentMonth, List<RecurringPreviewInvoiceDto> Invoices);

	/// <summary>
	/// Recurring billing: a charge per recurring line of a completed order, and the run that turns the due charges of one month into draft invoices, one per buyer. A month of a charge is claimed once
	/// (unique (ChargeId, Month)).
	/// A sales plan (see <see cref="SalesBilling"/>) is billed on an invoice of its own, with its first days and any month not billed earlier. One seller's runs queue on the INV counter row, so a second run meets the first's committed claims and creates nothing. One call bills at most 200 buyers and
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

		private bool IsAfterToday(DateOnly month, DateOnly today) => month > DocumentRules.FirstOfMonth(today);

		private static InvoiceResult<T> MonthRefused<T>() => InvoiceResult<T>.Fail(InvoiceOutcome.Invalid, new Dictionary<string, string[]> { ["Month"] = ["Month must not be after the current month."] });

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken), mTime.GetUtcNow(), out _);

		/// <summary>The due, unclaimed charges of older plans: every charge that is not a sales plan.</summary>
		private IQueryable<BillingRecurringCharge> OlderDue(int companyId, DateOnly month)
		{
			var claims = mRepository.GetQueryable<BillingRecurringChargeMonth>(m => m.Month == month);
			var sales = mRepository.GetQueryable<BillingSalesLine>();
			return DueCharges(companyId, month).Where(c => !claims.Any(m => m.ChargeId == c.Id) && !sales.Any(s => s.LineId == c.OrderLineId));
		}

		private sealed record BuyerBook(bool TaxExempt, short? PaymentTermId);

		/// <summary>Who has something due: the buyers of older plans and the buyers of sales plans, one batch over both.</summary>
		private async Task<(List<int> Batch, HashSet<int> Older, List<SalesBilling.Due> Sales, bool HasMore)> BuyersAsync(int companyId, DateOnly month, CancellationToken cancellationToken, int buyerId = 0)
		{
			var due = OlderDue(companyId, month);
			if (buyerId != 0) due = due.Where(c => c.BuyerCompanyId == buyerId);
			var older = (await due.Select(c => c.BuyerCompanyId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
			var sales = await SalesBilling.DueAsync(mRepository, companyId, month, buyerId, cancellationToken);
			var all = older.Union(sales.Select(d => d.BuyerCompanyId)).Order().ToList();
			return (all.Take(InvoiceLimits.RecurringBatch).ToList(), older, sales, all.Count > InvoiceLimits.RecurringBatch);
		}

		private async Task<Dictionary<int, BuyerBook>> BooksAsync(int companyId, List<int> buyers, CancellationToken cancellationToken) =>
			buyers.Count == 0 ? [] : await mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == companyId && buyers.Contains(a.CompanyId)).AsNoTracking()
				.Select(a => new { a.CompanyId, a.TaxExempt, a.PaymentTermId }).ToDictionaryAsync(a => a.CompanyId, a => new BuyerBook(a.TaxExempt, a.PaymentTermId), cancellationToken);

		// One line per charge of an older plan, quantity 1 at the monthly amount (exact); the description keeps the quantity and unit.
		private static List<BillingDocumentLine> OlderLines(List<BillingRecurringCharge> charges) => charges.Select((c, i) => new BillingDocumentLine
		{
			Position = i + 1, ProductId = c.ProductId, Sku = c.Sku, Name = c.Name, Description = SalesBilling.Describe(c), Unit = "month", Quantity = 1m, UnitPrice = c.MonthlyAmount, LineAmount = c.MonthlyAmount, IsRecurring = false,
		}).ToList();

		private static List<FeeBase> OlderBases(List<BillingRecurringCharge> charges, DateOnly month) =>
			OlderLines(charges).Select((line, i) => new FeeBase(line, charges[i].Name, charges[i].Quantity, month, false)).ToList();

		private static List<FeeBase> SalesBases(IReadOnlyDictionary<int, BillingRecurringCharge> charges, List<SalesBilling.Line> lines) =>
			lines.Select(l => new FeeBase(l.Document, charges[l.Item.ChargeId].Name, charges[l.Item.ChargeId].Quantity, l.Item.From, l.Item.IsFirstDays)).ToList();

		private static DocumentRules.DocumentTotals TotalsOf(IEnumerable<BillingDocumentLine> lines, decimal taxRate) =>
			DocumentRules.Totals(lines.Select(l => new DocumentRules.MoneyLine(l.LineAmount, false, l.Unit)).ToList(), 0m, 0m, taxRate);

		// A buyer whose billing contact names a person gets no contact on the draft, so it shows and issues that billing contact. Else the person of the newest order.
		private BillingDocument Draft(int companyId, int userId, string number, int buyerId, bool hasBillingPerson, IEnumerable<BillingRecurringCharge> charges, List<BillingDocumentLine> lines, decimal taxRate, short termId, DateOnly today, DateOnly month, DateTime now)
		{
			var totals = TotalsOf(lines, taxRate);
			return new BillingDocument
			{
				SellerCompanyId = companyId, DocumentTypeId = BillingDocumentType.Invoice, ContextId = BillingDocumentContext.Platform, Number = number, StatusId = BillingDocumentStatus.Draft,
				BuyerCompanyId = buyerId, BuyerContactUserId = hasBillingPerson ? null : charges.OrderByDescending(c => c.OrderId).Select(c => c.BuyerContactUserId).FirstOrDefault(), IssueDate = today, TaxRate = taxRate,
				Subtotal = totals.Subtotal, TaxAmount = totals.TaxAmount, Total = totals.Total, RecurringMonthly = 0m,
				CreatedByUserId = userId, CreationDate = now, DiscountPercent = 0m, DiscountAmount = 0m, ShippingCost = 0m, PaymentTermId = termId, BilledMonth = month, Lines = lines,
			};
		}

		/// <summary>The claims of full months. The unique (ChargeId, Month) index is the backstop: a month claimed meanwhile is not returned, and then nothing is committed.</summary>
		private async Task<bool> ClaimAsync(int[] chargeIds, DateOnly[] months, int invoiceId, CancellationToken cancellationToken)
		{
			if (chargeIds.Length == 0) return true;
			var claimed = await mRepository.DbContext.Database.SqlQuery<int>($"""
				INSERT INTO bill_recurring_charge_month ("ChargeId", "Month", "InvoiceId")
				SELECT unnest({chargeIds}), unnest({months}), {invoiceId}
				ON CONFLICT DO NOTHING
				RETURNING "ChargeId" AS "Value"
				""").ToListAsync(cancellationToken);
			return claimed.Count == chargeIds.Length;
		}

		/// <summary>The first days billed: their rows and the mark on the order line. False when another invoice has one of them.</summary>
		private async Task<bool> ClaimFirstDaysAsync(List<SalesBilling.Line> first, IReadOnlyDictionary<int, BillingRecurringCharge> charges, int invoiceId, CancellationToken cancellationToken)
		{
			if (first.Count == 0) return true;
			var ids = first.Select(l => l.Item.ChargeId).ToArray();
			var from = first.Select(l => l.Item.From).ToArray();
			var to = first.Select(l => l.To).ToArray();
			var amounts = first.Select(l => l.Document.LineAmount).ToArray();
			var claimed = await mRepository.DbContext.Database.SqlQuery<int>($"""
				INSERT INTO bill_recurring_first_days ("ChargeId", "InvoiceId", "FromDate", "ToDate", "Amount")
				SELECT unnest({ids}), {invoiceId}, unnest({from}), unnest({to}), unnest({amounts})
				ON CONFLICT DO NOTHING
				RETURNING "ChargeId" AS "Value"
				""").ToListAsync(cancellationToken);
			if (claimed.Count != ids.Length) return false;
			var lineIds = ids.Select(id => charges[id].OrderLineId).ToList();
			await mRepository.GetQueryable<BillingOrderLineProgress>(p => lineIds.Contains(p.LineId)).ExecuteUpdateAsync(s => s.SetProperty(p => p.FirstDaysBilled, true), cancellationToken);
			return true;
		}

		/// <summary>One buyer's draft in one transaction; null when nothing was left to bill or another run had part of it, and then nothing is written. Returns the number of charges billed.</summary>
		private async Task<int?> InTransactionAsync(Func<Task<int?>> work, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			int? billed = null;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				billed = await work();
				// Leaving without a commit rolls the number back too.
				if (billed != null) await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			return billed;
		}

		private async Task SaveDraftAsync(BillingDocument doc, CancellationToken cancellationToken)
		{
			mRepository.Create(doc);
			await mRepository.SaveAsync(cancellationToken);
			// Read inside the buyer's transaction: a state switched on meanwhile counts.
			if (await InvoiceTaxes.ConfigAsync(mRepository, doc.SellerCompanyId, cancellationToken) is not { } config) return;
			var row = InvoiceTaxes.NewRow();
			await InvoiceTaxes.ApplyAsync(mRepository, config, doc, doc.Lines, row, true, cancellationToken);
			row.DocumentId = doc.Id;
			mRepository.Create(row);
			await mRepository.SaveAsync(cancellationToken);
		}

		private async Task SaveCreatedAsync(int invoiceId, int userId, DateTime now, CancellationToken cancellationToken)
		{
			mRepository.Create(new BillingDocumentEvent { DocumentId = invoiceId, EventTypeId = BillingDocumentEventType.Created, UserId = userId, CreationDate = now });
			await mRepository.SaveAsync(cancellationToken);
		}

		public async Task<InvoiceResult<RecurringRunResultDto>> RunAsync(int companyId, int userId, RecurringRunDto request, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var month = DocumentRules.FirstOfMonth(request.Month);
			if (IsAfterToday(month, today)) return MonthRefused<RecurringRunResultDto>();
			var (rate, _) = await BillingTaxReader.ReadAsync(mRepository, companyId, cancellationToken);
			// Under state rules the monthly invoices start without tax; each draft gets its tax row, so a person can apply it.
			if (await InvoiceTaxes.StartedAsync(mRepository, companyId, cancellationToken)) rate = 0m;
			var now = mTime.GetUtcNow().UtcDateTime;

			// Reads without a lock. Who has something due, and the due charges that already have their claim.
			var claims = mRepository.GetQueryable<BillingRecurringChargeMonth>(m => m.Month == month);
			var alreadyBilled = await DueCharges(companyId, month).CountAsync(c => claims.Any(m => m.ChargeId == c.Id), cancellationToken);
			var (batch, older, sales, hasMore) = await BuyersAsync(companyId, month, cancellationToken);
			var books = await BooksAsync(companyId, batch, cancellationToken);
			var withPerson = await BuyerContactReader.WithPersonAsync(mRepository, batch, cancellationToken);
			short Term(int buyerId) => books.GetValueOrDefault(buyerId)?.PaymentTermId ?? BillingPaymentTerm.Net30;

			var created = 0;
			var billed = 0;
			var fees = 0m;
			// Older plans first.
			foreach (var buyerId in batch.Where(older.Contains))
			{
				var taxRate = books.GetValueOrDefault(buyerId) is { TaxExempt: true } ? 0m : rate;
				var fee = 0m;
				var count = await InTransactionAsync(async () =>
				{
					// (1) The INV counter row: it serialises this seller's runs. (2) Then the buyer's due, unclaimed charges again: whatever a parallel run committed meanwhile is seen now.
					var number = await mNumbers.NextAsync(companyId, BillingDocumentType.Invoice, today.Year, cancellationToken);
					var charges = await OlderDue(companyId, month).Where(c => c.BuyerCompanyId == buyerId).AsNoTracking().OrderBy(c => c.Id).ToListAsync(cancellationToken);
					if (charges.Count == 0) return null;
					// The account's fee setting is read here, so a change made before this counts.
					var setting = (await AccessFeeLines.ReadAsync(mRepository, companyId, [buyerId], cancellationToken)).GetValueOrDefault(buyerId);
					var withFees = AccessFeeLines.Add(OlderBases(charges, month), setting);
					fee = withFees.Where(AccessFeeLines.IsFee).Sum(l => l.LineAmount);
					var doc = Draft(companyId, userId, number, buyerId, withPerson.Contains(buyerId), charges, withFees, taxRate, Term(buyerId), today, month, now);
					doc.PurchaseOrderNumber = await QuotePayments.MonthlyNumbersAsync(mRepository, companyId, buyerId, charges.Select(c => c.OrderId).Distinct().ToList(), month, cancellationToken);
					await SaveDraftAsync(doc, cancellationToken);
					var ids = charges.Select(c => c.Id).ToArray();
					if (!await ClaimAsync(ids, ids.Select(_ => month).ToArray(), doc.Id, cancellationToken)) return null;
					await SaveCreatedAsync(doc.Id, userId, now, cancellationToken);
					return ids.Length;
				}, cancellationToken);
				if (count is { } n) { created++; billed += n; fees += fee; }
			}

			// Then sales plans, on an invoice of their own without tax: the signed quote shows none on monthly amounts.
			var salesBuyers = sales.Select(d => d.BuyerCompanyId).ToHashSet();
			foreach (var buyerId in batch.Where(salesBuyers.Contains))
			{
				var fee = 0m;
				var count = await InTransactionAsync(async () =>
				{
					// (1) The INV counter row. (2) The buyer's charges, locked in Id order: a stop, a void or a fulfilment step waits or is seen. (3) What is due, read again.
					var number = await mNumbers.NextAsync(companyId, BillingDocumentType.Invoice, today.Year, cancellationToken);
					var charges = (await mRepository.DbContext.Set<BillingRecurringCharge>()
						.FromSql($"SELECT * FROM bill_recurring_charge WHERE \"SellerCompanyId\" = {companyId} AND \"BuyerCompanyId\" = {buyerId} ORDER BY \"Id\" FOR UPDATE")
						.AsNoTracking().ToListAsync(cancellationToken)).ToDictionary(c => c.Id);
					// A plan made after the lock is left for the next run.
					var due = (await SalesBilling.DueAsync(mRepository, companyId, month, buyerId, cancellationToken)).Where(d => charges.ContainsKey(d.ChargeId)).ToList();
					if (due.Count == 0) return null;
					var lines = SalesBilling.Lines(charges, due, month);
					var billedCharges = due.Select(d => d.ChargeId).Distinct().Select(id => charges[id]).ToList();
					var setting = (await AccessFeeLines.ReadAsync(mRepository, companyId, [buyerId], cancellationToken)).GetValueOrDefault(buyerId);
					// The claims below take the plan lines only.
					var withFees = AccessFeeLines.Add(SalesBases(charges, lines), setting);
					fee = withFees.Where(AccessFeeLines.IsFee).Sum(l => l.LineAmount);
					var doc = Draft(companyId, userId, number, buyerId, withPerson.Contains(buyerId), billedCharges, withFees, 0m, Term(buyerId), today, month, now);
					doc.PurchaseOrderNumber = await QuotePayments.MonthlyNumbersAsync(mRepository, companyId, buyerId, billedCharges.Select(c => c.OrderId).Distinct().ToList(), month, cancellationToken);
					await SaveDraftAsync(doc, cancellationToken);
					var months = lines.Where(l => !l.Item.IsFirstDays).ToList();
					if (!await ClaimAsync(months.Select(l => l.Item.ChargeId).ToArray(), months.Select(l => l.Item.From).ToArray(), doc.Id, cancellationToken)) return null;
					if (!await ClaimFirstDaysAsync(lines.Where(l => l.Item.IsFirstDays).ToList(), charges, doc.Id, cancellationToken)) return null;
					await SaveCreatedAsync(doc.Id, userId, now, cancellationToken);
					return billedCharges.Count;
				}, cancellationToken);
				if (count is { } n) { created++; billed += n; fees += fee; }
			}

			return InvoiceResult<RecurringRunResultDto>.Ok(new RecurringRunResultDto
			{
				Month = month, InvoicesCreated = created, ChargesBilled = billed, ChargesAlreadyBilled = alreadyBilled, AccessFee = fees,
				// A call that created nothing never says "more": the caller's loop cannot spin.
				HasMore = hasMore && created > 0,
			});
		}

		public async Task<InvoiceResult<RecurringPreviewDto>> PreviewAsync(int companyId, DateOnly requested, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var month = DocumentRules.FirstOfMonth(requested);
			if (IsAfterToday(month, today)) return MonthRefused<RecurringPreviewDto>();
			var (rate, _) = await BillingTaxReader.ReadAsync(mRepository, companyId, cancellationToken);
			var started = await InvoiceTaxes.StartedAsync(mRepository, companyId, cancellationToken);
			if (started) rate = 0m;
			var (batch, older, sales, hasMore) = await BuyersAsync(companyId, month, cancellationToken);
			var invoices = await BuildAsync(companyId, month, rate, batch, older, sales, cancellationToken);
			return InvoiceResult<RecurringPreviewDto>.Ok(new RecurringPreviewDto { UsesStateRules = started, Month = month, Invoices = invoices, HasMore = hasMore, AccessFee = invoices.Sum(i => i.AccessFee) });
		}

		public async Task<RecurringNext?> NextAsync(int sellerCompanyId, int buyerCompanyId, CancellationToken cancellationToken)
		{
			var current = DocumentRules.FirstOfMonth(await TodayAsync(sellerCompanyId, cancellationToken));
			var months = new List<DateOnly> { current, current.AddMonths(1) };
			var later = await mRepository.GetQueryable<BillingRecurringCharge>(c => c.SellerCompanyId == sellerCompanyId && c.BuyerCompanyId == buyerCompanyId && c.StoppedFrom == null && c.StartMonth > months[1])
				.Select(c => (DateOnly?)c.StartMonth).MinAsync(cancellationToken);
			if (later is { } start) months.Add(start);
			foreach (var month in months)
			{
				var (batch, older, sales, _) = await BuyersAsync(sellerCompanyId, month, cancellationToken, buyerCompanyId);
				if (batch.Count == 0) continue;
				// The amounts are read before tax, so the seller's rate is not needed.
				var invoices = await BuildAsync(sellerCompanyId, month, 0m, batch, older, sales, cancellationToken);
				if (invoices.Count > 0) return new RecurringNext(month, month == current, invoices);
			}
			return null;
		}

		/// <summary>The invoices of the given buyers for a month, as the run would make them.</summary>
		private async Task<List<RecurringPreviewInvoiceDto>> BuildAsync(int companyId, DateOnly month, decimal rate, List<int> batch, HashSet<int> older, List<SalesBilling.Due> sales, CancellationToken cancellationToken)
		{
			var books = await BooksAsync(companyId, batch, cancellationToken);

			var olderCharges = await OlderDue(companyId, month).Where(c => batch.Contains(c.BuyerCompanyId)).AsNoTracking().OrderBy(c => c.Id).ToListAsync(cancellationToken);
			var salesDue = sales.Where(d => batch.Contains(d.BuyerCompanyId)).ToList();
			var salesIds = salesDue.Select(d => d.ChargeId).Distinct().ToList();
			var salesCharges = salesIds.Count == 0 ? [] : await mRepository.GetQueryable<BillingRecurringCharge>(c => salesIds.Contains(c.Id) && c.SellerCompanyId == companyId).AsNoTracking().ToDictionaryAsync(c => c.Id, cancellationToken);
			var orderIds = olderCharges.Concat(salesCharges.Values).Select(c => c.OrderId).Distinct().ToList();
			var numbers = orderIds.Count == 0 ? [] : await mRepository.GetQueryable<BillingDocument>(d => orderIds.Contains(d.Id) && d.SellerCompanyId == companyId).AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Number, cancellationToken);
			var names = batch.Count == 0 ? [] : await mRepository.GetQueryable<Company>(c => batch.Contains(c.Id)).AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);

			var fees = await AccessFeeLines.ReadAsync(mRepository, companyId, batch, cancellationToken);

			RecurringPreviewInvoiceDto Invoice(int buyerId, IEnumerable<BillingRecurringCharge> charges, List<RecurringPreviewLineDto> lines, DocumentRules.DocumentTotals totals, decimal fee) => new()
			{
				AccessFee = fee, AccessFeeNote = fees.GetValueOrDefault(buyerId)?.Note,
				BuyerCompanyId = buyerId, BuyerName = names.GetValueOrDefault(buyerId) ?? "", Lines = lines, Subtotal = totals.Subtotal, TaxAmount = totals.TaxAmount, Total = totals.Total,
				OrderNumbers = charges.Select(c => c.OrderId).Distinct().Order().Select(id => numbers.GetValueOrDefault(id) ?? "").ToList(),
			};
			static RecurringPreviewLineDto LineOf(BillingDocumentLine l, bool late, bool first) => new() { Name = l.Name, Description = l.Description, Amount = l.LineAmount, IsLate = late, IsFirstDays = first };

			var invoices = new List<RecurringPreviewInvoiceDto>();
			foreach (var buyerId in batch)
			{
				var mine = older.Contains(buyerId) ? olderCharges.Where(c => c.BuyerCompanyId == buyerId).ToList() : [];
				if (mine.Count > 0)
				{
					var lines = AccessFeeLines.Add(OlderBases(mine, month), fees.GetValueOrDefault(buyerId));
					invoices.Add(Invoice(buyerId, mine, lines.Select(l => LineOf(l, false, false)).ToList(), TotalsOf(lines, books.GetValueOrDefault(buyerId) is { TaxExempt: true } ? 0m : rate),
						lines.Where(AccessFeeLines.IsFee).Sum(l => l.LineAmount)));
				}
				var due = salesDue.Where(d => d.BuyerCompanyId == buyerId).ToList();
				if (due.Count > 0)
				{
					var lines = SalesBilling.Lines(salesCharges, due, month);
					var withFees = AccessFeeLines.Add(SalesBases(salesCharges, lines), fees.GetValueOrDefault(buyerId));
					// A fee line is late or of the first days as the line above it is.
					var above = lines[0];
					var shown = new List<RecurringPreviewLineDto>(withFees.Count);
					foreach (var line in withFees)
					{
						above = lines.FirstOrDefault(l => ReferenceEquals(l.Document, line)) ?? above;
						shown.Add(LineOf(line, above.IsLate, above.Item.IsFirstDays));
					}
					invoices.Add(Invoice(buyerId, due.Select(d => d.ChargeId).Distinct().Select(id => salesCharges[id]), shown, TotalsOf(withFees, 0m), withFees.Where(AccessFeeLines.IsFee).Sum(l => l.LineAmount)));
				}
			}
			return invoices;
		}

		public async Task<InvoiceResult<List<RecurringChargeDto>>> ListChargesAsync(int companyId, int orderId, CancellationToken cancellationToken)
		{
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
			// D-6: no billing from the current month on; claims already made stay. Never before the start month (the check requires StoppedFrom >= StartMonth).
			var current = DocumentRules.FirstOfMonth(await TodayAsync(companyId, cancellationToken));
			return await ChangeAsync(companyId, chargeId, async (charge, isSalesPlan) =>
			{
				if (charge.StoppedFrom != null) return false;
				charge.StoppedFrom = current < charge.StartMonth ? charge.StartMonth : current;
				// A sales plan also gets a pause from the real current month, so that the stopped months are never caught up.
				if (isSalesPlan && !await mRepository.GetQueryable<BillingRecurringPause>(p => p.ChargeId == chargeId && p.ToMonth == null).AnyAsync(cancellationToken))
					mRepository.Create(new BillingRecurringPause { ChargeId = chargeId, FromMonth = current });
				return true;
			}, cancellationToken);
		}

		public async Task<InvoiceResult<RecurringChargeDto>> ResumeAsync(int companyId, int chargeId, CancellationToken cancellationToken)
		{
			var current = DocumentRules.FirstOfMonth(await TodayAsync(companyId, cancellationToken));
			return await ChangeAsync(companyId, chargeId, async (charge, isSalesPlan) =>
			{
				if (charge.StoppedFrom is not { } stoppedFrom) return false;
				// A plan of a cancelled order is never billed again.
				var orderId = charge.OrderId;
				if (isSalesPlan && await mRepository.GetQueryable<BillingDocument>(d => d.Id == orderId && d.StatusId == BillingDocumentStatus.Cancelled).AnyAsync(cancellationToken)) return false;
				charge.StoppedFrom = null;
				if (!isSalesPlan) return true;
				var open = await mRepository.GetQueryable<BillingRecurringPause>(p => p.ChargeId == chargeId && p.ToMonth == null).FirstOrDefaultAsync(cancellationToken);
				if (open != null)
				{
					if (open.FromMonth >= current) await mRepository.GetQueryable<BillingRecurringPause>(p => p.Id == open.Id).ExecuteDeleteAsync(cancellationToken);
					else open.ToMonth = current;
				}
				// Stopped before pauses were recorded: the months since the stop still count as stopped.
				else if (stoppedFrom < current)
					mRepository.Create(new BillingRecurringPause { ChargeId = chargeId, FromMonth = stoppedFrom, ToMonth = current });
				return true;
			}, cancellationToken);
		}

		/// <summary>One change of one charge with its row locked, so it cannot cross a run.</summary>
		private async Task<InvoiceResult<RecurringChargeDto>> ChangeAsync(int companyId, int chargeId, Func<BillingRecurringCharge, bool, Task<bool>> change, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			var outcome = InvoiceOutcome.Done;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				outcome = InvoiceOutcome.Done;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var charge = (await db.Set<BillingRecurringCharge>().FromSql($"SELECT * FROM bill_recurring_charge WHERE \"Id\" = {chargeId} AND \"SellerCompanyId\" = {companyId} FOR UPDATE").ToListAsync(cancellationToken)).SingleOrDefault();
				if (charge == null) { outcome = InvoiceOutcome.ChargeNotFound; return; }
				var lineId = charge.OrderLineId;
				var isSalesPlan = await mRepository.GetQueryable<BillingSalesLine>(s => s.LineId == lineId).AnyAsync(cancellationToken);
				if (!await change(charge, isSalesPlan)) { outcome = InvoiceOutcome.ChargeStatusChanged; return; }
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			if (outcome != InvoiceOutcome.Done) return InvoiceResult<RecurringChargeDto>.Fail(outcome);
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
