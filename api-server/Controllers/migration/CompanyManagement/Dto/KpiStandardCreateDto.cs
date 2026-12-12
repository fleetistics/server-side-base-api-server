using System.ComponentModel.DataAnnotations;
using db_model.CompanyManagement;

namespace api_server.CompanyManagement
{
	/// <summary>Adds a KPI. Unit and GoalId absent mean the catalog's first unit and default goal. NumberValue (0..1,000,000,000) is for number KPIs, TimeValue (HH:mm) for Start time and End time; both absent = no target yet.</summary>
	public class KpiStandardCreateDto : IValidatableObject
	{
		[Required, MaxLength(KpiStandardLimits.KpiKey)]
		public string? KpiKey { get; set; }

		[MaxLength(KpiStandardLimits.Unit)]
		public string? Unit { get; set; }

		public short? GoalId { get; set; }

		public double? NumberValue { get; set; }

		[MaxLength(5)]
		public string? TimeValue { get; set; }

		// Formats and ranges only; the catalog checks (key, unit, kind) need no row but run in the service after the company check.
		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
			KpiRules.CheckGoal(GoalId).Concat(KpiRules.CheckNumber(NumberValue)).Concat(KpiRules.CheckTime(TimeValue));
	}
}
