using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	/// <summary>Replaces a draft: the whole form plus the Version the client loaded (required). Shipping method and ship-to stay as copied.</summary>
	public class InvoicePutDto : IValidatableObject
	{
		public int BuyerCompanyId { get; set; }
		public int BuyerContactUserId { get; set; }
		/// <summary>1..5.</summary>
		public short PaymentTermId { get; set; }
		/// <summary>0..100, at most 2 decimals.</summary>
		public decimal DiscountPercent { get; set; }
		/// <summary>0..1,000,000, at most 2 decimals.</summary>
		public decimal ShippingCost { get; set; }
		public List<InvoiceLineInDto>? Lines { get; set; }
		public string? CustomerNotes { get; set; }
		public string? InternalNotes { get; set; }
		/// <summary>The <c>Version</c> of the invoice as loaded, sent back unchanged. Required.</summary>
		public long? Version { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => InvoiceRules.Check(this);
	}
}
