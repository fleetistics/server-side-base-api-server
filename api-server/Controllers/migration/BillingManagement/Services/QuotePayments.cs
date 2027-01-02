using System.Globalization;
using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Companies.refs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>How a customer says it will pay: what a quote offers, and where a purchase order number shows up. Nothing here charges anything.</summary>
	public static class QuotePayments
	{
		private static readonly short[] Standard = [QuotePayMethod.Card, QuotePayMethod.Ach, QuotePayMethod.Check];

		public static string Name(short id) => id switch
		{
			QuotePayMethod.Card => "Credit card",
			QuotePayMethod.Ach => "ACH",
			QuotePayMethod.Check => "Check",
			QuotePayMethod.PurchaseOrder => "Purchase order",
			_ => "",
		};

		public static bool IsKnown(short id) => id is >= QuotePayMethod.Card and <= QuotePayMethod.PurchaseOrder;

		/// <summary>What the signer may choose. Nothing stored = all the account may use.</summary>
		public static List<short> Offered(IReadOnlyCollection<short> stored, bool purchaseOrdersAllowed)
		{
			var offered = (stored.Count == 0 ? Standard.Append(QuotePayMethod.PurchaseOrder) : stored).Where(m => m != QuotePayMethod.PurchaseOrder || purchaseOrdersAllowed).Distinct().Order().ToList();
			return offered.Count > 0 ? offered : [.. Standard];
		}

		public static string FeeNote(decimal rate) => $"An application access fee of ${rate.ToString("0.00", CultureInfo.InvariantCulture)} per device per month is added to monthly invoices.";

		/// <summary>The fee text of a quote for this buyer, when the seller is the operator and the account's fee is on; null otherwise.</summary>
		public static async Task<string?> FeeNoteAsync(IRepository repository, int sellerId, bool feeEnabled, decimal rate, CancellationToken cancellationToken) =>
			feeEnabled && rate > 0 && await repository.GetQueryable<Company>(c => c.Id == sellerId && c.PermissionLevelId == CompanyPermissionLevel.SiteOwner).AnyAsync(cancellationToken) ? FeeNote(rate) : null;

		/// <summary>
		/// The purchase order numbers of one monthly invoice: those of the billed orders, only while the account may pay by purchase order and the order's purchase order has not expired before the
		/// billed month. Several different numbers are all shown.
		/// </summary>
		public static async Task<string?> MonthlyNumbersAsync(IRepository repository, int sellerId, int buyerId, List<int> orderIds, DateOnly month, CancellationToken cancellationToken)
		{
			if (!await repository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == sellerId && a.CompanyId == buyerId && a.PurchaseOrdersAllowed).AnyAsync(cancellationToken)) return null;
			var orders = await repository.GetQueryable<BillingDocument>(d => orderIds.Contains(d.Id) && d.PurchaseOrderNumber != null).AsNoTracking().OrderBy(d => d.Id)
				.Select(d => new { d.SourceQuoteId, d.PurchaseOrderNumber }).ToListAsync(cancellationToken);
			if (orders.Count == 0) return null;
			var quoteIds = orders.Where(o => o.SourceQuoteId != null).Select(o => o.SourceQuoteId!.Value).ToList();
			var expired = (await repository.GetQueryable<BillingQuoteSignature>(s => quoteIds.Contains(s.DocumentId) && s.PurchaseOrderExpiry != null && s.PurchaseOrderExpiry < month).AsNoTracking()
				.Select(s => s.DocumentId).ToListAsync(cancellationToken)).ToHashSet();
			var numbers = orders.Where(o => o.SourceQuoteId == null || !expired.Contains(o.SourceQuoteId.Value)).Select(o => o.PurchaseOrderNumber!).Distinct().ToList();
			return numbers.Count == 0 ? null : string.Join(", ", numbers);
		}

		/// <summary>The method the customer named when it signed the quote behind an order; null for older signatures and unsigned orders.</summary>
		public static async Task<string?> PreferredOfOrderAsync(IRepository repository, int? orderId, CancellationToken cancellationToken)
		{
			if (orderId == null) return null;
			var method = await (from d in repository.GetQueryable<BillingDocument>(d => d.Id == orderId).AsNoTracking()
								join s in repository.GetQueryable<BillingQuoteSignature>().AsNoTracking() on d.SourceQuoteId equals (int?)s.DocumentId
								select s.PaymentMethodId).FirstOrDefaultAsync(cancellationToken);
			return method is { } id ? Name(id) : null;
		}
	}
}
