using System.Globalization;
using System.Text.RegularExpressions;
using db_model.FleetManagement;

namespace api_server.FleetManagement
{
	/// <summary>One row of the file, read. <see cref="Error"/> says why it cannot be imported; no message repeats a cell of the file.</summary>
	public sealed class FuelParsedRow
	{
		public int Line { get; init; }
		public string? Error { get; set; }
		public DateOnly Date { get; set; }
		public TimeOnly Time { get; set; }
		public DateTime PurchaseDate { get; set; }
		public string? DriverName { get; set; }
		public string CardLast4 { get; set; } = "";
		/// <summary>The asset cell as it is, only to find the asset; never stored or returned.</summary>
		public string? AssetCell { get; set; }
		public string? Station { get; set; }
		public decimal? FuelLitres { get; set; }
		public decimal? PricePerLitre { get; set; }
		public decimal FuelAmount { get; set; }
		public decimal? DefLitres { get; set; }
		public decimal DefAmount { get; set; }
		public decimal NonFuelAmount { get; set; }
		public decimal? StartPercent { get; set; }
		public decimal? EndPercent { get; set; }
		public string? ProviderNumber { get; set; }
		public bool Differs { get; set; }
	}

	/// <summary>The pure rules of the fuel card file: card numbers, numbers, dates. No database.</summary>
	public static partial class FuelImportRules
	{
		private static readonly string[] DateFormats = ["yyyy-MM-dd", "M/d/yyyy"];
		private static readonly string[] TimeFormats = ["H:mm", "H:mm:ss", "h:mm tt", "h:mm:ss tt"];

		// Twelve digits or more, spaces and dashes between them allowed. Longer runs than a card are masked too: a card number may sit inside one.
		[GeneratedRegex(@"\d(?:[\s\-‐-―]*\d){11,}")]
		private static partial Regex CardLike();

		[GeneratedRegex(@"^[0-9 \-*xX•#]+$")]
		private static partial Regex CardCell();

		[GeneratedRegex(@"^\$?\s*(?<whole>\d{1,3}(?:,\d{3})+|\d*)(?<fraction>\.\d+)?$")]
		private static partial Regex Number();

		/// <summary>The last four digits of a card cell; null when it is not one (a number Excel turned into 4.11E+15 ends in other digits).</summary>
		public static string? LastFour(string? cell)
		{
			var text = cell?.Trim() ?? "";
			if (!CardCell().IsMatch(text)) return null;
			var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
			return digits.Length < 4 ? null : digits[^4..];
		}

		/// <summary>Every card-like run of digits becomes **** and its last four.</summary>
		public static string Mask(string text) => CardLike().Replace(text, m => "****" + new string(m.Value.Where(char.IsDigit).ToArray())[^4..]);

		/// <summary>A search text that is a card number is shortened to its last four digits.</summary>
		public static string? SearchTerm(string? search)
		{
			var text = WorkOrderRules.Text(search);
			if (text == null) return null;
			var digits = text.Count(char.IsDigit);
			if (digits is >= 12 and <= 19 && text.All(c => char.IsDigit(c) || char.IsWhiteSpace(c) || c == '-')) return new string(text.Where(char.IsDigit).ToArray())[^4..];
			var masked = Mask(text);
			return masked.Length > FuelTransactionLimits.Text ? masked[..FuelTransactionLimits.Text] : masked;
		}

		internal static bool Luhn(string digits)
		{
			var sum = 0;
			for (var i = 0; i < digits.Length; i++)
			{
				var d = digits[digits.Length - 1 - i] - '0';
				if (i % 2 == 1) d = d * 2 > 9 ? d * 2 - 9 : d * 2;
				sum += d;
			}
			return sum % 10 == 0;
		}

		[GeneratedRegex(@"\d+(?:[\s\-‐-―]+\d+)*")]
		private static partial Regex DigitRun();

		[GeneratedRegex(@"\d+")]
		private static partial Regex Digits();

