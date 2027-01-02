using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	/// <summary>The sales tax of an invoice made under state rules, as the seller sees it.</summary>
	public class InvoiceTaxDto
	{
		/// <summary>The tax lines as every view of the invoice shows them, the customer's included.</summary>
		[Required] public List<InvoiceTaxLineDto> Lines { get; set; } = [];
		public bool IsApplied { get; set; }
		/// <summary>No state could be read and nobody has decided: the invoice cannot be issued yet.</summary>
		public bool NeedsState { get; set; }
		public string? State { get; set; }
		public string? ChosenState { get; set; }
		public string? ChosenPlace { get; set; }
		/// <summary>For the seller only: why no tax, or not all of it, is charged.</summary>
		[Required] public List<string> Notes { get; set; } = [];
	}

	public class InvoiceTaxLineDto
	{
		[Required] public string Label { get; set; } = "";
		public decimal Amount { get; set; }
	}

	public static class SalesTaxAction
	{
		public const string Remove = "remove";
		public const string Apply = "apply";
		public const string Address = "address";
		/// <summary>A draft from before the company switched on its first state.</summary>
		public const string Settings = "settings";
	}

	public class InvoiceTaxActionDto
	{
		public long Version { get; set; }
		[Required, RegularExpression("^(remove|apply|address|settings)$")] public string Action { get; set; } = "";
		[MaxLength(2)] public string? State { get; set; }
		/// <summary>A place of the local rates, "none" for no local tax, empty to find it from the address.</summary>
		[MaxLength(100)] public string? Place { get; set; }
	}

	public class InvoiceTaxPreviewDto
	{
		public int BuyerCompanyId { get; set; }
		[Range(0, 100)] public decimal DiscountPercent { get; set; }
		[Range(0, 1000000)] public decimal ShippingCost { get; set; }
		[Required, MaxLength(200)] public List<InvoiceTaxPreviewLineDto> Lines { get; set; } = [];
	}

	public class InvoiceTaxPreviewLineDto
	{
		public int? ProductId { get; set; }
		public string? Name { get; set; }
		[Range(0, 1000000)] public decimal Quantity { get; set; }
		[Range(-1000000, 1000000)] public decimal UnitPrice { get; set; }
	}

	/// <summary>The figures a draft would be saved with.</summary>
	public class InvoiceTaxPreviewResultDto
	{
		/// <summary>Null when the draft is not under state rules: its one rate applies.</summary>
		public InvoiceTaxDto? SalesTax { get; set; }
		public decimal Subtotal { get; set; }
		public decimal DiscountAmount { get; set; }
		public decimal TaxAmount { get; set; }
		public decimal Total { get; set; }
	}
}
