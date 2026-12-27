namespace api_server.BillingManagement
{
	public class InvoiceFromJobDto
	{
		/// <summary>True to make another invoice for a job that already has one.</summary>
		public bool ConfirmAnother { get; set; }
	}

	/// <summary>A completed, invoiced or paid customer job, for the picker of a new invoice.</summary>
	public class InvoiceableJobDto
	{
		public required int Id { get; set; }
		public required int Number { get; set; }
		public required string Title { get; set; }
		public required string ContactName { get; set; }
		public string? CompanyName { get; set; }
		public required short StepId { get; set; }
	}

	public class InvoiceableJobListDto
	{
		public required List<InvoiceableJobDto> Items { get; set; }
		public required bool HasMore { get; set; }
	}
}
