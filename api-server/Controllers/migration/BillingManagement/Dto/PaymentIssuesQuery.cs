using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	/// <summary>Query of Payment Issues. Stage: all (default), past-due, serious, critical, suspended, watch, resolved. Only resolved shows resolved issues. Search: account name or number. Both only narrow the items.</summary>
	public class PaymentIssuesQuery : IValidatableObject
	{
		public string? Stage { get; set; }
		public string? Search { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => PurchaseRules.Check(this);
	}
}
