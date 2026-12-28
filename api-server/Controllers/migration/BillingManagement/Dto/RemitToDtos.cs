namespace api_server.BillingManagement
{
	/// <summary>The remit-to details as an invoice shows them.</summary>
	public class InvoiceRemitToDto
	{
		public required string Payee { get; set; }
		public required string Address { get; set; }
		public string? Phone { get; set; }
		public string? Email { get; set; }
		public string? Note { get; set; }
	}

	/// <summary>The company's remit-to details. Nothing stored yet: empty Payee and Address, Version 0.</summary>
	public class RemitToDto : InvoiceRemitToDto
	{
		/// <summary>The stale-edit token; 0 while nothing is stored.</summary>
		public required long Version { get; set; }
	}

	public class RemitToPutDto
	{
		public string? Payee { get; set; }
		public string? Address { get; set; }
		public string? Phone { get; set; }
		public string? Email { get; set; }
		public string? Note { get; set; }
		/// <summary>As read; 0 for the first save.</summary>
		public long Version { get; set; }
	}
}
