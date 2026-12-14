namespace api_server.OrgAssets
{
	/// <summary>The pure rules of transfers and loans (no database).</summary>
	public static class OrgTransferRules
	{
		/// <summary>
		/// "Today" in a time zone: the calendar date at <paramref name="utcNow"/> there. An id the machine does not know counts as UTC (the caller logs it);
		/// <paramref name="knownZone"/> tells which of the two happened.
		/// </summary>
		public static DateOnly TodayIn(string? timeZoneId, DateTimeOffset utcNow, out bool knownZone) =>
			// One implementation, shared with the warranties of the Assets area.
			api_server.CompanySettings.CompanyToday.In(timeZoneId, utcNow, out knownZone);

		public static DateOnly TodayIn(string? timeZoneId, DateTimeOffset utcNow) => TodayIn(timeZoneId, utcNow, out _);

		/// <summary>The reason as stored: trimmed, null when empty.</summary>
		public static string? NormalizeReason(string? reason) => string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

		/// <summary>A loan is overdue when it is active and its return-by date is before today.</summary>
		public static bool IsOverdue(short kindId, DateTime? returnedDate, DateOnly? until, DateOnly today) =>
			kindId == db_model.OrgStructure.OrgTransferKind.Loan && returnedDate == null && until != null && until < today;
	}
}
