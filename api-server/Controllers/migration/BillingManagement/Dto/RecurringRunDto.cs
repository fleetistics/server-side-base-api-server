using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	public class RecurringRunDto : IValidatableObject
	{
		/// <summary>Any day of the month to bill (normalised to its first day); not after the current month in the seller's zone; year 2000..2099.</summary>
		public DateOnly Month { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => InvoiceRules.Check(this);
	}
}
