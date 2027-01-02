using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using api_server.core;
using db_model.OrgStructure;

namespace api_server.OrgStructure
{
	/// <summary>Creates the root (ParentId null, level Corporate, only when the company has no unit) or a child.</summary>
	public class OrgUnitCreateDto : IValidatableObject
	{
		[Required, MaxLength(OrgUnitLimits.Name * 3)]
		public required string Name { get; set; }

		[Range(OrgUnitLevel.Corporate, OrgUnitLevel.Department)]
		public short LevelId { get; set; }

		/// <summary>Null creates the root.</summary>
		[MeaningfulNull]
		public int? ParentId { get; set; }

		[MaxLength(OrgUnitLimits.Code * 3)]
		public string? Code { get; set; }

		[MaxLength(OrgUnitLimits.Location * 3)]
		public string? Location { get; set; }

		[MaxLength(OrgUnitLimits.Street * 3)]
		public string? Street { get; set; }

		[MaxLength(OrgUnitLimits.City * 3)]
		public string? City { get; set; }

		/// <summary>Two letters.</summary>
		[MaxLength(10)]
		public string? State { get; set; }

		/// <summary>5 digits, or 5+4.</summary>
		[MaxLength(20)]
		public string? Zip { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			foreach (var r in OrgUnitText.Check(Name, Code, Location, nameRequired: true)) yield return r;
			foreach (var r in OrgUnitText.CheckAddress(Street, City, State, Zip)) yield return r;
		}
	}

	/// <summary>Text rules shared by the create and patch bodies, applied to the trimmed values (what the service stores).</summary>
	public static class OrgUnitText
	{
		public static string? NormalizeName(string? name) => name?.Trim();
		public static string? NormalizeCode(string? code) => string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();
		public static string? NormalizeLocation(string? location) => string.IsNullOrWhiteSpace(location) ? null : location.Trim();

		public static string? NormalizeState(string? state) => string.IsNullOrWhiteSpace(state) ? null : state.Trim().ToUpperInvariant();

		public static IEnumerable<ValidationResult> CheckAddress(string? street, string? city, string? state, string? zip)
		{
			if (NormalizeLocation(street) is { Length: > OrgUnitLimits.Street }) yield return new ValidationResult($"Street can have at most {OrgUnitLimits.Street} characters.", ["Street"]);
			if (NormalizeLocation(city) is { Length: > OrgUnitLimits.City }) yield return new ValidationResult($"City can have at most {OrgUnitLimits.City} characters.", ["City"]);
			if (NormalizeState(state) is { } s && (s.Length != OrgUnitLimits.State || !s.All(char.IsAsciiLetterUpper))) yield return new ValidationResult("State is two letters.", ["State"]);
			if (NormalizeLocation(zip) is { } z && !Regex.IsMatch(z, @"^[0-9]{5}(-?[0-9]{4})?$")) yield return new ValidationResult("ZIP is 5 digits, or 5+4.", ["Zip"]);
		}

		/// <summary>With a city, Location says "City, ST", so that there is one truth; when the city is taken away, what was derived from it goes too.</summary>
		public static void DeriveLocation(OrgUnit unit, bool hadCity)
		{
			if (unit.City != null) unit.Location = unit.State == null ? unit.City : $"{unit.City}, {unit.State}";
			else if (hadCity) unit.Location = null;
		}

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
