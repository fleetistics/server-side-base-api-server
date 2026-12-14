using System.Globalization;
using System.Text;

namespace api_server.AiCore
{
	/// <summary>The name normalisation the masker matches on (from mf5's NameMatcher.Normalize).</summary>
	public static class NameNormalizer
	{
		/// <summary>Unicode FormD, accents dropped, lower case, every run of non-letters/digits one space, trimmed. "Truck-12" and "truck 12" give "truck 12".</summary>
		public static string Normalize(string? value)
		{
			if (string.IsNullOrWhiteSpace(value)) return "";
			var decomposed = value.Normalize(NormalizationForm.FormD);
			var sb = new StringBuilder(decomposed.Length);
			bool lastWasSpace = true;
			foreach (var ch in decomposed)
			{
				if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
				if (char.IsLetterOrDigit(ch))
				{
					sb.Append(char.ToLowerInvariant(ch));
					lastWasSpace = false;
				}
				else if (!lastWasSpace)
				{
					sb.Append(' ');
					lastWasSpace = true;
				}
			}
			return sb.ToString().TrimEnd();
		}
	}
}
