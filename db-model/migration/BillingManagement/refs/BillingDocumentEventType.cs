namespace db_model.BillingManagement
{
	/// <summary>The kinds of entry in an invoice's activity log.</summary>
	public class BillingDocumentEventType
	{
		public const short Created = 1;
		public const short Issued = 2;
		public const short PaymentRecorded = 3;
		public const short PaymentVoided = 4;
		public const short Voided = 5;
		public const short Closed = 6;
		public const short Archived = 7;
		public const short Unarchived = 8;
		public const short RefundRecorded = 9;
		public const short SalesTaxChanged = 10;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
