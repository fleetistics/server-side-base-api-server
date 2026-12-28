namespace api_server.Notifications
{
	public sealed class NotificationChannelDto
	{
		/// <summary>1 order, 2 maintenance, 3 geofence, 4 not reporting.</summary>
		public short EventId { get; set; }
		public bool BellOn { get; set; }
		public bool EmailOn { get; set; }
		/// <summary>Who is told; empty for orders, which go to the assigned person.</summary>
		public List<int>? UserIds { get; set; }
	}

	public sealed class NotificationMemberDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
		public bool HasEmail { get; set; }
	}

	/// <summary>Of the company's events in the last 24 hours; case reminders are not counted.</summary>
	public sealed class NotificationFiguresDto
	{
		/// <summary>Channels switched on.</summary>
		public int ActiveRules { get; set; }
		public int BellCount { get; set; }
		public int EmailCount { get; set; }
		public int FailedCount { get; set; }
	}

	public sealed class NotificationSettingsDto
	{
		/// <summary>Sent back with the Save; empty before the first one.</summary>
		public required string Version { get; set; }
		/// <summary>False while email is off on the server.</summary>
		public bool EmailAvailable { get; set; }
		public required List<NotificationChannelDto> Channels { get; set; }
		public required List<NotificationMemberDto> Members { get; set; }
		public required NotificationFiguresDto Figures { get; set; }
		public DateTime? ChangedDate { get; set; }
		public string? ChangedByName { get; set; }
	}

	public sealed class NotificationSettingsSaveDto
	{
		public string? Version { get; set; }
		public List<NotificationChannelDto>? Channels { get; set; }
	}

	public sealed class ReminderTemplateDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
		public short CategoryId { get; set; }
		public required string Subject { get; set; }
		public required string Text { get; set; }
		public required string Version { get; set; }
	}

	public sealed class ReminderTemplateSaveDto
	{
		public string? Name { get; set; }
		public short CategoryId { get; set; }
		public string? Subject { get; set; }
		public string? Text { get; set; }
		/// <summary>Of the template being changed.</summary>
		public string? Version { get; set; }
	}

	/// <summary>The reminder of one case.</summary>
	public sealed class CaseReminderDto
	{
		public bool IsOn { get; set; }
		public short EveryDays { get; set; }
		public required string Subject { get; set; }
		public required string Text { get; set; }
		public required string Version { get; set; }
		/// <summary>When the latest reminder that the mail service accepted was sent.</summary>
		public DateTime? LastSentDate { get; set; }
		/// <summary>Set when the latest reminder failed.</summary>
		public DateTime? FailedDate { get; set; }
		public string? Problem { get; set; }
	}

	public sealed class CaseReminderSaveDto
	{
		public bool IsOn { get; set; }
		public short? EveryDays { get; set; }
		public string? Subject { get; set; }
		public string? Text { get; set; }
		/// <summary>Of the stored reminder; empty when the case has none.</summary>
		public string? Version { get; set; }
	}
}
