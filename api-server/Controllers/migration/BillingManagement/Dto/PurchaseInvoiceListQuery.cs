using System.ComponentModel.DataAnnotations;
using db_model.BillingManagement;

namespace api_server.BillingManagement
{
	/// <summary>Query of the buyer's invoices. Status: all (default), open, partial, past-due, paid, void, closed, unpaid (balance above 0), paid-year (with a payment counted in PaidThisYear). Source: order, recurring, manual. Sort: date (default), due, amount, seller.</summary>
	public class PurchaseInvoiceListQuery : IValidatableObject
	{
		public string? Search { get; set; }
		public string? Status { get; set; }
		public int? SellerCompanyId { get; set; }
		public string? Source { get; set; }
		public string? Sort { get; set; }
		public bool Descending { get; set; } = true;
		public int Page { get; set; } = 1;
		public int PageSize { get; set; } = InvoiceLimits.DefaultPageSize;

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => PurchaseRules.Check(this);
	}
}
