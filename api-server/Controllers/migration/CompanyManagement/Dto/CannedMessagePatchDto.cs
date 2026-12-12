using System.ComponentModel.DataAnnotations;
using db_model.CompanyManagement;
using exs.commons.Json;

namespace api_server.CompanyManagement
{
	/// <summary>Partial update: only the fields sent change. A sent null or blank Title or Message is refused (400 with the field key); an empty body changes nothing.</summary>
	public class CannedMessagePatchDto : IValidatableObject
	{
		public Optional<string> Title { get; set; }
		public Optional<string> Message { get; set; }

		// Optional<T> skips the implicit attribute checks, so the rules (and the raw cap) are written here.
		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (Title.IsSet)
				foreach (var r in CompanyText.Check(Title.Value, nameof(Title), CannedMessageLimits.Title, CannedMessageLimits.RawSlack, required: true)) yield return r;
			if (Message.IsSet)
				foreach (var r in CompanyText.Check(Message.Value, nameof(Message), CannedMessageLimits.Message, CannedMessageLimits.RawSlack, required: true)) yield return r;
		}
	}
}
