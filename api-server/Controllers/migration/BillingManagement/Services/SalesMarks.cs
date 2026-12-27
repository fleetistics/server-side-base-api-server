using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>
	/// What the Billing services ask about sales quotes and their orders. A quote is a sales quote when it has a <c>bill_sales_quote</c> row, made with the quote and never removed;
	/// for every other document each answer here leaves the old behaviour as it was.
	/// </summary>
	public static class SalesMarks
	{
		public static Task<bool> IsSalesQuoteAsync(IRepository repository, int quoteId, CancellationToken cancellationToken) =>
			repository.GetQueryable<BillingSalesQuote>(s => s.DocumentId == quoteId).AsNoTracking().AnyAsync(cancellationToken);

		/// <summary>True when the seller's order was made from a sales quote.</summary>
		public static Task<bool> IsSalesOrderAsync(IRepository repository, int sellerId, int orderId, CancellationToken cancellationToken) =>
			QuoteOfOrder(repository, sellerId, orderId).AnyAsync(cancellationToken);

		/// <summary>The products of a sales order's one-time lines that are not taxable; empty for any other order.</summary>
		public static async Task<HashSet<int>> UntaxedProductsAsync(IRepository repository, int orderId, CancellationToken cancellationToken) =>
			(await (from l in repository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == orderId && !l.IsRecurring && l.ProductId != null).AsNoTracking()
					join s in repository.GetQueryable<BillingSalesLine>().AsNoTracking() on l.Id equals s.LineId
					where !s.Taxable
					select l.ProductId!.Value).ToListAsync(cancellationToken)).ToHashSet();

		/// <summary>The totals of an invoice with the untaxed lines taken out of the taxable base, after their share of the discount.</summary>
		public static DocumentRules.DocumentTotals WithoutTaxOn(DocumentRules.DocumentTotals totals, decimal untaxedAmount, decimal discountPercent, decimal shippingCost, decimal ratePercent)
		{
			var net = totals.Subtotal - totals.DiscountAmount + shippingCost;
			var tax = DocumentRules.TaxOf(net - DocumentRules.Round2(untaxedAmount * (100m - discountPercent) / 100m), ratePercent);
			return totals with { TaxAmount = tax, Total = net + tax };
		}

		/// <summary>
		/// At the issue of a sales order's invoice, in the caller's transaction: the credit set aside for the quote is released, used on the invoice up to its total and recorded as one
		/// payment with the method Account credit. A draft cannot hold a payment, so this is the first moment it can.
		/// </summary>
		public static async Task UseCreditAsync(IRepository repository, IDocumentNumberService numbers, int sellerId, int orderId, int invoiceId, int userId, DateOnly issueDate, DateOnly today, DateTime now,
			CancellationToken cancellationToken)
		{
			var quoteId = await QuoteOfOrder(repository, sellerId, orderId).Select(s => (int?)s.DocumentId).FirstOrDefaultAsync(cancellationToken);
			if (quoteId == null) return;
			var held = await repository.GetQueryable<BillingAccountCreditEntry>(e => e.DocumentId == quoteId && e.KindId == CreditEntryKind.SetAside && e.ReleasedAt == null)
				.OrderBy(e => e.CreditId).ThenBy(e => e.Id).AsNoTracking().ToListAsync(cancellationToken);
			if (held.Count == 0) return;
			foreach (var creditId in held.Select(e => e.CreditId).Distinct().Order())
				await repository.DbContext.Set<BillingAccountCredit>().FromSql($"SELECT * FROM bill_account_credit WHERE \"Id\" = {creditId} FOR UPDATE").AsNoTracking().ToListAsync(cancellationToken);
			var ids = held.Select(e => e.Id).ToList();
			await repository.GetQueryable<BillingAccountCreditEntry>(e => ids.Contains(e.Id) && e.ReleasedAt == null)
				.ExecuteUpdateAsync(s => s.SetProperty(e => e.ReleasedAt, (DateTime?)now), cancellationToken);

			var invoice = await repository.GetQueryable<BillingDocument>(d => d.Id == invoiceId).AsNoTracking().Select(d => new { d.Total, d.BuyerCompanyId }).SingleAsync(cancellationToken);
			var remaining = invoice.Total;
			foreach (var entry in held)
			{
				var take = Math.Min(remaining, entry.Amount);
				if (take <= 0) break;
				repository.Create(new BillingAccountCreditEntry { CreditId = entry.CreditId, DocumentId = invoiceId, KindId = CreditEntryKind.Used, Amount = take, CreatedByUserId = userId, CreationDate = now });
				remaining -= take;
			}
			var amount = invoice.Total - remaining;
			if (amount <= 0) return;
			await repository.GetQueryable<BillingDocument>(d => d.Id == invoiceId).ExecuteUpdateAsync(s => s.SetProperty(d => d.PaidAmount, d => d.PaidAmount + amount), cancellationToken);
			var payment = new BillingPayment
			{
				SellerCompanyId = sellerId, BuyerCompanyId = invoice.BuyerCompanyId, InvoiceId = invoiceId, Number = await numbers.NextAsync(sellerId, BillingDocumentType.Payment, today.Year, cancellationToken),
				Amount = amount, PaymentDate = issueDate, MethodId = BillingPaymentMethod.AccountCredit, CreatedByUserId = userId, CreationDate = now,
			};
			repository.Create(payment);
			await repository.SaveAsync(cancellationToken);
			repository.Create(new BillingDocumentEvent { DocumentId = invoiceId, EventTypeId = BillingDocumentEventType.PaymentRecorded, UserId = userId, CreationDate = now, PaymentId = payment.Id, Amount = amount });
		}

		/// <summary>A voided invoice of a sales order gives back the credit still set aside for its quote (a draft holds it): the order gets no second invoice.</summary>
		public static async Task ReleaseSetAsideAsync(IRepository repository, int sellerId, int orderId, DateTime now, CancellationToken cancellationToken)
		{
			var quoteId = await QuoteOfOrder(repository, sellerId, orderId).Select(s => (int?)s.DocumentId).FirstOrDefaultAsync(cancellationToken);
			if (quoteId == null) return;
			await repository.GetQueryable<BillingAccountCreditEntry>(e => e.DocumentId == quoteId && e.KindId == CreditEntryKind.SetAside && e.ReleasedAt == null)
				.ExecuteUpdateAsync(s => s.SetProperty(e => e.ReleasedAt, (DateTime?)now), cancellationToken);
		}

		/// <summary>A voided account credit payment gives the credit back, in the caller's transaction.</summary>
		public static Task ReleaseUsedCreditAsync(IRepository repository, int invoiceId, DateTime now, CancellationToken cancellationToken) =>
			repository.GetQueryable<BillingAccountCreditEntry>(e => e.DocumentId == invoiceId && e.KindId == CreditEntryKind.Used && e.ReleasedAt == null)
				.ExecuteUpdateAsync(s => s.SetProperty(e => e.ReleasedAt, (DateTime?)now), cancellationToken);

		private static IQueryable<BillingSalesQuote> QuoteOfOrder(IRepository repository, int sellerId, int orderId) =>
			from o in repository.GetQueryable<BillingDocument>(o => o.Id == orderId && o.SellerCompanyId == sellerId && o.DocumentTypeId == BillingDocumentType.Order).AsNoTracking()
			join s in repository.GetQueryable<BillingSalesQuote>().AsNoTracking() on o.SourceQuoteId equals (int?)s.DocumentId
			select s;
	}
}
