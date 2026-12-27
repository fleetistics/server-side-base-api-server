using System.ComponentModel.DataAnnotations;

namespace api_server.DesignComponents
{
	/// <summary>Replaces the portal pages one design route is linked to.</summary>
	public class DesignRoutePagesPutDto : IValidatableObject
	{
		/// <summary>The complete new set of page ids; empty removes every link.</summary>
		[Required, MaxLength(200)]
		public List<int> PageIds { get; set; } = null!;

		/// <summary>The page ids the route had when the editor was opened; a different current set means someone else saved first.</summary>
		[Required, MaxLength(200)]
		public List<int> ExpectedPageIds { get; set; } = null!;

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (PageIds.Distinct().Count() != PageIds.Count) yield return new ValidationResult("A page is listed twice.", [nameof(PageIds)]);
			if (ExpectedPageIds.Distinct().Count() != ExpectedPageIds.Count) yield return new ValidationResult("A page is listed twice.", [nameof(ExpectedPageIds)]);
		}
	}
}
