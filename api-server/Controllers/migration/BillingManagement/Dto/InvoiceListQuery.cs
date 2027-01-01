using System.ComponentModel.DataAnnotations;
using db_model.BillingManagement;

namespace api_server.BillingManagement
{
	/// <summary>Query of the invoices list. Status: all (default), draft, open, partial, past-due, paid, void, closed, unpaid (issued with a balance above 0), paid-month (with a payment counted in the summary's paid this month). Sort: date (default), due, amount, customer. Archived true = archived and not archived together.</summary>
	public class InvoiceListQuery : IValidatableObject
	{
		public string? Search { get; set; }
		public string? Status { get; set; }
		/// <summary>Only the invoices of this buyer account (item 16, Billing Detail). An id that is not the seller's buyer gives an empty list.</summary>
		public int? BuyerCompanyId { get; set; }
		public bool Archived { get; set; }
		/// <summary>Only the invoices issued in this month (its first day); null = all. The summary stays that of the whole book.</summary>
		public DateOnly? Month { get; set; }
		/// <summary>one-time (not of a monthly run) or monthly; null = all. The summary stays that of the whole book.</summary>
		public string? Kind { get; set; }
		/// <summary>Only invoices of jobs: the rows, the filtered figures and the summary.</summary>
		public bool JobsOnly { get; set; }
		public string? Sort { get; set; }
		public bool Descending { get; set; } = true;
		public int Page { get; set; } = 1;
		public int PageSize { get; set; } = InvoiceLimits.DefaultPageSize;

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => InvoiceRules.Check(this);
	}
}
