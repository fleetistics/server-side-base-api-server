using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using api_server.Services.Notifications;

namespace api_server.CompanySettings
{
	/// <summary>The result of checking one value: the canonical JSON text to store, or the reason (a sentence for the user).</summary>
	public readonly record struct CompanySettingCheck(string? Canonical, string? Reason)
	{
		public bool Ok => Reason == null;
		public static CompanySettingCheck Valid(string canonical) => new(canonical, null);
		public static CompanySettingCheck Invalid(string reason) => new(null, reason);
	}

	/// <summary>Pure rules for the value of each company setting (no database). The stored text is the canonical re-serialisation.</summary>
	public static class CompanySettingValidator
	{
		private static readonly string[] DateFormats = ["MM/DD/YYYY", "DD/MM/YYYY", "YYYY-MM-DD"];
		private static readonly string[] DayNames = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
		private static readonly Regex TimeOfDay = new("^([01][0-9]|2[0-3]):[0-5][0-9]$", RegexOptions.CultureInvariant);

		private sealed record Hours(int Day, bool Open, string Opens, string Closes);

		/// <summary>Checks <paramref name="json"/> for the known setting <paramref name="name"/>.</summary>
		public static CompanySettingCheck Validate(string name, string json)
		{
			JsonDocument doc;
			try { doc = JsonDocument.Parse(json); }
			catch (JsonException) { return CompanySettingCheck.Invalid("The value is not valid JSON."); }

			using (doc)
			{
				var root = doc.RootElement;
				return name switch
				{
					CompanySettingNames.Units => OneOf(root, ["Standard", "Metric"], "Units must be Standard or Metric."),
					CompanySettingNames.TimeZone => OneOf(root, SupportedTimeZones.Ids, "That time zone is not supported."),
					CompanySettingNames.DateFormat => OneOf(root, DateFormats, "Choose one of the listed date formats."),
					CompanySettingNames.BusinessHours => BusinessHours(root),
					CompanySettingNames.TaxRate => TaxRate(root),
					CompanySettingNames.ExpenseApprovalRequired => Flag(root),
					CompanySettingNames.ExpenseMileageRate => MileageRate(root),
					CompanySettingNames.SupportEmail => Email(root),
					CompanySettingNames.AccountOwner => root.ValueKind == JsonValueKind.Number && root.TryGetInt32(out var owner) && owner > 0
						? CompanySettingCheck.Valid(owner.ToString(CultureInfo.InvariantCulture))
						: CompanySettingCheck.Invalid("Choose a member of your company."),
					CompanySettingNames.ServiceArea => ServiceArea(root),
					CompanySettingNames.DefaultVisitMinutes => root.ValueKind == JsonValueKind.Number && root.TryGetInt32(out var minutes) && minutes is 30 or 60 or 120
						? CompanySettingCheck.Valid(minutes.ToString(CultureInfo.InvariantCulture))
						: CompanySettingCheck.Invalid("Choose 30 minutes, 1 hour or 2 hours."),
					_ => CompanySettingCheck.Invalid("That setting does not exist."),
				};
			}
		}

		private static CompanySettingCheck OneOf(JsonElement root, IReadOnlyList<string> allowed, string reason)
		{
			if (root.ValueKind != JsonValueKind.String) return CompanySettingCheck.Invalid(reason);
			var text = root.GetString()!;
			return allowed.Contains(text, StringComparer.Ordinal) ? CompanySettingCheck.Valid(JsonSerializer.Serialize(text)) : CompanySettingCheck.Invalid(reason);
		}

		private static CompanySettingCheck Email(JsonElement root)
		{
			const string reason = "Enter a valid email address.";
			if (root.ValueKind != JsonValueKind.String) return CompanySettingCheck.Invalid(reason);
			var text = root.GetString()!.Trim();
			return text.Length is > 0 and <= 320 && UserEmailDestinationResolver.IsBareAddress(text)
				? CompanySettingCheck.Valid(JsonSerializer.Serialize(text))
				: CompanySettingCheck.Invalid(reason);
		}