		/// <summary>
		/// Whether the text holds, anywhere, 13 to 19 digits (spaces and dashes between them allowed) that pass Luhn and end in the card's last four. Every stretch of
		/// whole digit groups is tried, so a date or a counter written next to the number does not hide it.
		/// </summary>
		private static bool HoldsCardNumber(string text, string last4)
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
						if (digits.Length >= 13 && digits.EndsWith(last4, StringComparison.Ordinal) && Luhn(digits)) return true;
					}
				}
			}
			return false;
		}

		/// <summary>Reads one row. <paramref name="now"/> is UTC.</summary>
		public static FuelParsedRow Parse(FuelImportRowDto row, bool gallons, TimeZoneInfo zone, DateTime now)
		{
			var p = new FuelParsedRow { Line = row.Line };
			p.Error = Read(row, p, gallons, zone, now);
			return p;
		}

		private static string? Read(FuelImportRowDto row, FuelParsedRow p, bool gallons, TimeZoneInfo zone, DateTime now)
		{
			var card = LastFour(row.Card);
			if (card == null) return "The card column is not a card number.";
			p.CardLast4 = card;

			if (!DateOnly.TryParseExact(row.Date?.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return "The date is not yyyy-MM-dd or M/d/yyyy.";
			if (!TimeOnly.TryParseExact(row.Time?.Trim().ToUpperInvariant(), TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) return "The time is not H:mm, H:mm:ss, h:mm AM/PM or h:mm:ss AM/PM.";
			if (date.Year < FuelTransactionLimits.MinYear) return $"The date is before {FuelTransactionLimits.MinYear}.";
			var local = date.ToDateTime(time, DateTimeKind.Unspecified);
			if (date.Year > now.Year + 1) return "The date and time are in the future.";
			if (zone.IsInvalidTime(local)) return "That time does not exist on that day (the clock change).";
			// A time that exists twice is read as standard time, which is what the conversion does.
			var utc = TimeZoneInfo.ConvertTimeToUtc(local, zone);
			if (utc > now) return "The date and time are in the future.";
			p.Date = date;
			p.Time = time;
			p.PurchaseDate = utc;

			foreach (var (cell, set) in new (string?, Action<string>)[] { (row.Driver, v => p.DriverName = v), (row.Station, v => p.Station = v) })
			{
				if (WorkOrderRules.Text(cell) is not { } text) continue;
				var masked = Mask(text);
				if (masked.Length > FuelTransactionLimits.Text) return $"The driver or the station is longer than {FuelTransactionLimits.Text} characters.";
				set(masked);
			}
			p.AssetCell = WorkOrderRules.Text(row.Asset);

			decimal? fuelVolume = null, price = null, fuelAmount = null, defVolume = null, defAmount = null, nonFuel = null, start = null, end = null;
			var error = Decimal(row.FuelVolume, "Fuel volume", 4, out fuelVolume) ?? Decimal(row.Price, "Price", 4, out price) ?? Decimal(row.FuelAmount, "Fuel amount", 2, out fuelAmount)
				?? Decimal(row.DefVolume, "DEF volume", 4, out defVolume) ?? Decimal(row.DefAmount, "DEF amount", 2, out defAmount) ?? Decimal(row.NonFuelAmount, "Non-fuel amount", 2, out nonFuel)
				?? Percent(row.StartPercent, "Start %", out start) ?? Percent(row.EndPercent, "End %", out end);
			if (error != null) return error;

			var perGallon = gallons ? FuelTransactionLimits.LitresPerGallon : 1m;
			if (fuelVolume > FuelTransactionLimits.MaxLitres / perGallon || defVolume > FuelTransactionLimits.MaxLitres / perGallon) return "A volume is too large.";
			if (price > FuelTransactionLimits.MaxPricePerLitre) return "The price is too large.";
			if (fuelAmount > FuelTransactionLimits.MaxMoney || defAmount > FuelTransactionLimits.MaxMoney || nonFuel > FuelTransactionLimits.MaxMoney) return "An amount is too large.";
			if (fuelVolume != null && price != null)
			{
				// Compared with the file's own numbers, before any conversion.
				if (fuelVolume.Value > 0 && price.Value > FuelTransactionLimits.MaxMoney / fuelVolume.Value) return "Volume times price is too large.";
				var product = fuelVolume.Value * price.Value;
				if (fuelAmount == null) fuelAmount = decimal.Round(product, 2, MidpointRounding.AwayFromZero);
				else p.Differs = Math.Abs(fuelAmount.Value - product) > FuelTransactionLimits.AmountTolerance;
			}
			if (fuelVolume != null && fuelAmount == null) return "A fuel volume needs a fuel amount or a price.";
			p.FuelAmount = fuelAmount ?? 0;
			p.DefAmount = defAmount ?? 0;
			p.NonFuelAmount = nonFuel ?? 0;
			if (p.FuelAmount <= 0 && p.DefAmount <= 0 && p.NonFuelAmount <= 0) return "No amount: fuel, DEF or non-fuel must be above 0.";
			p.FuelLitres = fuelVolume is { } f ? decimal.Round(f * perGallon, 3, MidpointRounding.AwayFromZero) : null;
			p.DefLitres = defVolume is { } d ? decimal.Round(d * perGallon, 3, MidpointRounding.AwayFromZero) : null;
			p.PricePerLitre = price is { } value ? decimal.Round(value / perGallon, 6, MidpointRounding.AwayFromZero) : null;
			p.StartPercent = start;
			p.EndPercent = end;

			if (WorkOrderRules.Text(row.TransactionNumber) is { } number)
			{
				if (number.Length > FuelTransactionLimits.ProviderNumber) return $"The transaction number is longer than {FuelTransactionLimits.ProviderNumber} characters.";
				if (HoldsCardNumber(number, card)) return "The transaction number looks like a card number.";
				p.ProviderNumber = number;
			}
			return null;
		}

		private static string? Decimal(string? cell, string name, int decimals, out decimal? value)
		{
			value = null;
			var text = cell?.Trim();
			if (string.IsNullOrEmpty(text)) return null;
			if (text.StartsWith('-') || text.StartsWith("$-", StringComparison.Ordinal) || text.StartsWith('(')) return $"{name} cannot be negative.";
			var match = Number().Match(text);
			var digits = match.Success ? match.Groups["whole"].Value.Replace(",", "") + match.Groups["fraction"].Value : "";
			if (digits.Length == 0 || !decimal.TryParse(digits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)) return $"{name} is not a number (use a point for decimals).";
			if (decimal.Round(number, decimals) != number) return $"{name} has more than {decimals} decimals.";
			value = number;
			return null;
		}

		private static string? Percent(string? cell, string name, out decimal? value)
		{
			value = null;
			var text = cell?.Trim();
			if (string.IsNullOrEmpty(text)) return null;
			if (text.EndsWith('%')) text = text[..^1].TrimEnd();
			if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) || number > 100) return $"{name} is not a percentage from 0 to 100.";
			value = decimal.Round(number, 2, MidpointRounding.AwayFromZero);
			return null;
		}
	}
}
