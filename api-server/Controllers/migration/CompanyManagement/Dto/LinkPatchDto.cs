using System.ComponentModel.DataAnnotations;
using exs.commons.Json;

namespace api_server.CompanyManagement
{
	/// <summary>
	/// Partial update: only the fields sent change. A sent null or blank Name or Url is refused (400 with the field key). Description null or blank clears it;
	/// ExpirationDate null makes the link Indefinite. An empty body changes nothing.
	/// </summary>
	public class LinkPatchDto : IValidatableObject
	{
		public Optional<string> Name { get; set; }
		public Optional<string> Url { get; set; }
		public Optional<string?> Description { get; set; }
		public Optional<DateOnly?> ExpirationDate { get; set; }

		// Optional<T> skips the implicit attribute checks, so the rules (and the raw cap) are written here.
		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (Name.IsSet) foreach (var r in LinkRules.CheckName(Name.Value)) yield return r;
			if (Url.IsSet) foreach (var r in LinkRules.CheckUrl(Url.Value)) yield return r;
			if (Description.IsSet) foreach (var r in LinkRules.CheckDescription(Description.Value)) yield return r;
			if (ExpirationDate.IsSet) foreach (var r in LinkRules.CheckExpiration(ExpirationDate.Value)) yield return r;
		}
	}
}