		private static CompanySettingCheck ServiceArea(JsonElement root)
		{
			const string reason = "Enter a base location of at most 120 characters and pick 25, 50 or 100 miles.";
			if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Base", out var place) || place.ValueKind != JsonValueKind.String
				|| !root.TryGetProperty("Radius", out var miles) || miles.ValueKind != JsonValueKind.Number || !miles.TryGetInt32(out var radius))
				return CompanySettingCheck.Invalid(reason);
			var text = place.GetString()!.Trim();
			return text.Length is > 0 and <= 120 && !text.Any(char.IsControl) && radius is 25 or 50 or 100
				? CompanySettingCheck.Valid(JsonSerializer.Serialize(new { Base = text, Radius = radius }))
				: CompanySettingCheck.Invalid(reason);
		}

		private static CompanySettingCheck TaxRate(JsonElement root)
		{
			if (root.ValueKind != JsonValueKind.Number) return CompanySettingCheck.Invalid("The tax rate must be a number.");
			if (!root.TryGetDecimal(out var rate) || rate < 0 || rate >= 100) return CompanySettingCheck.Invalid("The tax rate must be at least 0 and less than 100.");
			if (decimal.Round(rate, 3) != rate) return CompanySettingCheck.Invalid("The tax rate can have at most 3 decimals.");
			return CompanySettingCheck.Valid(rate.ToString("0.###", CultureInfo.InvariantCulture));
		}

		private static CompanySettingCheck Flag(JsonElement root) => root.ValueKind is JsonValueKind.True or JsonValueKind.False
			? CompanySettingCheck.Valid(root.GetBoolean() ? "true" : "false")
			: CompanySettingCheck.Invalid("Choose on or off.");

		private static CompanySettingCheck MileageRate(JsonElement root)
		{
			if (root.ValueKind != JsonValueKind.Number) return CompanySettingCheck.Invalid("The mileage rate must be a number.");
			if (!root.TryGetDecimal(out var rate) || rate <= 0 || rate >= 100) return CompanySettingCheck.Invalid("The mileage rate must be above 0 and less than 100.");
			if (decimal.Round(rate, 3) != rate) return CompanySettingCheck.Invalid("The mileage rate can have at most 3 decimals.");
			return CompanySettingCheck.Valid(rate.ToString("0.###", CultureInfo.InvariantCulture));
		}

		private static CompanySettingCheck BusinessHours(JsonElement root)
		{
			const string shape = "Business hours need all 7 days, each once, with Day, Open, Opens and Closes.";
			if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() != 7) return CompanySettingCheck.Invalid(shape);

			var days = new Hours?[7];
			foreach (var item in root.EnumerateArray())
			{
				if (item.ValueKind != JsonValueKind.Object) return CompanySettingCheck.Invalid(shape);
				int? day = null; bool? open = null; string? opens = null, closes = null;
				foreach (var property in item.EnumerateObject())
				{
					switch (property.Name)
					{
						case "Day":
							if (property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetInt32(out var d)) return CompanySettingCheck.Invalid(shape);
							day = d;
							break;
						case "Open":
							if (property.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return CompanySettingCheck.Invalid(shape);
							open = property.Value.GetBoolean();
							break;
						case "Opens":
							if (property.Value.ValueKind != JsonValueKind.String) return CompanySettingCheck.Invalid(shape);
							opens = property.Value.GetString();
							break;
						case "Closes":
							if (property.Value.ValueKind != JsonValueKind.String) return CompanySettingCheck.Invalid(shape);
							closes = property.Value.GetString();
							break;
						default:
							return CompanySettingCheck.Invalid(shape);
					}
				}
				if (day == null || open == null || opens == null || closes == null) return CompanySettingCheck.Invalid(shape);
				if (day < 0 || day > 6 || days[day.Value] != null) return CompanySettingCheck.Invalid(shape);
				if (!TimeOfDay.IsMatch(opens) || !TimeOfDay.IsMatch(closes)) return CompanySettingCheck.Invalid("Times must be written as HH:mm, for example 08:30.");
				if (open.Value && string.CompareOrdinal(opens, closes) >= 0) return CompanySettingCheck.Invalid($"{DayNames[day.Value]} must open before it closes.");
				days[day.Value] = new Hours(day.Value, open.Value, opens, closes);
			}
			return CompanySettingCheck.Valid(JsonSerializer.Serialize(days.Select(h => h!)));
		}
	}
}
