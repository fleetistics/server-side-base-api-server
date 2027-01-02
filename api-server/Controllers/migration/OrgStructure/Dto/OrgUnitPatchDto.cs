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
		public Optional<string?> Street { get; set; }
		public Optional<string?> City { get; set; }
		public Optional<string?> State { get; set; }
		public Optional<string?> Zip { get; set; }
		public Optional<short> LevelId { get; set; }
		public Optional<int?> ParentId { get; set; }
		public Optional<bool> IsActive { get; set; }

		// Optional<T> skips the implicit attribute checks, so the rules are written here.
		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (Name is { IsSet: true, Value: null }) yield return new ValidationResult("Name cannot be empty.", ["Name"]);
			foreach (var r in OrgUnitText.Check(Name.IsSet ? Name.Value : null, Code.IsSet ? Code.Value : null, Location.IsSet ? Location.Value : null, nameRequired: false))
				yield return r;
			foreach (var r in OrgUnitText.CheckAddress(Street.IsSet ? Street.Value : null, City.IsSet ? City.Value : null, State.IsSet ? State.Value : null, Zip.IsSet ? Zip.Value : null))
				yield return r;
			if (LevelId is { IsSet: true } && LevelId.Value is < OrgUnitLevel.Corporate or > OrgUnitLevel.Department)
				yield return new ValidationResult("LevelId must be between 1 and 5.", ["LevelId"]);
		}
	}
}
