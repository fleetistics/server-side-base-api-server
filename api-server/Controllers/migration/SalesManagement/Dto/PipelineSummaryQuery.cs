using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>The same filters as the list, without the stage.</summary>
	public class PipelineSummaryQuery : IValidatableObject
	{
		public string? Search { get; set; }
		public int? OwnerUserId { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => SalesRules.Check(this);
	}
}
