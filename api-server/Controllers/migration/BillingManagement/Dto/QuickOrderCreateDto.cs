using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	/// <summary>A customer's request. There is no price field: the buyer never sets a price. All rules are in OrderRules.</summary>
	public class QuickOrderCreateDto : IValidatableObject
	{
		/// <summary>Null = the oldest book the caller's company is in.</summary>
		public int? SellerCompanyId { get; set; }
		public int ProductId { get; set; }
		/// <summary>Whole, 1..1,000,000.</summary>
		public int Quantity { get; set; }
		public short? PricingUnitId { get; set; }
		public string? Location { get; set; }
		public string? ContactCompany { get; set; }
		public string? ContactName { get; set; }
		public string? ContactEmail { get; set; }
		public string? ContactPhone { get; set; }
		public string? Notes { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => OrderRules.Check(this);
	}
}
