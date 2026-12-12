using System.ComponentModel.DataAnnotations;
using db_model.BillingManagement;

namespace api_server.BillingManagement
{
	/// <summary>The rules of a quote body, shared by create, put and send. One check returns every field error at once. Pure.</summary>
	public static class QuoteRules
	{
		public static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		/// <summary>The errors of the whole form, keyed by DTO property name (lines as <c>Lines[i].Field</c>). Version is checked by <see cref="CheckVersion"/>.</summary>
		public static IEnumerable<ValidationResult> Check(QuoteCreateDto d)
		{
			if (d.BuyerContactUserId <= 0) yield return new ValidationResult("BuyerContactUserId is required.", ["BuyerContactUserId"]);

			var issueOk = false;
			if (d.IssueDate is not { } issue) yield return new ValidationResult("IssueDate is required.", ["IssueDate"]);
			else if (!YearOk(issue)) yield return new ValidationResult($"IssueDate must be in the years {QuoteLimits.FirstYear} to {QuoteLimits.LastYear}.", ["IssueDate"]);
			else issueOk = true;

			if (d.ExpiryDate is not { } expiry) yield return new ValidationResult("ExpiryDate is required.", ["ExpiryDate"]);
			else if (!YearOk(expiry)) yield return new ValidationResult($"ExpiryDate must be in the years {QuoteLimits.FirstYear} to {QuoteLimits.LastYear}.", ["ExpiryDate"]);
			else if (issueOk && expiry < d.IssueDate!.Value) yield return new ValidationResult("ExpiryDate must not be before IssueDate.", ["ExpiryDate"]);

			foreach (var e in Text(d.CustomerNotes, "CustomerNotes", QuoteLimits.Notes)) yield return e;
			foreach (var e in Text(d.InternalNotes, "InternalNotes", QuoteLimits.Notes)) yield return e;

			foreach (var e in CheckLines(d.Lines)) yield return e;
		}

		public static ValidationResult? CheckVersion(long? version) =>
			version is > 0 ? null : new ValidationResult("Version is required and must be the Version of the quote as loaded.", ["Version"]);

		private static bool YearOk(DateOnly date) => date.Year >= QuoteLimits.FirstYear && date.Year <= QuoteLimits.LastYear;

		private static IEnumerable<ValidationResult> CheckLines(List<QuoteLineInDto>? lines)
		{
			if (lines == null || lines.Count == 0) { yield return new ValidationResult("A quote needs at least one line.", ["Lines"]); yield break; }
			if (lines.Count > QuoteLimits.MaxLines) { yield return new ValidationResult($"A quote may have at most {QuoteLimits.MaxLines} lines.", ["Lines"]); yield break; }
			for (var i = 0; i < lines.Count; i++)
			{
				var l = lines[i];
				if (l == null) { yield return new ValidationResult("A line must not be null.", [$"Lines[{i}]"]); continue; }
				if (l.ProductId <= 0) yield return new ValidationResult("ProductId is required.", [$"Lines[{i}].ProductId"]);
				if (l.LineId is { } lineId && lineId <= 0) yield return new ValidationResult("LineId must be above 0.", [$"Lines[{i}].LineId"]);
				foreach (var e in Text(l.Description, $"Lines[{i}].Description", QuoteLimits.LineDescription)) yield return e;
				if (l.Quantity <= 0 || l.Quantity > QuoteLimits.MaxQuantity) yield return new ValidationResult("Quantity must be above 0 and at most 1,000,000.", [$"Lines[{i}].Quantity"]);
				else if (decimal.Round(l.Quantity, 2) != l.Quantity) yield return new ValidationResult("Quantity may have at most 2 decimals.", [$"Lines[{i}].Quantity"]);
				if (l.UnitPrice < 0 || l.UnitPrice > QuoteLimits.MaxPrice) yield return new ValidationResult("UnitPrice must be between 0 and 1,000,000.00.", [$"Lines[{i}].UnitPrice"]);
				else if (decimal.Round(l.UnitPrice, 2) != l.UnitPrice) yield return new ValidationResult("UnitPrice may have at most 2 decimals.", [$"Lines[{i}].UnitPrice"]);
			}
		}

		/// <summary>Optional text: UTF-16 length after trimming; the raw input is capped at limit + slack so a huge body is refused before it is trimmed.</summary>
		private static IEnumerable<ValidationResult> Text(string? raw, string field, int limit)
		{
			if (raw == null) yield break;
			var key = field.Split('.').Last();
			if (raw.Length > limit + QuoteLimits.RawSlack) yield return new ValidationResult($"{key} must be at most {limit} characters.", [field]);
			else if (raw.Trim().Length > limit) yield return new ValidationResult($"{key} must be at most {limit} characters.", [field]);
		}

		/// <summary>The name of a person as the Contacts screens show it: first and last name of the contact info, else the user's display name, composed name or user name.</summary>
		public static string PersonName(string? infoFirst, string? infoLast, string? displayName, string? firstName, string? lastName, string? userName)
		{
			var fromInfo = $"{infoFirst} {infoLast}".Trim();
			if (fromInfo.Length > 0) return fromInfo;
			var composed = string.Join(' ', new[] { firstName?.Trim(), lastName?.Trim() }.Where(s => !string.IsNullOrEmpty(s)));
			return new[] { displayName, composed, userName }.FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "";
		}
	}
}
