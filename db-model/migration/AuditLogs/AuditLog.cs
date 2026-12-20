namespace db_model.AuditLogs
{
	/// <summary>
	/// One event of the audit trail: who did what, and when. Append-only. Rows are read by the Audit Log page (90-day window, no purge job yet: growth is one row per audited action, so
	/// plan a retention delete on <c>Date</c> before anything writes here at volume).
	/// The IP and the login/logout times are NOT stored here: the page reads them from the linked <c>UserSession</c> when it shows a row.
	/// </summary>
	public class AuditLog
	{
		public long Id { get; set; }

		/// <summary>When the event happened (UTC).</summary>
		public DateTime Date { get; set; }

		/// <summary>The actor. <see cref="AuditLogsConstants.SystemUserId"/> for System events.</summary>
		public int UserId { get; set; }

		/// <summary>The company the event belongs to. <see cref="AuditLogsConstants.SystemCompanyId"/> for System events (visible to a SiteOwner only).</summary>
		public int CompanyId { get; set; }

		/// <summary>The session the actor was signed in with. Null for System events.</summary>
		public int? UserSessionId { get; set; }

		public short AuditActionTypeId { get; set; }

		/// <summary>The event in a sentence (up to 500 characters). Searched by the page. Never holds an IP address.</summary>
		public required string Summary { get; set; }

		/// <summary>Optional structured metadata (jsonb), e.g. <c>{"count":2}</c>. Never holds an IP address or session data.</summary>
		public string? Details { get; set; }

		public DateTime LatestUpdate { get; set; }
	}
}
