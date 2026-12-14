using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>Query of the opportunities list. Tab: open (default), won, lost, all. Sort: closeDate (default), name, company, stage, probability, amount, owner. PageSize 1..100 (default 25).</summary>
	public class OpportunityListQuery : IValidatableObject
	{
		public string? Tab { get; set; }
		public string? Search { get; set; }
		public string? Sort { get; set; }
		public bool Descending { get; set; }
		public int Page { get; set; } = 1;
		public int PageSize { get; set; } = SalesLimits.DefaultPageSize;

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => SalesRules.Check(this);
	}
}
