using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	/// <summary>The body of void invoice, close invoice and void payment.</summary>
	public class InvoiceReasonDto : IValidatableObject
	{
		/// <summary>Required, trimmed 1..500.</summary>
		public string? Reason { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => InvoiceRules.Check(this);
	}
}
