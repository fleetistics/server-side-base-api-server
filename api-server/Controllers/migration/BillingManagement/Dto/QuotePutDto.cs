using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	/// <summary>Replaces a draft: the whole form plus the Version the client loaded (required). <c>Send</c> true = Save and Mark Sent.</summary>
	public class QuotePutDto : QuoteCreateDto
	{
		/// <summary>The <c>Version</c> of the quote as loaded, sent back unchanged.</summary>
		public long? Version { get; set; }

		public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (QuoteRules.CheckVersion(Version) is { } error) yield return error;
			foreach (var e in base.Validate(validationContext)) yield return e;
		}
	}
}
