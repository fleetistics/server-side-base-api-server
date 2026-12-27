using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using db_model.BillingManagement;

namespace api_server.BillingManagement
{
	/// <summary>The rules of a terms version, the design's <c>fltTermsCheck</c>. Pure.</summary>
	public static partial class TermsRules
	{
		[GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,29}\z")]
		private static partial Regex VersionPattern();

		public const string NotAPdf = "That file is not a PDF. In Word, use Save as › PDF.";
		public const string TooLarge = "The PDF is over 10 MB. Save a smaller one.";
		public const string NoFile = "Choose a PDF file.";

		public static string VersionTaken(string version) => $"Version {version} is already used. Every version keeps its own name.";

		/// <summary>The errors of what both sources share, in the design's order; the content is checked by the caller.</summary>
		public static Dictionary<string, string[]> Check(string? title, string? version, string? note)
		{
			var errors = new Dictionary<string, string[]>();
			var name = title?.Trim() ?? "";
			if (name.Length == 0) errors["Title"] = ["Enter a title."];
			else if (name.Length > TermsLimits.Title) errors["Title"] = [$"At most {TermsLimits.Title} characters."];
			if (!VersionPattern().IsMatch(version?.Trim() ?? "")) errors["Version"] = ["Enter a version, such as 122626v2 (letters, numbers, dots and dashes)."];
			if (note?.Trim().Length > TermsLimits.Note) errors["Note"] = [$"At most {TermsLimits.Note} characters."];
			return errors;
		}

		/// <summary>The text exactly as it is stored.</summary>
		public static string NormalizeText(string? text) => (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Trim();

		public static string? CheckText(string normalized) =>
			normalized.Length < TermsLimits.MinText ? "Paste the full terms."
			: normalized.Length > TermsLimits.MaxText ? $"At most {TermsLimits.MaxText:N0} characters."
			: normalized.Contains('\0') ? "The text holds a character that cannot be saved." : null;

		public static string Sha256(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

		public static string Sha256(string text) => Sha256(Encoding.UTF8.GetBytes(text));
	}
}
