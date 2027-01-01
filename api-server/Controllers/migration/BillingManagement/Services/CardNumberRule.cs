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

		/// <summary>The text of a refused payment field. It does not repeat what was typed.</summary>
		public const string FullCardMessage = "Never enter a full card number. Keep the last 4 digits only.";

		/// <summary>
		/// The rule of the free texts of a payment: a run of 13 to 19 digits (single spaces or dashes between them) that starts like a card brand and passes the card check. Every stretch of whole digit
		/// groups is tried. Bank trace numbers do not start like a card, so they pass.
		/// </summary>
		public static bool HoldsFullCard(string? text)
		{
			if (text == null) return false;
			foreach (Match run in SingleSpacedRun().Matches(text))
			{
				var groups = Digits().Matches(run.Value).Select(m => m.Value).ToList();
				for (var from = 0; from < groups.Count; from++)
				{
					var digits = "";
					for (var to = from; to < groups.Count && digits.Length + groups[to].Length <= 19; to++)
					{
						digits += groups[to];
						if (digits.Length >= 13 && StartsLikeCard(digits) && api_server.FleetManagement.FuelImportRules.Luhn(digits)) return true;
					}
				}
			}
			return false;
		}

		/// <summary>Visa 4; Mastercard 51-55 and 2221-2720; American Express 34 and 37; Discover 6011, 644-649 and 65.</summary>
		private static bool StartsLikeCard(string digits) => CardStart().IsMatch(digits);

		[GeneratedRegex(@"^(?:4|5[1-5]|222[1-9]|22[3-9][0-9]|2[3-6][0-9]{2}|27[01][0-9]|2720|3[47]|6011|64[4-9]|65)")]
		private static partial Regex CardStart();

		[GeneratedRegex(@"[0-9]+(?:(?:[^\S\r\n]|[-\u2010-\u2015])[0-9]+)*")]
		private static partial Regex SingleSpacedRun();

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
