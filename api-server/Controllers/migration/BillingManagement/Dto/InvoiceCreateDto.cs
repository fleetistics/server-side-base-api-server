using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	/// <summary>New Invoice: the buyer account and a person of it. The draft gets one blank line.</summary>
	public class InvoiceCreateDto : IValidatableObject
	{
		public int BuyerCompanyId { get; set; }
		public int BuyerContactUserId { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => InvoiceRules.Check(this);
	}
}
