using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>The stage select of a row. No Version.</summary>
	public class OpportunityStageChangeDto : IValidatableObject
	{
		public short StageId { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => SalesRules.CheckOpportunityStage(StageId, "StageId");
	}
}
