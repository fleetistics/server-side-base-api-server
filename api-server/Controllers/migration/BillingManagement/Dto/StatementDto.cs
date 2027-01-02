namespace api_server.BillingManagement
{
	/// <summary>The seller's statement of one buyer account for one month. Void invoices and void payments are left out.</summary>
	public class StatementDto
	{
		/// <summary>The company whose statement this is; the print reads its letterhead.</summary>
		public required int SellerCompanyId { get; set; }
		public required int BuyerCompanyId { get; set; }
		public required string BuyerName { get; set; }
		public required string AccountNumber { get; set; }
		public required string SellerName { get; set; }
		public required string PaymentTermName { get; set; }
		public required DateOnly Month { get; set; }
		public required DateOnly PeriodStart { get; set; }
		public required DateOnly PeriodEnd { get; set; }
		public required DateOnly AsOf { get; set; }
		public required decimal Opening { get; set; }
		public required decimal Charges { get; set; }
		/// <summary>Payments and write-offs.</summary>
		public required decimal Credits { get; set; }
		public required decimal Closing { get; set; }
		/// <summary>The earliest due date of the invoices that still have a balance at <see cref="AsOf"/>.</summary>
		public DateOnly? NextDueDate { get; set; }
		public required List<StatementLineDto> Lines { get; set; }
		public required StatementAgingDto Aging { get; set; }
	}
}
