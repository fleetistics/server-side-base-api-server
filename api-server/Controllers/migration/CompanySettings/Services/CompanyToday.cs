namespace api_server.CompanySettings
{
	/// <summary>The company's calendar day: pure, no database. The one implementation of "today in the company time zone" (transfers and loans, warranties).</summary>
	public static class CompanyToday
	{
		/// <summary>
		/// "Today" in a time zone: the calendar date at <paramref name="utcNow"/> there. An id the machine does not know counts as UTC;
		/// <paramref name="knownZone"/> tells which of the two happened.
		/// </summary>
		public static DateOnly In(string? timeZoneId, DateTimeOffset utcNow, out bool knownZone)
		{
			knownZone = true;
			if (!string.IsNullOrEmpty(timeZoneId))
			{
				try
				{
					var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
					return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, zone).DateTime);
				}
				catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
				{
					knownZone = false;
				}
			}
			else
			{
				knownZone = false;
			}
			return DateOnly.FromDateTime(utcNow.UtcDateTime);
		}

		/// <summary>The calendar date of an instant (a UTC date-time) in the time zone; UTC for an unknown id.</summary>
		public static DateOnly DateOf(string? timeZoneId, DateTime utcInstant) =>
			In(timeZoneId, new DateTimeOffset(DateTime.SpecifyKind(utcInstant, DateTimeKind.Utc)), out _);
	}
}
