namespace db_model.AuditLogs
{
	/// <summary>Fixed values of the audit log area.</summary>
	public static class AuditLogsConstants
	{
		/// <summary>The existing "System" user (Id 0): the actor of events nobody did on screen (automatic suspensions, backups).</summary>
		public const int SystemUserId = 0;

		/// <summary>The existing "System" company (Id 0): owner of System events. Only a SiteOwner company sees them.</summary>
		public const int SystemCompanyId = 0;

		/// <summary>How long events are shown (the page's retention note). No job deletes older rows yet.</summary>
		public const int RetentionDays = 90;

		public const int SummaryMax = 500;
	}
}
