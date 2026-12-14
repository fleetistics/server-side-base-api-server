using System.ComponentModel.DataAnnotations;
using db_model.CompanyManagement;

namespace api_server.CompanyManagement
{
	/// <summary>The rules of a link, shared by the create and patch bodies. Pure.</summary>
	public static class LinkRules
	{
		public static IEnumerable<ValidationResult> CheckName(string? raw) =>
			CompanyText.Check(raw, "Name", LinkLimits.Name, LinkLimits.RawSlack, required: true);

		public static IEnumerable<ValidationResult> CheckDescription(string? raw) =>
			CompanyText.Check(raw, "Description", LinkLimits.Description, LinkLimits.RawSlack, required: false);

		public static IEnumerable<ValidationResult> CheckExpiration(DateOnly? date)
		{
			if (date is { } d && (d < LinkLimits.MinDate || d > LinkLimits.MaxDate))
				yield return new ValidationResult("ExpirationDate must be between 1900-01-01 and 2199-12-31.", ["ExpirationDate"]);
		}

		public static IEnumerable<ValidationResult> CheckUrl(string? raw)
		{
			var errors = CompanyText.Check(raw, "Url", LinkLimits.Url, LinkLimits.RawSlack, required: true).ToList();
			foreach (var e in errors) yield return e;
			if (errors.Count == 0 && !IsValidUrl(raw!.Trim()))
				yield return new ValidationResult("Url must be a full web address starting with http:// or https://, without spaces or a user name and password.", ["Url"]);
		}

		/// <summary>
		/// On the trimmed text: an absolute URL that <see cref="Uri.TryCreate(string?, UriKind, out Uri?)"/> accepts, scheme http or https (any letter case), a host, no white space or
		/// control character anywhere, and no user name or password. The text is stored as entered; the database repeats the scheme and host start as a backstop.
		/// </summary>
		public static bool IsValidUrl(string text)
		{
			if (text.Length == 0 || text.Length > LinkLimits.Url) return false;
			if (text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) return false;
			if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)) return false;
			if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
			return uri.Host.Length > 0 && uri.UserInfo.Length == 0;
		}

		public static LinkDto ToDto(Link l) => new()
		{
			Id = l.Id, Name = l.Name, Url = l.Url, Description = l.Description, ExpirationDate = l.ExpirationDate, CreationDate = l.CreationDate,
		};
	}
}
