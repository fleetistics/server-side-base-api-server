using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using api_server.CompanySettings;
using db_model.FleetManagement;

namespace api_server.FleetManagement
{
	/// <summary>The two company settings of expenses.</summary>
	public readonly record struct ExpenseSettings(bool ApprovalRequired, decimal MileageRate)
	{
		public const decimal DefaultMileageRate = 0.70m;

		/// <summary>A missing or unusable value gives the default.</summary>
		public static ExpenseSettings Parse(string? approvalRequired, string? mileageRate)
		{
			var required = Json(approvalRequired) is { ValueKind: JsonValueKind.True };
			var rate = Json(mileageRate) is { ValueKind: JsonValueKind.Number } n && n.TryGetDecimal(out var r) && r > 0 && r < 100 && decimal.Round(r, 3) == r ? r : DefaultMileageRate;
			return new(required, rate);
		}

		private static JsonElement? Json(string? text)
		{
			if (text == null) return null;
			try
			{
				using var document = JsonDocument.Parse(text);
				return document.RootElement.Clone();
			}
			catch (JsonException)
			{
				return null;
			}
		}
	}

	/// <summary>The pure rules of money. Decimal only.</summary>
	public static class ExpenseMoney
	{
		/// <summary>Miles times the rate, half a cent rounded up.</summary>
		public static decimal Mileage(decimal miles, decimal rate) => Math.Round(miles * rate, 2, MidpointRounding.AwayFromZero);

		/// <summary>The total in whole cents for each asset, by ascending asset id: everyone gets the floor, the remaining cents go one each to the first.</summary>
		public static Dictionary<int, decimal> Shares(decimal total, IEnumerable<int> assetIds)
		{
			var ids = assetIds.Order().ToList();
			var shares = new Dictionary<int, decimal>(ids.Count);
			if (ids.Count == 0) return shares;
			var cents = decimal.ToInt64(total * 100);
			var (each, rest) = Math.DivRem(cents, ids.Count);
			for (var i = 0; i < ids.Count; i++) shares[ids[i]] = (each + (i < rest ? 1 : 0)) / 100m;
			return shares;
		}
	}

	/// <summary>The pure rules of expenses: validation. What depends on the stored expense is checked by the service.</summary>
	public static class ExpenseRules
	{
		public static IEnumerable<ValidationResult> Validate(ExpenseCreateDto d)
		{
			var r = new List<ValidationResult>();
			if (d.CategoryId is not { } category || category < 1 || category > ExpenseCategory.Max) Add(r, "CategoryId", "Choose a category.");
			else if (category == ExpenseCategory.Mileage)
			{
				if (d.Miles == null) Add(r, "Miles", "Enter the miles driven.");
				if (d.Amount != null) Add(r, "Amount", "The amount of a mileage expense comes from the miles.");
			}
			else
			{
				if (d.Amount == null) Add(r, "Amount", "Enter the purchase amount.");
				if (d.Miles != null) Add(r, "Miles", "Miles are only for mileage.");
			}
			if (d.ExpenseDate is not { } date) Add(r, "ExpenseDate", "Enter the date.");
			else Date(r, date);
			Required(r, "Item", d.Item, "Describe the expense.");
			Length(r, "Vendor", d.Vendor, ExpenseLimits.Text);
			Length(r, "Job", d.Job, ExpenseLimits.Text);
			Number(r, "Amount", d.Amount, ExpenseLimits.MaxMoney);
			Number(r, "Tip", d.Tip, ExpenseLimits.MaxMoney);
			Number(r, "Tax", d.Tax, ExpenseLimits.MaxMoney);
			Number(r, "Miles", d.Miles, ExpenseLimits.MaxMiles);
			if (d.KindId is { } kind && (kind < 1 || kind > ExpenseKind.Max)) Add(r, "KindId", "Choose a kind.");
			Length(r, "Notes", d.Notes, ExpenseLimits.Notes);
			Assets(r, d.AssetIds);
			return r;
		}

		public static IEnumerable<ValidationResult> Validate(ExpensePatchDto d)
		{
			var r = new List<ValidationResult>();
			if (string.IsNullOrWhiteSpace(d.Version)) Add(r, "Version", "Version is required and must be the Version of the expense as loaded.");
			if (d.CategoryId.IsSet && (d.CategoryId.Value < 1 || d.CategoryId.Value > ExpenseCategory.Max)) Add(r, "CategoryId", "Choose a category.");
			if (d.ExpenseDate.IsSet) Date(r, d.ExpenseDate.Value);
			if (d.Item.IsSet) Required(r, "Item", d.Item.Value, "Describe the expense.");
			Length(r, "Vendor", d.Vendor.Value, ExpenseLimits.Text);
			Length(r, "Job", d.Job.Value, ExpenseLimits.Text);
			Number(r, "Amount", d.Amount.Value, ExpenseLimits.MaxMoney);
			Number(r, "Tip", d.Tip.Value, ExpenseLimits.MaxMoney);
			Number(r, "Tax", d.Tax.Value, ExpenseLimits.MaxMoney);
			Number(r, "Miles", d.Miles.Value, ExpenseLimits.MaxMiles);
			if (d.KindId.IsSet && (d.KindId.Value < 1 || d.KindId.Value > ExpenseKind.Max)) Add(r, "KindId", "Choose a kind.");
			Length(r, "Notes", d.Notes.Value, ExpenseLimits.Notes);
			Assets(r, d.AssetIds.Value);
			return r;
		}

		public static IEnumerable<ValidationResult> Validate(ExpenseDecisionDto d)
		{
			var r = new List<ValidationResult>();
			if (string.IsNullOrWhiteSpace(d.Version)) Add(r, "Version", "Version is required and must be the Version of the expense as loaded.");
			Length(r, "Reason", d.Reason, ExpenseLimits.Reason);
			return r;
		}

		private static void Add(List<ValidationResult> r, string field, string text) => r.Add(new ValidationResult(text, [field]));

		private static void Required(List<ValidationResult> r, string field, string? value, string missing)
		{
			if (WorkOrderRules.Text(value) is null) Add(r, field, missing);
			else Length(r, field, value, ExpenseLimits.Text);
		}

		private static void Length(List<ValidationResult> r, string field, string? value, int max)
		{
			if (WorkOrderRules.Text(value) is { } text && text.Length > max) Add(r, field, $"Use at most {max} characters.");
		}

		private static void Number(List<ValidationResult> r, string field, decimal? value, decimal max)
		{
			if (value is not { } number) return;
			if (number < 0 || number > max) Add(r, field, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Use a number from 0 to {max}."));
			else if (decimal.Round(number, 2) != number) Add(r, field, "Use at most 2 decimals.");
		}

		private static void Date(List<ValidationResult> r, DateOnly date)
		{
			if (date.Year < ExpenseLimits.MinYear) Add(r, "ExpenseDate", $"Use a date from {ExpenseLimits.MinYear}.");
		}

		private static void Assets(List<ValidationResult> r, List<int>? ids)
		{
			if (ids != null && ids.Distinct().Count() > ExpenseLimits.Assets) Add(r, "AssetIds", $"An expense can have at most {ExpenseLimits.Assets} assets.");
		}
	}
}
