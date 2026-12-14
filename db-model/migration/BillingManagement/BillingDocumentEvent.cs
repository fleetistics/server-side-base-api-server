namespace db_model.BillingManagement
{
	/// <summary>One entry of an invoice's activity log, written in the same transaction as the action. Edits of a draft are not logged.</summary>
	public class BillingDocumentEvent
	{
		public int Id { get; set; }
		public int DocumentId { get; set; }
		/// <summary>A <see cref="BillingDocumentEventType"/> id.</summary>
		public short EventTypeId { get; set; }
		public int UserId { get; set; }
		public DateTime CreationDate { get; set; }
		public int? PaymentId { get; set; }
		public decimal? Amount { get; set; }
		public string? Note { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
