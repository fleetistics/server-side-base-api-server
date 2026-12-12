using System.ComponentModel.DataAnnotations;
using db_model.BillingManagement;

namespace api_server.BillingManagement
{
	/// <summary>Query of the seller's recurring charges. Status: all (default), active, stopped. Sort: account (default), service, amount, since. Descending default false.</summary>
	public class RecurringChargeListQuery : IValidatableObject
	{
		public string? Search { get; set; }
		public string? Status { get; set; }
		public string? Sort { get; set; }
		public bool Descending { get; set; }
		public int Page { get; set; } = 1;
		public int PageSize { get; set; } = InvoiceLimits.DefaultPageSize;

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => PurchaseRules.Check(this);
	}
}
