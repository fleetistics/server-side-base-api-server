using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The whole quote form. The buyer company is derived from the buyer contact. IssueDate and ExpiryDate are required (years 2000..2099, expiry not before issue),
	/// 1..100 lines, notes at most 2,000 each. <c>Send</c> false saves a draft, true creates the quote as sent.
	/// </summary>
	public class QuoteCreateDto : IValidatableObject
	{
		public int BuyerContactUserId { get; set; }
		public DateOnly? IssueDate { get; set; }
		public DateOnly? ExpiryDate { get; set; }
		public List<QuoteLineInDto>? Lines { get; set; }
		public string? CustomerNotes { get; set; }
		public string? InternalNotes { get; set; }
		public bool Send { get; set; }

		// No attribute checks on this body (they would stop MVC from running this method and hide the other field errors):
		// every rule lives in QuoteRules.Check so all errors come back at once.
		public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => QuoteRules.Check(this);
	}
}
