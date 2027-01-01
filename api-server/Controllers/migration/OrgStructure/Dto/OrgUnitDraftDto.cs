using System.ComponentModel.DataAnnotations;
using api_server.core;

namespace api_server.OrgStructure
{
	/// <summary>A new level of a draft, with a temporary key. Its parent is <c>ParentId</c>, or <c>ParentKey</c> when that is a new level too.</summary>
	public class OrgUnitDraftAddDto : OrgUnitCreateDto
	{
		[Required, MaxLength(50)]
		public required string Key { get; set; }

		[MaxLength(50)]
		public string? ParentKey { get; set; }
	}

	/// <summary>The changed fields of a level (as in a patch). <c>ParentKey</c> moves it under a new level of the draft.</summary>
	public class OrgUnitDraftChangeDto : OrgUnitPatchDto
	{
		public int Id { get; set; }

		[Required]
		public required string Version { get; set; }

		[MaxLength(50)]
		public string? ParentKey { get; set; }
	}

	public class OrgUnitDraftRemoveDto
	{
		public int Id { get; set; }

		[Required]
		public required string Version { get; set; }
	}

	/// <summary>The whole draft of the diagram, saved at once.</summary>
	public class OrgUnitDraftDto : IValidatableObject
	{
		public const int MaxChanges = 500;

		public List<OrgUnitDraftAddDto> Added { get; set; } = [];
		public List<OrgUnitDraftChangeDto> Changed { get; set; } = [];
		public List<OrgUnitDraftRemoveDto> Removed { get; set; } = [];

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (Added == null || Changed == null || Removed == null || Added.Any(a => a == null) || Changed.Any(c => c == null) || Removed.Any(r => r == null))
			{
				yield return new ValidationResult("The draft is not complete.", ["Added"]);
				yield break;
			}
			var count = Added.Count + Changed.Count + Removed.Count;
			if (count == 0) yield return new ValidationResult("There is nothing to save.", ["Added"]);
			if (count > MaxChanges) yield return new ValidationResult($"At most {MaxChanges} changes can be saved at once.", ["Added"]);
			if (Added.Select(a => a.Key).Distinct().Count() != Added.Count) yield return new ValidationResult("Two new levels have the same key.", ["Added"]);
			var ids = Changed.Select(c => c.Id).Concat(Removed.Select(r => r.Id)).ToList();
			if (ids.Distinct().Count() != ids.Count) yield return new ValidationResult("A level is in the draft twice.", ["Changed"]);
		}
	}
}
