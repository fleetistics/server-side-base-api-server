using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	/// <summary>Query of the Billing Dashboard. Range: 3, 6 (default) or 12 months.</summary>
	public class BillingDashboardQuery : IValidatableObject
	{
		public int Range { get; set; } = 6;

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => PurchaseRules.Check(this);
	}
}
