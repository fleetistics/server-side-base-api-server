using System.ComponentModel.DataAnnotations;
using db_model.OrgStructure;
using exs.commons.Json;

namespace api_server.OrgStructure
{
	/// <summary>
	/// Partial update of a unit: only the fields sent are changed. ParentId null on a non-root answers ParentRequired; Code or Location null (or empty) clears them.
	/// </summary>
	public class OrgUnitPatchDto : IValidatableObject
	{
		public Optional<string> Name { get; set; }
		public Optional<string?> Code { get; set; }
		public Optional<string?> Location { get; set; }
		public Optional<short> LevelId { get; set; }
		public Optional<int?> ParentId { get; set; }
		public Optional<bool> IsActive { get; set; }

		// Optional<T> skips the implicit attribute checks, so the rules are written here.
		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (Name is { IsSet: true, Value: null }) yield return new ValidationResult("Name cannot be empty.", ["Name"]);
			foreach (var r in OrgUnitText.Check(Name.IsSet ? Name.Value : null, Code.IsSet ? Code.Value : null, Location.IsSet ? Location.Value : null, nameRequired: false))
				yield return r;
			if (LevelId is { IsSet: true } && LevelId.Value is < OrgUnitLevel.Corporate or > OrgUnitLevel.Branch)
				yield return new ValidationResult("LevelId must be between 1 and 4.", ["LevelId"]);
		}
	}
}
