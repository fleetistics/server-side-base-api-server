namespace api_server.CompanyBroadcasts
{
	/// <summary>One broadcast of the company's history.</summary>
	public class BroadcastDto
	{
		public required int Id { get; set; }
		public required string Message { get; set; }
		public required int SentByUserId { get; set; }
		/// <summary>The sender's display name, else first and last name, else user name.</summary>
		public required string SentByName { get; set; }
		/// <summary>How many colleagues it reached (the sender is not counted).</summary>
		public required int RecipientCount { get; set; }
		/// <summary>Unix time, seconds.</summary>
		public required DateTime SentDate { get; set; }
	}
}
