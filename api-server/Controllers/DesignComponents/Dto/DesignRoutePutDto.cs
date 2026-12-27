using System.ComponentModel.DataAnnotations;

namespace api_server.DesignComponents
{
	/// <summary>
	/// Sets the area, migration stage and status of one design route and the status of its component. The Expected values are the ones
	/// the editor was opened with; a different stored value means someone else saved first.
	/// </summary>
	public class DesignRoutePutDto : IValidatableObject
	{
		/// <summary>The area of the route; missing means "clear it".</summary>
		[Range(0, short.MaxValue)]
		public int? AiDesignAreaId { get; set; }

		/// <summary>The migration stage of the route; missing means "clear it".</summary>
		[Range(0, short.MaxValue)]
		public int? MigrationStage { get; set; }

		/// <summary>The route status (EAidComponentStatus, 1 to 4).</summary>
		[Required, Range(1, 4)]
		public int? StatusId { get; set; }

		/// <summary>The component status (EAidComponentStatus, 1 to 4); missing when the route has no component.</summary>
		[Range(1, 4)]
		public int? ComponentStatusId { get; set; }

		public int? ExpectedAiDesignAreaId { get; set; }

		public int? ExpectedMigrationStage { get; set; }

		[Required]
		public int? ExpectedStatusId { get; set; }

		public int? ExpectedComponentStatusId { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (ComponentStatusId == null && ExpectedComponentStatusId != null) yield return new ValidationResult("A component status cannot be cleared.", [nameof(ComponentStatusId)]);
		}
	}
}
