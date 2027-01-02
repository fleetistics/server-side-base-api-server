using System.Text.RegularExpressions;
using db_model.BillingManagement;

namespace api_server.BillingManagement
{
	/// <summary>The sales tax rules without a database: the states, reading an address and the one calculation every place uses.</summary>
	public static partial class SalesTaxRules
	{
		public sealed record State(string Code, string Name, bool HasLocal);

		public static readonly IReadOnlyList<State> States = Build(
			"AL Alabama,AK Alaska,AZ Arizona,AR Arkansas,CA California,CO Colorado,CT- Connecticut,DE- Delaware,DC- District of Columbia,FL Florida,GA Georgia,HI Hawaii,ID Idaho,IL Illinois," +
			"IN- Indiana,IA Iowa,KS Kansas,KY- Kentucky,LA Louisiana,ME- Maine,MD- Maryland,MA- Massachusetts,MI- Michigan,MN Minnesota,MS Mississippi,MO Missouri,MT- Montana,NE Nebraska," +
			"NV Nevada,NH- New Hampshire,NJ- New Jersey,NM New Mexico,NY New York,NC North Carolina,ND North Dakota,OH Ohio,OK Oklahoma,OR- Oregon,PA Pennsylvania,RI- Rhode Island," +
			"SC South Carolina,SD South Dakota,TN Tennessee,TX Texas,UT Utah,VT Vermont,VA Virginia,WA Washington,WV West Virginia,WI Wisconsin,WY Wyoming");

		/// <summary>The place a person picks to charge no local tax.</summary>
		public const string NoPlace = "none";

		// A "-" after the code marks a state without local sales tax.
		private static List<State> Build(string text) => text.Split(',').Select(entry =>
		{
			var space = entry.IndexOf(' ');
			var code = entry[..space];
			return new State(code.TrimEnd('-'), entry[(space + 1)..], !code.EndsWith('-'));
		}).ToList();

		public static State? Find(string? code) => States.FirstOrDefault(s => s.Code == code);

		/// <summary>The code of "FL" or "Florida"; null for anything else.</summary>
		public static string? StateCode(string? text)
		{
			var value = text?.Trim().TrimEnd('.');
			if (string.IsNullOrEmpty(value)) return null;
			return States.FirstOrDefault(s => s.Code.Equals(value, StringComparison.OrdinalIgnoreCase) || s.Name.Equals(value, StringComparison.OrdinalIgnoreCase))?.Code;
		}

		public readonly record struct Address(string? State, string? Zip, string? City);

		[GeneratedRegex(@"[\s,]*\b(\d{5})(-\d{4})?\s*$")]
		private static partial Regex ZipAtEnd();

		/// <summary>
		/// Reads the state only at the end of a typed address, before an optional ZIP code. The state name or code must stand apart from the word before it,
		/// and a code not after a comma must be in capitals, so that "Pine Ct" is not read as Connecticut.
		/// </summary>
		public static Address Read(string text)
		{
			var read = Parse(text);
			// "Washington 20001" is the district, not the state: its ZIP codes start with 200 or 202 to 205 (201 is Virginia).
			var district = read.Zip is { Length: >= 3 } zip && zip[..3] is "200" or "202" or "203" or "204" or "205";
			return district && read.State is null or "WA" ? read with { State = "DC" } : read;
		}

		private static Address Parse(string text)
		{
			var rest = text.Trim();
			string? zip = null;
			var match = ZipAtEnd().Match(rest);
			if (match.Success) { zip = match.Groups[1].Value; rest = rest[..match.Index]; }
			rest = rest.TrimEnd(' ', ',', '.', '\r', '\n', '\t');
			if (!rest.Contains(',') && !rest.Contains('\n')) return new Address(null, zip, null);
			// Longer names first: "West Virginia" before "Virginia".
			foreach (var state in States.OrderByDescending(s => s.Name.Length))
			{
				foreach (var word in new[] { state.Name, state.Code })
				{
					if (rest.Length <= word.Length || !rest.EndsWith(word, StringComparison.OrdinalIgnoreCase)) continue;
					var before = rest[..^word.Length];
					if (!char.IsWhiteSpace(before[^1]) && before[^1] != ',') continue;
					before = before.TrimEnd();
					var afterComma = before.EndsWith(',') || rest[before.Length..].Contains('\n');
					if (word.Length == 2 && !afterComma && rest[^2..] != state.Code) continue;
					before = before.TrimEnd(' ', ',', '\r', '\n');
					var city = before[(before.LastIndexOfAny([',', '\n']) + 1)..].Trim();
					return new Address(state.Code, zip, city.Length == 0 ? null : city);
				}
			}
			return new Address(null, zip, null);
		}

		[GeneratedRegex(@"\bsaint\b")]
		private static partial Regex Saint();

		[GeneratedRegex(@"\bft\b\.?")]
		private static partial Regex Fort();

		[GeneratedRegex(@"\s+(county|parish)$")]
		private static partial Regex CountyWord();

		[GeneratedRegex(@"[\s-]+")]
		private static partial Regex Gaps();

		/// <summary>A county, city or ZIP code as places are compared.</summary>
		public static string PlaceKey(string? place)
		{
			var key = (place ?? "").Trim().ToLowerInvariant();
			key = CountyWord().Replace(Fort().Replace(Saint().Replace(key, "st"), "fort"), "").Replace(".", "").Replace("'", "");
			return Gaps().Replace(key, " ").Trim();
		}

		/// <summary>One invoice line as the calculation needs it.</summary>
		public readonly record struct Item(decimal Quantity, decimal UnitPrice, bool IsService);

		public readonly record struct Amounts(decimal State, decimal Local, decimal Excess)
		{
			public decimal Tax => State + Local;
		}

		/// <summary>
		/// The tax of an invoice. <paramref name="taxable"/> is the subtotal less the discount plus shipping. The state tax counts all of it. The local tax is on the
		/// same base, in Florida less the part of each item's unit price (after the discount) above <see cref="BillingTaxLimits.FloridaLocalCap"/>.
		/// </summary>
		public static Amounts Calculate(decimal taxable, IEnumerable<Item> items, decimal discountPercent, string? state, decimal stateRate, decimal localRate)
		{
			var excess = 0m;
			if (state == "FL" && localRate > 0m)
				excess = DocumentRules.Round2(items.Where(i => !i.IsService).Sum(i => i.Quantity * Math.Max(0m, i.UnitPrice * (100m - discountPercent) / 100m - BillingTaxLimits.FloridaLocalCap)));
			return new Amounts(DocumentRules.TaxOf(taxable, stateRate), DocumentRules.TaxOf(Math.Max(0m, taxable - excess), localRate), excess);
		}

		/// <summary>Why no tax is charged; <see cref="BillingTaxReason.None"/> when it is. A person's removal or choice to apply comes before the automatic reasons.</summary>
		public static short Reason(short choice, bool exempt, bool servicesOnly, bool stateUnknown, bool stateOff)
		{
			if (choice == BillingTaxChoice.Removed) return BillingTaxReason.Removed;
			if (choice == BillingTaxChoice.Automatic && exempt) return BillingTaxReason.Exempt;
			if (choice == BillingTaxChoice.Automatic && servicesOnly) return BillingTaxReason.ServicesOnly;
			if (stateUnknown) return BillingTaxReason.StateUnknown;
			return stateOff ? BillingTaxReason.StateOff : BillingTaxReason.None;
		}

		/// <summary>"6", "6.5", "7.525".</summary>
		public static string Percent(decimal rate) => rate.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "%";
	}
}
