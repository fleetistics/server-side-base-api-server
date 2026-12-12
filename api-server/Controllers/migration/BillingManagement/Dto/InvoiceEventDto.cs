namespace api_server.BillingManagement
{
	/// <summary>One entry of the activity log.</summary>
	public class InvoiceEventDto
	{
		public required int Id { get; set; }
		public required short TypeId { get; set; }
		public required string TypeName { get; set; }
		public required DateTime At { get; set; }
		public required string UserName { get; set; }
		public decimal? Amount { get; set; }
		public string? PaymentNumber { get; set; }
		public string? Note { get; set; }
	}
}
