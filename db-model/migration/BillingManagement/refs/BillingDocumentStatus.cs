namespace db_model.BillingManagement
{
	/// <summary>The status of a <see cref="BillingDocument"/>. Ids are global and never renumbered; which ones a type may hold is a code rule.</summary>
	public class BillingDocumentStatus
	{
		public const short Draft = 1;
		public const short Sent = 2;
		/// <summary>Set by item 14 (quote to order).</summary>
		public const short Accepted = 3;
		public const short Declined = 4;
		/// <summary>Order statuses (type 2). A Completed or Cancelled order is final.</summary>
		public const short Open = 5;
		public const short Completed = 6;
		public const short Cancelled = 7;

		/// <summary>Invoice statuses (type 3; Draft is shared). Paid, Partial and Past due are computed, never stored.</summary>
		public const short Issued = 8;
		public const short Void = 9;
		public const short Closed = 10;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
