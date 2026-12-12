using System.ComponentModel.DataAnnotations;
using exs.commons.Json;

namespace api_server.CompanyManagement
{
	/// <summary>
	/// Partial update: only the fields sent change. A sent null Unit or GoalId is refused (400 with the field key). NumberValue or TimeValue null clears the value ("No target set yet").
	/// Changing the unit never changes the value. An empty body changes nothing.
	/// </summary>
	public class KpiStandardPatchDto : IValidatableObject
	{
		public Optional<string> Unit { get; set; }
		public Optional<short?> GoalId { get; set; }
		public Optional<double?> NumberValue { get; set; }
		public Optional<string?> TimeValue { get; set; }

		// Optional<T> skips the implicit attribute checks, so the rules are written here (formats and ranges; kind and unit membership need the row).
		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (Unit.IsSet) foreach (var r in KpiRules.CheckUnit(Unit.Value)) yield return r;
			if (GoalId.IsSet)
			{
				if (GoalId.Value == null) yield return new ValidationResult("GoalId is required.", ["GoalId"]);
				else foreach (var r in KpiRules.CheckGoal(GoalId.Value)) yield return r;
			}
			if (NumberValue.IsSet) foreach (var r in KpiRules.CheckNumber(NumberValue.Value)) yield return r;
			if (TimeValue.IsSet) foreach (var r in KpiRules.CheckTime(TimeValue.Value)) yield return r;
		}
	}
}
