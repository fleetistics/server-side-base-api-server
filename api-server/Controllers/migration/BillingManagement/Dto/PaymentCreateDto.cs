using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	public class PaymentCreateDto : IValidatableObject
	{
		/// <summary>Above 0, at most 2 decimals, at most the invoice's balance.</summary>
		public decimal Amount { get; set; }
		/// <summary>Default today in the seller's zone; not after today; not before the invoice's issue date.</summary>
		public DateOnly? PaymentDate { get; set; }
		/// <summary>1 Check, 2 Cash, 3 ACH, 4 Card (recorded by hand), 5 Other, 7 Wire.</summary>
		public short MethodId { get; set; }
		/// <summary>At most 100.</summary>
		public string? Reference { get; set; }
		/// <summary>At most 500.</summary>
		public string? Note { get; set; }
		/// <summary>What the method records. Required for card, ACH, check and wire.</summary>
		public PaymentDetailsDto? Details { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => InvoiceRules.Check(this);
	}
}
