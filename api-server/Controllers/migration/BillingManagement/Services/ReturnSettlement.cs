using api_server.Notifications;
using api_server.Inventory;
using db_model.BillingManagement;
using db_model.Inventory;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The money, stock and plans of a return that ends in money. The issued invoice and its lines are never changed: the open balance is lowered by a payment with the method Return, what was
	/// paid goes back as account credit, or a refund is recorded. No money is sent by the portal.
	/// </summary>
	public sealed partial class ReturnService
	{
		private const string NothingBilledText = "Nothing was billed for it.";
		private const string NoInvoiceText = "This order has no invoice. Create and issue it first.";

		private sealed record Settlement(ReturnRules.Split Split, string? Blocked, bool NothingBilled, BillingDocument? Invoice);

		private sealed record PlanChange(SalesProgress.Item Line, int Units, BillingRecurringCharge? Charge, bool Billed);

		public async Task<ReturnResult<ReturnSettlementDto>> PreviewSettlementAsync(int companyId, int returnId, decimal? fee, CancellationToken cancellationToken)
		{
			var row = await repository.GetQueryable<BillingReturn>(r => r.Id == returnId && r.SellerCompanyId == companyId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			var order = row == null ? null : await Orders(companyId, true, row.OrderId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (row == null || order == null) return ReturnResult<ReturnSettlementDto>.Fail(ReturnOutcome.ReturnNotFound);
			if (!ReturnRules.SellerActions(row).Contains("settle")) return ReturnResult<ReturnSettlementDto>.Fail(ReturnOutcome.Changed);
			if (fee is < 0m || fee > row.FeeAmount) return ReturnResult<ReturnSettlementDto>.Invalid("Fee", $"The fee can only be lowered, from {row.FeeAmount:0.00} down to 0.");
			var context = await ReturnContext.ReadAsync(repository, order, cancellationToken);
			var settlement = await SettlementAsync(context, row, fee ?? row.FeeAmount, true, cancellationToken);
			var item = context.Item(row.LineId)!;
			// Only what was received unused goes back on the shelf, whatever the customer asked for.
			var stock = row.ConditionId == ReturnCondition.Unused && item.Line.ProductId is { } productId
				? await repository.GetQueryable<StockItem>(x => x.CompanyId == companyId && x.ProductId == productId && x.Quantity != null && x.ArchivedDate == null).AsNoTracking()
					.OrderBy(x => x.PartNumber).ThenBy(x => x.Id).Select(x => new ReturnStockItemDto { Id = x.Id, Name = x.PartNumber ?? x.Name ?? item.Line.Name, Quantity = x.Quantity!.Value }).ToListAsync(cancellationToken)
				: [];
			var split = settlement.Split;
			return ReturnResult<ReturnSettlementDto>.Ok(new ReturnSettlementDto
			{
				Blocked = settlement.Blocked, NothingBilled = settlement.NothingBilled, Value = split.Value, Fee = split.Fee, TakenOff = split.TakenOff, CoveredByWriteOff = split.WrittenOff, Rest = split.Credit + split.Refund, MaxRefund = split.MaxRefund,
				StockItems = stock, PlanNote = PlanText(await PlanChangesAsync(context, row, false, cancellationToken)),
			});
		}

		public async Task<ReturnResult<OrderReturnsDto>> SettleAsync(int companyId, int userId, int returnId, ReturnSettleDto request, CancellationToken cancellationToken)
		{
			var feeReason = QuoteRules.Normalize(request.FeeReason);
			if (feeReason is { Length: > ReturnLimits.Reason }) return ReturnResult<OrderReturnsDto>.Invalid("FeeReason", $"At most {ReturnLimits.Reason} characters.");
			if (CardNumberRule.HoldsFullCard(feeReason)) return ReturnResult<OrderReturnsDto>.Invalid("FeeReason", CardNumberRule.FullCardMessage);

			var done = await StockTransactions.RunAsync<ReturnResult<BillingDocument>>(repository, async () =>
			{
				// The order, then the return; the state is read after both locks, so a second settlement finds it closed.
				var (order, row) = await LockAsync(companyId, true, returnId, cancellationToken);
				if (order == null || row == null) return (ReturnResult<BillingDocument>.Fail(ReturnOutcome.ReturnNotFound), false);
				if (request.Version != DocumentRules.VersionOf(row.LatestUpdate) || !ReturnRules.SellerActions(row).Contains("settle")) return (ReturnResult<BillingDocument>.Fail(ReturnOutcome.Changed), false);
				var fee = request.Fee ?? row.FeeAmount;
				if (fee < 0m || fee > row.FeeAmount || fee != DocumentRules.Round2(fee)) return (ReturnResult<BillingDocument>.Invalid("Fee", $"The fee can only be lowered, from {row.FeeAmount:0.00} down to 0."), false);
				if (fee < row.FeeAmount && feeReason == null) return (ReturnResult<BillingDocument>.Invalid("FeeReason", "Say why the fee is lower."), false);

				var context = await ReturnContext.ReadAsync(repository, order, cancellationToken);
				// Then the invoice, so that no payment changes the balance while it is split.
				if (context.Invoice is { } billed)
				{
					var billedId = billed.Id;
					await repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM bill_document WHERE \"Id\" = {billedId} FOR UPDATE", cancellationToken);
					context = await ReturnContext.ReadAsync(repository, order, cancellationToken);
				}
				var settlement = await SettlementAsync(context, row, fee, request.Refund, cancellationToken);
				if (settlement.Blocked != null) return (ReturnResult<BillingDocument>.Fail(ReturnOutcome.InvoiceNotIssued, settlement.Blocked), false);
				var split = settlement.Split;
				if (split.TakenOff != request.ExpectedTakenOff || split.Credit + split.Refund != request.ExpectedRest) return (ReturnResult<BillingDocument>.Fail(ReturnOutcome.Changed), false);

				var now = time.GetUtcNow().UtcDateTime;
				var today = await TodayAsync(companyId, cancellationToken);
				var number = ReturnRules.Number(row.Number);
				var item = context.Item(row.LineId)!;

				// Stock first: a movement wants no other unsaved change.
				if (request.StockItemId is { } stockId)
				{
					if (row.ConditionId != ReturnCondition.Unused || !await repository.GetQueryable<StockItem>(x => x.Id == stockId && x.CompanyId == companyId && x.ProductId == item.Line.ProductId && x.ArchivedDate == null).AnyAsync(cancellationToken))
						return (ReturnResult<BillingDocument>.Fail(ReturnOutcome.StockRefused), false);
					var moved = await movements.MoveAsync(companyId, userId, [new StockMove(stockId, row.Quantity, StockMovementType.Return, "Return", number)], cancellationToken);
					if (moved.Outcome != StockOutcome.Done) return (ReturnResult<BillingDocument>.Fail(ReturnOutcome.StockRefused), false);
					row.StockItemId = stockId;
				}

				var plans = await PlanChangesAsync(context, row, true, cancellationToken);
				await ApplyPlansAsync(plans, userId, companyId, today, cancellationToken);
				row.PlanNote = PlanText(plans);

				row.InvoiceId = settlement.Invoice?.Id;
				row.ValueAmount = split.Value;
				row.TakenOffAmount = split.TakenOff;
				row.CreditedAmount = split.Credit;
				row.RefundAmount = split.Refund;
				if (fee < row.FeeAmount)
				{
					row.FinalFeeAmount = fee;
					row.FeeReason = feeReason;
					row.FeeChangedByUserId = userId;
					row.FeeChangedAt = now;
				}
				Close(row, now);

				if (split.TakenOff > 0m)
				{
					var invoice = settlement.Invoice!;
					var amount = split.TakenOff;
					var invoiceId = invoice.Id;
					var rows = await repository.GetQueryable<BillingDocument>(d => d.Id == invoiceId && d.StatusId == BillingDocumentStatus.Issued && d.Total - d.PaidAmount - d.WrittenOffAmount >= amount)
						.ExecuteUpdateAsync(s => s.SetProperty(d => d.PaidAmount, d => d.PaidAmount + amount), cancellationToken);
					if (rows != 1) return (ReturnResult<BillingDocument>.Fail(ReturnOutcome.Changed), false);
					var payment = new BillingPayment
					{
						SellerCompanyId = companyId, BuyerCompanyId = invoice.BuyerCompanyId, InvoiceId = invoiceId, Number = await numbers.NextAsync(companyId, BillingDocumentType.Payment, today.Year, cancellationToken),
						Amount = amount, PaymentDate = today, MethodId = BillingPaymentMethod.Return, Reference = number, ReturnId = row.Id, CreatedByUserId = userId, CreationDate = now,
					};
					repository.Create(payment);
					await repository.SaveAsync(cancellationToken);
					repository.Create(new BillingDocumentEvent { DocumentId = invoiceId, EventTypeId = BillingDocumentEventType.PaymentRecorded, UserId = userId, CreationDate = now, PaymentId = payment.Id, Amount = amount });
				}
				if (split.Credit > 0m)
				{
					// The lock and the numbering of Discounts & Credits.
					await repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({DiscountsService.CreditLockClass}, {companyId})", cancellationToken);
					repository.Create(new BillingAccountCredit
					{
						SellerCompanyId = companyId, BuyerCompanyId = row.BuyerCompanyId, Amount = split.Credit, Reason = $"Return {number}", ReturnId = row.Id, CreatedByUserId = userId, CreationDate = now,
						Number = (await repository.GetQueryable<BillingAccountCredit>(c => c.SellerCompanyId == companyId).MaxAsync(c => (int?)c.Number, cancellationToken) ?? 0) + 1,
					});
				}
				if (split.Refund > 0m)
					repository.Create(new BillingDocumentEvent { DocumentId = settlement.Invoice!.Id, EventTypeId = BillingDocumentEventType.RefundRecorded, UserId = userId, CreationDate = now, Amount = split.Refund, Note = $"Return {number}" });

				var parts = new List<string>();
				if (settlement.NothingBilled) parts.Add(NothingBilledText);
				if (split.TakenOff > 0m) parts.Add($"{Dollars(split.TakenOff)} taken off the invoice");
				if (split.WrittenOff > 0m) parts.Add($"{Dollars(split.WrittenOff)} covered by the write-off");
				if (split.Credit > 0m) parts.Add($"{Dollars(split.Credit)} added as account credit");
				if (split.Refund > 0m) parts.Add($"refund of {Dollars(split.Refund)} recorded");
				if (fee > 0m && !settlement.NothingBilled) parts.Add($"restocking fee {Dollars(fee)}");
				Event(row, userId, now, $"Settled: {(parts.Count == 0 ? "nothing to give back" : string.Join(", ", parts))}", row.FinalFeeAmount != null ? $"Fee lowered from {Dollars(row.FeeAmount)} to {Dollars(fee)}: {feeReason}" : null);
				await repository.SaveAsync(cancellationToken);
				await TellAsync(order, true, userId, "return settled", now, cancellationToken);
				return (ReturnResult<BillingDocument>.Ok(order), true);
			}, cancellationToken);
			return await AnswerAsync(done, true, cancellationToken);
		}

		private static string Dollars(decimal amount) => "$" + amount.ToString("#,##0.00", System.Globalization.CultureInfo.InvariantCulture);

		/// <summary>What the money of a return would do now.</summary>
		private async Task<Settlement> SettlementAsync(ReturnContext context, BillingReturn row, decimal fee, bool asRefund, CancellationToken cancellationToken)
		{
			var nothing = new ReturnRules.Split(0m, 0m, 0m, 0m, 0m, 0m, 0m);
			var invoice = context.Invoice;
			if (invoice != null && invoice.StatusId == BillingDocumentStatus.Draft) return new(nothing, "Issue the invoice first.", false, invoice);
			var item = context.Item(row.LineId)!;
			// A voided draft can be made again and then bills every unit, so nothing is closed without an invoice.
			if (invoice == null && item.Line.LineAmount > 0m) return new(nothing, NoInvoiceText, false, null);
			var productLines = context.InvoiceLines.Where(l => l.ProductId == item.Line.ProductId).ToList();
			if (invoice == null || productLines.Count == 0) return new(nothing, null, true, invoice);

			var discount = invoice.DiscountPercent ?? 0m;
			var taxable = item.Sales.Taxable;
			decimal WithTax(decimal net) => net + (taxable ? DocumentRules.TaxOf(net, invoice.TaxRate) : 0m);
			var value = WithTax(ReturnRules.Net(row.Quantity, context.InvoiceLine(item)!.UnitPrice, discount));
			var charged = WithTax(DocumentRules.Round2(productLines.Sum(l => l.LineAmount) * (100m - discount) / 100m));

			var others = await repository.GetQueryable<BillingReturn>(r => r.InvoiceId == invoice.Id && r.Id != row.Id).AsNoTracking()
				.Select(r => new { r.LineId, r.Quantity, r.ValueAmount, Fee = r.FinalFeeAmount ?? r.FeeAmount, r.TakenOffAmount, r.CreditedAmount, r.RefundAmount }).ToListAsync(cancellationToken);
			var sameProduct = context.Items.Where(i => i.Line.ProductId == item.Line.ProductId).Select(i => i.Line.Id).ToHashSet();
			// An invoice with a tax row gives back what it charged for these units: their part of the net and of the state and local tax. Counted up over the
			// returns, so that all units together give back exactly the charge.
			var taxRow = await repository.GetQueryable<BillingInvoiceTax>(t => t.DocumentId == invoice.Id).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (taxRow != null)
			{
				charged = await InvoiceTaxes.ChargedAsync(repository, invoice, taxRow, context.InvoiceLines, item.Line.ProductId, cancellationToken);
				var gross = productLines.Sum(l => l.LineAmount);
				decimal Gross(int lineId, decimal quantity) => quantity * context.InvoiceLine(context.Item(lineId)!)!.UnitPrice;
				var before = others.Where(r => sameProduct.Contains(r.LineId)).Sum(r => Gross(r.LineId, r.Quantity));
				decimal UpTo(decimal part) => gross == 0m ? 0m : DocumentRules.Round2(charged * Math.Min(part, gross) / gross);
				value = UpTo(before + Gross(row.LineId, row.Quantity)) - UpTo(before);
			}
			// What an earlier return used of the write-off: what it was worth and did not get otherwise.
			decimal Covered(decimal worth, decimal got) => Math.Max(0m, worth - got);
			var earlier = others.Select(r => new { r.LineId, Got = r.TakenOffAmount + r.CreditedAmount + r.RefundAmount, Covered = invoice.WrittenOffAmount > 0m ? Covered(r.ValueAmount - r.Fee, r.TakenOffAmount + r.CreditedAmount + r.RefundAmount) : 0m }).ToList();
			var writtenOffLeft = invoice.WrittenOffAmount - earlier.Sum(r => r.Covered);
			var mine = earlier.Where(r => sameProduct.Contains(r.LineId)).ToList();
			var given = mine.Sum(r => r.Got) + Math.Min(mine.Sum(r => r.Covered), invoice.WrittenOffAmount);
			var payments = await repository.GetQueryable<BillingPayment>(p => p.InvoiceId == invoice.Id && !p.IsVoid).AsNoTracking().Select(p => new { p.MethodId, p.Amount }).ToListAsync(cancellationToken);
			var creditPaid = payments.Where(p => p.MethodId == BillingPaymentMethod.AccountCredit).Sum(p => p.Amount);
			var moneyPaid = payments.Where(p => p.MethodId != BillingPaymentMethod.AccountCredit && p.MethodId != BillingPaymentMethod.Return).Sum(p => p.Amount);
			var balance = invoice.StatusId == BillingDocumentStatus.Issued ? invoice.Total - invoice.PaidAmount - invoice.WrittenOffAmount : 0m;
			var split = ReturnRules.Money(value, fee, charged - given, balance, writtenOffLeft, moneyPaid, creditPaid, others.Sum(r => r.CreditedAmount), others.Sum(r => r.RefundAmount), asRefund);
			return new(split, null, false, invoice);
		}

		/// <summary>The plans the returned devices need, as many units as are returned. <paramref name="lockCharges"/>: when they are to change, after the order and the invoice.</summary>
		private async Task<List<PlanChange>> PlanChangesAsync(ReturnContext context, BillingReturn row, bool lockCharges, CancellationToken cancellationToken)
		{
			var required = context.Item(row.LineId)!.Sales.RequiredProductId;
			var result = new List<PlanChange>();
			if (required == null) return result;
			var orderId = row.OrderId;
			var charges = lockCharges
				? await repository.DbContext.Set<BillingRecurringCharge>().FromSql($"SELECT * FROM bill_recurring_charge WHERE \"OrderId\" = {orderId} ORDER BY \"Id\" FOR UPDATE").ToListAsync(cancellationToken)
				: await repository.GetQueryable<BillingRecurringCharge>(c => c.OrderId == orderId).AsNoTracking().ToListAsync(cancellationToken);
			var chargeIds = charges.Select(c => c.Id).ToList();
			var onInvoice = chargeIds.Count == 0 ? [] : (await repository.GetQueryable<BillingRecurringChargeMonth>(m => chargeIds.Contains(m.ChargeId)).Select(m => m.ChargeId)
				.Union(repository.GetQueryable<BillingRecurringFirstDays>(d => chargeIds.Contains(d.ChargeId)).Select(d => d.ChargeId)).ToListAsync(cancellationToken)).ToHashSet();
			var left = row.Quantity;
			foreach (var line in context.Items.Where(i => i.Line.IsRecurring && i.Line.ProductId == required))
			{
				var units = Math.Min(left, (int)Math.Floor(line.Line.Quantity) - (line.Progress?.ReturnedUnits ?? 0));
				if (units <= 0) continue;
				var charge = charges.FirstOrDefault(c => c.OrderLineId == line.Line.Id);
				result.Add(new PlanChange(line, units, charge, charge != null && onInvoice.Contains(charge.Id)));
				left -= units;
			}
			return result;
		}

		/// <summary>A plan that is on no invoice yet gets smaller; at nothing left it is stopped, as the cancellation of an order does.</summary>
		private async Task ApplyPlansAsync(List<PlanChange> plans, int userId, int companyId, DateOnly today, CancellationToken cancellationToken)
		{
			foreach (var plan in plans.Where(p => !p.Billed))
			{
				var lineId = plan.Line.Line.Id;
				var progress = await repository.GetQueryable<BillingOrderLineProgress>(p => p.LineId == lineId).FirstOrDefaultAsync(cancellationToken);
				if (progress == null)
				{
					progress = new BillingOrderLineProgress { LineId = lineId };
					repository.Create(progress);
				}
				progress.ReturnedUnits += plan.Units;
				progress.UpdatedByUserId = userId;
				if (plan.Charge is not { } charge || charge.StoppedFrom != null) continue;
				var left = charge.Quantity - plan.Units;
				if (left > 0m)
				{
					charge.MonthlyAmount = DocumentRules.Round2(charge.MonthlyAmount * left / charge.Quantity);
					charge.Quantity = left;
				}
				else
				{
					var month = DocumentRules.FirstOfMonth(today);
					charge.StoppedFrom = month < charge.StartMonth ? charge.StartMonth : month;
					repository.Create(new BillingRecurringPause { ChargeId = charge.Id, FromMonth = month });
				}
			}
		}

		private static string? PlanText(List<PlanChange> plans)
		{
			var billing = plans.Where(p => p.Billed && p.Charge!.StoppedFrom == null).Select(p => $"{p.Units} × {p.Line.Line.Name} still bills. Stop it on Recurring charges.").ToList();
			return billing.Count == 0 ? null : string.Join(' ', billing);
		}
	}
}
