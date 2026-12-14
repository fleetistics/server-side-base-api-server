using System.ComponentModel.DataAnnotations;
using db_model.CompanyManagement;

namespace api_server.CompanyManagement
{
	/// <summary>A new canned message. Both texts are plain text, trimmed; Title 1..60 (unique per company, case-insensitive), Message 1..300.</summary>
	public class CannedMessageCreateDto : IValidatableObject
	{
		[Required, MaxLength(CannedMessageLimits.Title + CannedMessageLimits.RawSlack)]
		public string? Title { get; set; }

		[Required, MaxLength(CannedMessageLimits.Message + CannedMessageLimits.RawSlack)]
		public string? Message { get; set; }

		// Runs only when the attribute checks pass: the trimmed lengths.
		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
			CompanyText.Check(Title, nameof(Title), CannedMessageLimits.Title, CannedMessageLimits.RawSlack, required: true)
				.Concat(CompanyText.Check(Message, nameof(Message), CannedMessageLimits.Message, CannedMessageLimits.RawSlack, required: true));
	}
}
