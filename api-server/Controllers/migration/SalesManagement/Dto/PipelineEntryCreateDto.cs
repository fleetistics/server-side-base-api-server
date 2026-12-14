using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>Add lead: exactly one of CompanyId and NewCompany, with the entry fields.</summary>
	public class PipelineEntryCreateDto : IValidatableObject
	{
		public int? CompanyId { get; set; }
		public PipelineNewCompanyDto? NewCompany { get; set; }
		public short StageId { get; set; }
		public short TemperatureId { get; set; }
		public decimal? EstimatedValue { get; set; }
		public string? Notes { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => SalesRules.Check(this);
	}
}
