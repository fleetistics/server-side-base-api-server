using api_server.CompanySettings;

namespace api_server.DemoAccounts
{
	/// <summary>The day of a staff company: a demo's days are counted in its time zone.</summary>
	public sealed class DemoCalendar(ICompanySettingsService settings, TimeProvider time)
	{
		public async Task<DateOnly> TodayAsync(int ownerCompanyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await settings.GetTimeZoneIdAsync(ownerCompanyId, cancellationToken), time.GetUtcNow(), out _);
	}
}
