using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using db_model.Assets;
using Npgsql;

namespace api_server.Assets
{
	/// <summary>The pure rules of the asset registry (no database): normalising, the checks the DTOs run, and the constraint mapping.</summary>
	public static class AssetRules
	{
		private static readonly DateOnly MinDate = new(1900, 1, 1);
		private static readonly DateOnly MaxDate = new(2199, 12, 31);

		/// <summary>Trimmed; null when empty.</summary>
		public static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		/// <summary>Trimmed and upper-cased; null when empty.</summary>
		public static string? Upper(string? value) => Text(value)?.ToUpperInvariant();

		/// <summary>The Asset ID as stored: trimmed (case as typed).</summary>
		public static string NormalizeCode(string? value) => (value ?? "").Trim();

		public static void Code(List<ValidationResult> r, string? value)
		{
			var code = NormalizeCode(value);
			if (code.Length == 0) r.Add(new ValidationResult("Asset ID cannot be empty.", ["AssetCode"]));
			else if (code.Length > CompanyAssetLimits.AssetCode) r.Add(new ValidationResult($"Asset ID can have at most {CompanyAssetLimits.AssetCode} characters.", ["AssetCode"]));
		}

		/// <summary>The limit is checked on the trimmed (and, for the upper-cased ones, normalised) value, which is what is stored.</summary>
		public static void Text(List<ValidationResult> r, string field, string? value, int limit)
		{
			if (Text(value) is { } v && v.Length > limit) r.Add(new ValidationResult($"{field} can have at most {limit} characters.", [field]));
		}

		public static void PlateState(List<ValidationResult> r, string? value)
		{
			if (Upper(value) is { } v && !Regex.IsMatch(v, "^[A-Z]{2}$")) r.Add(new ValidationResult("PlateState must be a two-letter state code.", ["PlateState"]));
		}

		/// <summary>A finite number from 0 to <see cref="CompanyAssetLimits.MaxMeasure"/>.</summary>
		public static void Measure(List<ValidationResult> r, string field, double? value)
		{
			if (value is { } v && (!double.IsFinite(v) || v < 0 || v > CompanyAssetLimits.MaxMeasure)) r.Add(new ValidationResult($"{field} must be a number from 0 to {CompanyAssetLimits.MaxMeasure:0}.", [field]));
		}

		/// <summary>An amount from 0 to <see cref="CompanyAssetLimits.MaxMoney"/> with at most two decimals.</summary>
		public static void Money(List<ValidationResult> r, string field, decimal? value)
		{
			if (value is { } v && (v < 0 || v > CompanyAssetLimits.MaxMoney || decimal.Round(v, 2) != v)) r.Add(new ValidationResult($"{field} must be an amount from 0 to {CompanyAssetLimits.MaxMoney} with at most two decimals.", [field]));
		}

		public static void IntRange(List<ValidationResult> r, string field, int? value, int min, int max)
		{
			if (value is { } v && (v < min || v > max)) r.Add(new ValidationResult($"{field} must be between {min} and {max}.", [field]));
		}

		public static void DateInRange(List<ValidationResult> r, string field, DateOnly? value)
		{
			if (value is { } v && (v < MinDate || v > MaxDate)) r.Add(new ValidationResult($"{field} must be a date between 1900 and 2199.", [field]));
		}

		/// <summary>The accessory names of an asset or catalog: each at most 60 characters after clean-up and not empty, and the list bounded. A case-insensitive duplicate is not an error (see <see cref="CleanNames"/>).</summary>
		public static void AccessoryNames(List<ValidationResult> r, IReadOnlyCollection<string>? names, int maxCount = CompanyAssetLimits.MaxAccessoriesPerAsset, string field = "Accessories")
		{
			if (names == null) return;
			if (names.Count > maxCount) { r.Add(new ValidationResult($"{field} can have at most {maxCount} entries.", [field])); return; }
			foreach (var n in names)
			{
				var c = CleanName(n);
				if (c.Length == 0) { r.Add(new ValidationResult("An accessory name cannot be empty.", [field])); return; }
				if (c.Length > CompanyAssetLimits.AccessoryName) { r.Add(new ValidationResult($"An accessory name can have at most {CompanyAssetLimits.AccessoryName} characters.", [field])); return; }
			}
		}

		/// <summary>Trimmed with inner whitespace collapsed to one space.</summary>
		public static string CleanName(string? name) => Regex.Replace((name ?? "").Trim(), @"\s+", " ");

		/// <summary>The list as stored: names cleaned, empty ones dropped, case-insensitive duplicates dropped (first spelling and the order kept).</summary>
		public static List<string> CleanNames(IEnumerable<string>? names)
		{
			var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var result = new List<string>();
			foreach (var n in names ?? [])
			{
				var c = CleanName(n);
				if (c.Length > 0 && seen.Add(c)) result.Add(c);
			}
			return result;
		}

		/// <summary>The outcome a violated constraint stands for on a write of an asset; null for any other database error (it stays a 500).</summary>
		public static AssetOutcome? MapConstraint(PostgresException pg) => (pg.SqlState, pg.ConstraintName) switch
		{
			(PostgresErrorCodes.UniqueViolation, "UX_asset_company_asset_code") => AssetOutcome.CodeTaken,
			(PostgresErrorCodes.UniqueViolation, "UX_asset_company_asset_gps_device") => AssetOutcome.GpsDeviceTaken,
			(PostgresErrorCodes.UniqueViolation, "UX_asset_company_asset_accessory_name") => AssetOutcome.Changed,
			(PostgresErrorCodes.ForeignKeyViolation, "FK_asset_company_asset_org_unit_OrgUnitId") => AssetOutcome.OrgUnitNotFound,
			(PostgresErrorCodes.ForeignKeyViolation, "FK_asset_company_asset_gps_device_GpsDeviceId") => AssetOutcome.GpsDeviceNotFound,
			(PostgresErrorCodes.ForeignKeyViolation, "FK_asset_company_asset_user_DriverUserId") => AssetOutcome.UserNotMember,
			_ => null,
		};
	}
}
