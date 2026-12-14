namespace api_server.BillingManagement
{
	public class StatementLineDto
	{
		public required DateOnly Date { get; set; }
		/// <summary>invoice, payment or writeoff.</summary>
		public required string Kind { get; set; }
		public required int InvoiceId { get; set; }
		public required string Description { get; set; }
		public required decimal Charge { get; set; }
		public required decimal Credit { get; set; }
		/// <summary>Running balance after this line.</summary>
		public required decimal Balance { get; set; }
	}
}
