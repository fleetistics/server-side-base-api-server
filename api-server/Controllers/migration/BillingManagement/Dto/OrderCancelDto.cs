using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	public class OrderCancelDto : IValidatableObject
	{
		/// <summary>Required, trimmed 1..500.</summary>
		public string? Reason { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => OrderRules.Check(this);
	}
}
