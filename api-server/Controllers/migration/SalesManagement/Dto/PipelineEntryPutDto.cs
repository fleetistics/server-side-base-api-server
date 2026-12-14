using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>Edit of stage, temperature, value and notes, with the Version as loaded (required).</summary>
	public class PipelineEntryPutDto : IValidatableObject
	{
		public short StageId { get; set; }
		public short TemperatureId { get; set; }
		public decimal? EstimatedValue { get; set; }
		public string? Notes { get; set; }
		public string? Version { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => SalesRules.Check(this);
	}
}
