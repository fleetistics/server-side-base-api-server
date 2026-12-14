using System.ComponentModel.DataAnnotations;
using db_model.CompanyManagement;

namespace api_server.CompanyBroadcasts
{
	/// <summary>The text to send to all employees: plain text, trimmed, 1..300 characters (UTF-16 units).</summary>
	public class BroadcastCreateDto : IValidatableObject
	{
		[Required, MaxLength(BroadcastLimits.Message + BroadcastLimits.RawSlack)]
		public string? Message { get; set; }

		// Runs only when the attribute checks pass: the trimmed length.
		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			var length = Message!.Trim().Length;
			if (length == 0) yield return new ValidationResult("Message is required.", [nameof(Message)]);
			else if (length > BroadcastLimits.Message) yield return new ValidationResult($"Message must be at most {BroadcastLimits.Message} characters.", [nameof(Message)]);
		}
	}
}
