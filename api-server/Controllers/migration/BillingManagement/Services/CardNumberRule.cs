using System.Text.RegularExpressions;

namespace api_server.BillingManagement
{
	/// <summary>Keeps card and bank account numbers out of the text fields a buyer fills in. A refused text is never logged or echoed.</summary>
	public static partial class CardNumberRule
	{
		public const string Message = "Leave card and bank account numbers out.";

		private const int PhoneDigits = 15;

		/// <summary>
		/// Whether the text holds 13 to 19 digits (spaces and dashes between them ignored, a line break separates) that pass the card check. Every stretch of whole digit groups is tried, so a house number
		/// written before the number does not hide it.
		/// </summary>
		public static bool Holds(string text)
		{
			foreach (Match run in DigitRun().Matches(text))
			{
				var groups = Digits().Matches(run.Value).Select(m => m.Value).ToList();
				for (var from = 0; from < groups.Count; from++)
				{
					var digits = "";
					for (var to = from; to < groups.Count && digits.Length + groups[to].Length <= 19; to++)
					{
						digits += groups[to];
						if (digits.Length >= 13 && api_server.FleetManagement.FuelImportRules.Luhn(digits)) return true;
					}
				}
			}
			return false;
		}

		/// <summary>
		/// The rule of the phone field, all its digits counted together whatever stands between them: at most 15; and 13 to 15 digits that pass the card check are refused unless the text starts with
		/// <c>+</c> (American Express numbers have 15 digits, some cards 13 or 14). <paramref name="text"/> is trimmed.
		/// </summary>
		public static bool RefusesPhone(string text)
		{
			var digits = string.Concat(text.Where(char.IsAsciiDigit));
			return digits.Length > PhoneDigits || (digits.Length >= 13 && !text.StartsWith('+') && api_server.FleetManagement.FuelImportRules.Luhn(digits));
		}

		[GeneratedRegex(@"[0-9]+(?:(?:[^\S\r\n]|[-‐-―])+[0-9]+)*")]
		private static partial Regex DigitRun();

		[GeneratedRegex("[0-9]+")]
		private static partial Regex Digits();
	}
}
