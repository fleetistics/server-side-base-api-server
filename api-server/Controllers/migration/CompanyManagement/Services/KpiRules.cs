using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using db_model.CompanyManagement;
using Npgsql;

namespace api_server.CompanyManagement
{
	/// <summary>The rules of a KPI standard, shared by the create and patch bodies. Pure.</summary>
	public static class KpiRules
	{
		private static readonly Regex mTime = new(@"^([01]\d|2[0-3]):[0-5]\d$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

		public static IEnumerable<ValidationResult> CheckUnit(string? raw)
		{
			if (raw == null) yield return new ValidationResult("Unit is required.", ["Unit"]);
			else if (raw.Length > KpiStandardLimits.Unit) yield return new ValidationResult($"Unit must be at most {KpiStandardLimits.Unit} characters.", ["Unit"]);
		}

		public static IEnumerable<ValidationResult> CheckGoal(short? goalId)
		{
			if (goalId is { } g && !KpiCatalog.IsGoal(g)) yield return new ValidationResult("GoalId must be 1 (At least), 2 (At most) or 3 (Target).", ["GoalId"]);
		}

		/// <summary>Finite, 0..1,000,000,000. "NaN" and "Infinity" arrive as numbers (the JSON options allow named literals), so they are refused here, and the comparison is written so NaN fails it.</summary>
		public static IEnumerable<ValidationResult> CheckNumber(double? value)
		{
			if (value is { } v && !(double.IsFinite(v) && v >= 0 && v <= KpiStandardLimits.MaxNumber))
				yield return new ValidationResult($"NumberValue must be a number from 0 to {KpiStandardLimits.MaxNumber:0}.", ["NumberValue"]);
		}

		public static IEnumerable<ValidationResult> CheckTime(string? value)
		{
			if (value != null && !TryParseTime(value, out _)) yield return new ValidationResult("TimeValue must be a time of day as HH:mm.", ["TimeValue"]);
		}

		public static bool TryParseTime(string value, out TimeOnly time)
		{
			time = default;
			if (!mTime.IsMatch(value)) return false;
			time = new TimeOnly(int.Parse(value[..2]), int.Parse(value[3..]));
			return true;
		}

		public static string FormatTime(TimeOnly time) => time.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);

		/// <summary>
		/// The checks that need the KPI: a number is for a number KPI, a time for a time KPI (null is always fine: it clears). Returns the field and message of the first problem, or null.
		/// </summary>
		public static (string Field, string Message)? CheckKind(KpiDefinition kpi, double? number, string? time)
		{
			if (number != null && kpi.Kind == KpiKind.Time) return ("NumberValue", "This KPI is a time of day: send TimeValue.");
			if (time != null && kpi.Kind == KpiKind.Number) return ("TimeValue", "This KPI is a number: send NumberValue.");
			return null;
		}

		public static (string Field, string Message)? CheckUnitOf(KpiDefinition kpi, string unit) =>
			kpi.Units.Contains(unit, StringComparer.Ordinal) ? null : ("Unit", "That unit does not belong to this KPI.");

		/// <summary>The outcome a violated constraint stands for on a write of a KPI standard; null for any other database error (it stays a 500).</summary>
		public static CompanyManagementOutcome? MapConstraint(PostgresException pg) => (pg.SqlState, pg.ConstraintName) switch
		{
			(PostgresErrorCodes.UniqueViolation, "UX_cmp_kpi_standard_kpi") => CompanyManagementOutcome.KpiAlreadyAdded,
			_ => null,
		};

		public static KpiStandardDto ToDto(KpiStandard s) => new()
		{
			Id = s.Id, KpiKey = s.KpiKey, Unit = s.Unit, GoalId = s.GoalId, NumberValue = s.NumberValue, TimeValue = s.TimeValue is { } t ? FormatTime(t) : null,
		};
	}
}
