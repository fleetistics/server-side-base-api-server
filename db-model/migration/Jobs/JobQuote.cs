namespace db_model.Jobs
{
	public static class JobQuoteEventType
	{
		public const short Created = 1;
		public const short Edited = 2;
		public const short Sent = 3;
		public const short NewExpiry = 4;
		public const short Accepted = 5;
		public const short Declined = 6;
	}

	/// <summary>
	/// What a job quote has beyond its billing document (type Quote, context Job), one row per quote. Amounts, status, dates and lines live on the
	/// document; the linked job is the document's SourceId.
	/// </summary>
	public class JobQuoteInfo
	{
		public int DocumentId { get; set; }
		/// <summary>What is quoted.</summary>
		public string Title { get; set; } = default!;
		public string? Item { get; set; }
		/// <summary>The request the quote was made from. Several quotes may name one request.</summary>
		public int? RequestId { get; set; }
	}

	public class JobQuoteEvent
	{
		public int Id { get; set; }
		public int DocumentId { get; set; }
		public short TypeId { get; set; }
		public int UserId { get; set; }
		public DateTime Date { get; set; }
		public string? Note { get; set; }
	}
}
