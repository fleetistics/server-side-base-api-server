namespace db_model.Notifications
{
	/// <summary>One per company that saved its settings; its LatestUpdate is the version of the Save.</summary>
	public class NotificationSettings
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>The portal's address, for the links of the emails.</summary>
		public string? PortalUrl { get; set; }
		public DateTime ChangedDate { get; set; }
		public int ChangedByUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>The channels of one event of a company. No row means both are off.</summary>
	public class NotificationRule
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary><see cref="NotificationEvent"/>.</summary>
		public short EventId { get; set; }
		public bool BellOn { get; set; }
		public bool EmailOn { get; set; }
		/// <summary>When the worker looks again. Null: at once. Not used for orders.</summary>
		public DateTime? NextCheckDate { get; set; }
		/// <summary>The newest geofence event that is done with.</summary>
		public int LastGeofenceEventId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public class NotificationRulePerson
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public short EventId { get; set; }
		public int UserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>What was already reported, so it is told once.</summary>
	public class NotificationState
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public short EventId { get; set; }
		/// <summary>A service schedule or an asset, by the event.</summary>
		public int SubjectId { get; set; }
		/// <summary><see cref="NotificationReported"/>.</summary>
		public short StateId { get; set; }
		/// <summary>The starting point of the service cycle that was reported; null for an asset.</summary>
		public string? Cycle { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>One thing a company's people were told. Its bell rows and emails point to it.</summary>
	public class CompanyNotice
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public short EventId { get; set; }
		public required string Title { get; set; }
		/// <summary>With the markup of notice texts.</summary>
		public required string Body { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>One email: of a notice to one person, or a reminder to a case's contact. No address is stored.</summary>
	public class NotificationEmail
	{
		public int Id { get; set; }
		public int? NoticeId { get; set; }
		/// <summary><see cref="SupportCaseReminder"/>.</summary>
		public int? ReminderId { get; set; }
		/// <summary>The person, for a notice.</summary>
		public int? UserId { get; set; }
		/// <summary>The values of <c>ReportEmailStatus</c>.</summary>
		public short EmailStatusId { get; set; }
		/// <summary>The reference of the latest email in the outbox.</summary>
		public string? EmailRef { get; set; }
		public DateTime? EmailDate { get; set; }
		public short Attempts { get; set; }
		public DateTime? NextAttempt { get; set; }
		public string? Problem { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A reminder text of a company.</summary>
	public class ReminderTemplate
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>Unique in the company without regard to case.</summary>
		public required string Name { get; set; }
		/// <summary><see cref="ReminderCategory"/>.</summary>
		public short CategoryId { get; set; }
		public required string Subject { get; set; }
		public required string Text { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>The reminder of one support case, sent while the case waits for the customer.</summary>
	public class SupportCaseReminder
	{
		public int Id { get; set; }
		public int CaseId { get; set; }
		public bool IsOn { get; set; }
		public short EveryDays { get; set; }
		public required string Subject { get; set; }
		public required string Text { get; set; }
		public string? PortalUrl { get; set; }
		/// <summary>When the latest reminder was made; the days count from it.</summary>
		public DateTime? LastReminderDate { get; set; }
		public DateTime ChangedDate { get; set; }
		public int ChangedByUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
