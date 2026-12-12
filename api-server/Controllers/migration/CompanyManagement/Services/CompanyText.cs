using System.ComponentModel.DataAnnotations;

namespace api_server.CompanyManagement
{
	/// <summary>
	/// Text rules shared by the create and patch bodies of this area. Lengths are UTF-16 code units after trimming (what JavaScript's .length counts);
	/// the raw input is capped at limit + slack so a huge body is refused before it is trimmed.
	/// </summary>
	public static class CompanyText
	{
		public static string? Normalize(string? value) => value?.Trim();

		/// <summary>Null when the text is empty after trimming, otherwise the trimmed text.</summary>
		public static string? NormalizeOptional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		/// <summary>The errors of one text field. <paramref name="raw"/> null (a sent null on a field that refuses it) counts as missing.</summary>
		public static IEnumerable<ValidationResult> Check(string? raw, string field, int limit, int slack, bool required)
		{
			if (raw == null)
			{
				if (required) yield return new ValidationResult($"{field} is required.", [field]);
				yield break;
			}
			if (raw.Length > limit + slack)
			{
				yield return new ValidationResult($"{field} must be at most {limit} characters.", [field]);
				yield break;
			}
			var length = raw.Trim().Length;
			if (length == 0 && required) yield return new ValidationResult($"{field} is required.", [field]);
			else if (length > limit) yield return new ValidationResult($"{field} must be at most {limit} characters.", [field]);
		}
	}
}
