namespace db_model.CompanyManagement
{
	/// <summary>
	/// The log of a message sent to all employees of a company: the history on the Communication page. The message itself and its recipient rows are
	/// <c>UserMessage</c> and <c>UserMessage2User</c> (Messages); this row is written in the same transaction.
	/// </summary>
	public class Broadcast
	{
		public int Id { get; set; }
		/// <summary>The sending company. Every query filters by it.</summary>
		public int CompanyId { get; set; }
		public int SenderUserId { get; set; }
		/// <summary>The <c>UserMessage</c> that was sent. One log row per message.</summary>
		public int UserMessageId { get; set; }
		/// <summary>A copy of the sent text (trimmed, 1..300), so the history is one table read.</summary>
		public string Message { get; set; } = default!;
		/// <summary>Who it reached: the active colleagues except the sender. At least 1.</summary>
		public int RecipientCount { get; set; }
		/// <summary>UTC, set once by the service.</summary>
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
