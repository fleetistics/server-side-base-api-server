using api_server.AuditLogs;
using api_server.CompanySettings;

namespace api_server.Home
{
	/// <summary>The company's today and the UTC instants at which its days start.</summary>
	public sealed record HomeDays(TimeZoneInfo Zone, DateOnly Today, DateTime Now)
	{
		public static async Task<HomeDays> ReadAsync(ICompanySettingsService settings, TimeProvider time, int companyId, CancellationToken cancellationToken)
		{
			var id = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var now = time.GetUtcNow();
			return new HomeDays(AuditLogRules.ZoneOf(id), CompanyToday.In(id, now, out _), now.UtcDateTime);
		}

		public DateTime StartOf(DateOnly day)
		{
			var local = day.ToDateTime(TimeOnly.MinValue);
			// Some zones skip midnight when the clocks move.
			while (Zone.IsInvalidTime(local)) local = local.AddMinutes(30);
			return TimeZoneInfo.ConvertTimeToUtc(local, Zone);
		}

		public DateOnly DayOf(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone));
	}
}
