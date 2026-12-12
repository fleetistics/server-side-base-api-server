using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	/// <summary>Query of the wizard's customer search. Search is trimmed (at most 100); limit 1..50 (default 20). Rules in OrderRules.</summary>
	public class OrderAccountQuery : IValidatableObject
	{
		public string? Search { get; set; }
		public int Limit { get; set; } = db_model.BillingManagement.OrderLimits.AccountLimitDefault;

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => OrderRules.Check(this);
	}
}
