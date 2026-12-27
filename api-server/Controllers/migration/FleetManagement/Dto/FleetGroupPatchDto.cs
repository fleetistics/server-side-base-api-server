using System.ComponentModel.DataAnnotations;
using exs.commons.Json;

namespace api_server.FleetManagement
{
	/// <summary>Partial update: only the fields sent change. A sent null or blank Name is refused; Description null or blank clears it; a sent Color must be one of the 8 keys.</summary>
	public class FleetGroupPatchDto : IValidatableObject
	{
		public Optional<string> Name { get; set; }
		public Optional<string?> Description { get; set; }
		public Optional<string> Color { get; set; }

		// Optional<T> skips the implicit attribute checks, so the rules are written here.
		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (Name.IsSet) foreach (var r in FleetGroupRules.CheckName(Name.Value)) yield return r;
			if (Description.IsSet) foreach (var r in FleetGroupRules.CheckDescription(Description.Value)) yield return r;
			if (Color.IsSet) foreach (var r in FleetGroupRules.CheckColor(Color.Value)) yield return r;
		}
	}
}
