using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>The board move: the new stage. No Version.</summary>
	public class PipelineStageMoveDto : IValidatableObject
	{
		public short StageId { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => SalesRules.CheckPipelineStage(StageId, "StageId");
	}
}
