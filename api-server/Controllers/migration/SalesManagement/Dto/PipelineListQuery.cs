using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>Query of the pipeline list. Sort: company (default), contact, stage, temperature, value, fleet, owner, source, lastContact, added. PageSize 1..500 (default 25).</summary>
	public class PipelineListQuery : IValidatableObject
	{
		public string? Search { get; set; }
		public int? OwnerUserId { get; set; }
		public short? StageId { get; set; }
		public string? Sort { get; set; }
		public bool Descending { get; set; }
		public int Page { get; set; } = 1;
		public int PageSize { get; set; } = SalesLimits.DefaultPageSize;

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => SalesRules.Check(this);
	}
}
