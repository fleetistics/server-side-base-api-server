using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	public class InvoiceIssueDto : IValidatableObject
	{
		/// <summary>The <c>Version</c> of the draft the user saw. Required.</summary>
		public long? Version { get; set; }
		/// <summary>Default today in the seller's zone; not after today; year 2000..2099.</summary>
		public DateOnly? IssueDate { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => InvoiceRules.Check(this);
	}
}
