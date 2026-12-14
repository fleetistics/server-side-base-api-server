using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>Query of the company picker. Search at most 100 characters; Limit 1..50 (default 20); NotInPipeline true leaves out companies already in the pipeline.</summary>
	public class SalesCompanyQuery : IValidatableObject
	{
		public string? Search { get; set; }
		public int Limit { get; set; } = SalesLimits.PickerDefault;
		public bool NotInPipeline { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => SalesRules.Check(this);
	}
}
