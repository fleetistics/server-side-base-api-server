using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	/// <summary>The body of Mark sent: the Version the user saw.</summary>
	public class QuoteVersionDto : IValidatableObject
	{
		public long? Version { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (QuoteRules.CheckVersion(Version) is { } error) yield return error;
		}
	}
}
