using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The New Order wizard's body. <c>AsDraft</c> true saves only a draft quote: the shipping fields are checked and not stored, and no discount applies (it applies at conversion).
	/// No attribute checks here: every rule lives in OrderRules.Check so all errors come back at once.
	/// </summary>
	public class OrderCreateDto : IValidatableObject
	{
		public int BuyerCompanyId { get; set; }
		public int BuyerContactUserId { get; set; }
		public List<OrderLineInDto>? Lines { get; set; }
		public short? ShippingMethodId { get; set; }
		/// <summary>Null = 0.</summary>
		public decimal? ShippingCost { get; set; }
		public string? ShipToAddress { get; set; }
		public string? CustomerNotes { get; set; }
		public bool AsDraft { get; set; }
		/// <summary>Only for an account that may pay by purchase order.</summary>
		public string? PurchaseOrderNumber { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => OrderRules.Check(this);
	}
}
