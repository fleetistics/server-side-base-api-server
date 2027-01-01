namespace db_model.SalesManagement
{
	/// <summary>The codes of <see cref="SalesQuoteEvent.TypeId"/>.</summary>
	public static class SalesQuoteEventType
	{
		public const short Created = 1;
		public const short Edited = 2;
		public const short Sent = 3;
		public const short NewExpiry = 4;
		public const short Accepted = 5;
		public const short Declined = 6;
	}

	/// <summary>The history of a Sales quote.</summary>
	public class SalesQuoteEvent
	{
		public int Id { get; set; }
		public int DocumentId { get; set; }
		public short TypeId { get; set; }
		public int UserId { get; set; }
		public DateTime Date { get; set; }
		public string? Note { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
