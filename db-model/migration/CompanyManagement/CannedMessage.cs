namespace db_model.CompanyManagement
{
	/// <summary>A pre-written message of a company, picked in the Messaging composer and the broadcast dialog. Plain text.</summary>
	public class CannedMessage
	{
		public int Id { get; set; }
		/// <summary>The owning company. Every query filters by it.</summary>
		public int CompanyId { get; set; }
		/// <summary>Trimmed, 1..60. Unique per company, case-insensitive (shared collation and a unique index).</summary>
		public string Title { get; set; } = default!;
		/// <summary>Trimmed, 1..300, plain text.</summary>
		public string Message { get; set; } = default!;
		/// <summary>UTC, set once by the service.</summary>
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
