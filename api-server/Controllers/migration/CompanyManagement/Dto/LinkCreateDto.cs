using System.ComponentModel.DataAnnotations;
using db_model.CompanyManagement;

namespace api_server.CompanyManagement
{
	/// <summary>A new link. Name 1..100, Url (an absolute http or https URL with a host, no credentials, at most 2,000), Description at most 500 (blank = none), ExpirationDate 1900-01-01..2199-12-31 or absent for Indefinite.</summary>
	public class LinkCreateDto : IValidatableObject
	{
		[Required, MaxLength(LinkLimits.Name + LinkLimits.RawSlack)]
		public string? Name { get; set; }

		[Required, MaxLength(LinkLimits.Url + LinkLimits.RawSlack)]
		public string? Url { get; set; }

		[MaxLength(LinkLimits.Description + LinkLimits.RawSlack)]
		public string? Description { get; set; }

		public DateOnly? ExpirationDate { get; set; }

		// Runs only when the attribute checks pass.
		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
			LinkRules.CheckName(Name).Concat(LinkRules.CheckUrl(Url)).Concat(LinkRules.CheckDescription(Description)).Concat(LinkRules.CheckExpiration(ExpirationDate));
	}
}
