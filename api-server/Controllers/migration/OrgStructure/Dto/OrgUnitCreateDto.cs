using System.ComponentModel.DataAnnotations;
using api_server.core;
using db_model.OrgStructure;

namespace api_server.OrgStructure
{
	/// <summary>Creates the root (ParentId null, level Corporate, only when the company has no unit) or a child.</summary>
	public class OrgUnitCreateDto : IValidatableObject
	{
		[Required, MaxLength(OrgUnitLimits.Name * 3)]
		public required string Name { get; set; }

		[Range(OrgUnitLevel.Corporate, OrgUnitLevel.Branch)]
		public short LevelId { get; set; }

		/// <summary>Null creates the root.</summary>
		[MeaningfulNull]
		public int? ParentId { get; set; }

		[MaxLength(OrgUnitLimits.Code * 3)]
		public string? Code { get; set; }

		[MaxLength(OrgUnitLimits.Location * 3)]
		public string? Location { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			foreach (var r in OrgUnitText.Check(Name, Code, Location, nameRequired: true)) yield return r;
		}
	}

	/// <summary>Text rules shared by the create and patch bodies, applied to the trimmed values (what the service stores).</summary>
	public static class OrgUnitText
	{
		public static string? NormalizeName(string? name) => name?.Trim();
		public static string? NormalizeCode(string? code) => string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();
		public static string? NormalizeLocation(string? location) => string.IsNullOrWhiteSpace(location) ? null : location.Trim();

		public static IEnumerable<ValidationResult> Check(string? name, string? code, string? location, bool nameRequired)
		{
			if (name != null || nameRequired)
			{
				var n = NormalizeName(name);
				if (string.IsNullOrEmpty(n)) yield return new ValidationResult("Name cannot be empty.", ["Name"]);
				else if (n.Length > OrgUnitLimits.Name) yield return new ValidationResult($"Name can have at most {OrgUnitLimits.Name} characters.", ["Name"]);
			}
			if (NormalizeCode(code) is { } c && c.Length > OrgUnitLimits.Code)
				yield return new ValidationResult($"Code can have at most {OrgUnitLimits.Code} characters.", ["Code"]);
			if (NormalizeLocation(location) is { } l && l.Length > OrgUnitLimits.Location)
				yield return new ValidationResult($"Location can have at most {OrgUnitLimits.Location} characters.", ["Location"]);
		}
	}
}
