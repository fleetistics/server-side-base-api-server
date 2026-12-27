using System.ComponentModel.DataAnnotations;
using db_model.FleetManagement;

namespace api_server.FleetManagement
{
	/// <summary>A new group. Name 1..100, Description at most 500 (blank = none), Color one of the 8 keys (blue when not sent).</summary>
	public class FleetGroupCreateDto : IValidatableObject
	{
		[Required, MaxLength(FleetGroupLimits.Name + FleetGroupLimits.RawSlack)]
		public string? Name { get; set; }

		[MaxLength(FleetGroupLimits.Description + FleetGroupLimits.RawSlack)]
		public string? Description { get; set; }

		[MaxLength(FleetGroupLimits.Color)]
		public string? Color { get; set; }

		// Runs only when the attribute checks pass.
		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
			FleetGroupRules.CheckName(Name).Concat(FleetGroupRules.CheckDescription(Description)).Concat(Color == null ? [] : FleetGroupRules.CheckColor(Color));
	}
}
