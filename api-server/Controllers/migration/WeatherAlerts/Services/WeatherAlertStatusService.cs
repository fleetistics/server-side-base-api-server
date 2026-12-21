using api_server.CompanyMap;
using db_model.WeatherAlerts;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_server.WeatherAlerts
{
	public interface IWeatherAlertStatusService
	{
		Task<WeatherAlertQueryResult<WeatherAlertStatusDto>> GetAsync(int userId, int companyId, CancellationToken cancellationToken);
	}

	/// <summary>Keeps the last status answer for <see cref="Lifetime"/>. The answer has no company data, so one copy serves every caller.</summary>
	public sealed class WeatherAlertStatusCache(TimeProvider time)
	{
		public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);
		private (DateTimeOffset At, WeatherAlertStatusDto Value)? mLast;

		public async Task<WeatherAlertStatusDto> GetAsync(Func<Task<WeatherAlertStatusDto>> compute)
		{
			var last = mLast;
			var now = time.GetUtcNow();
			if (last != null && now - last.Value.At < Lifetime && now >= last.Value.At) return last.Value.Value;
			var value = await compute();
			mLast = (now, value);   // two callers may compute at the same moment: both answers are right, the later one is kept
			return value;
		}
	}

	/// <summary>
	/// Whether the alert feeder is alive (companyMapWeather_v2_plan.md). Reads <c>weather_alert_feed_state</c> (job "lifecycle", written by the feeder after every run) and the newest inbox row.
	/// Reads only; an empty table is an answer ("stale, never ran"), not an error.
	/// </summary>
	public sealed class WeatherAlertStatusService(IRepository repository, TimeProvider time, WeatherAlertStatusCache cache, IOptions<WeatherAlertsOptions> options) : IWeatherAlertStatusService
	{
		/// <summary>The feeder's job name for the alert lifecycle sweep.</summary>
		public const string LifecycleJob = "lifecycle";
		public const string LifecycleStaleReason = "LifecycleStale";
		public const string OpenWeatherInboxStaleReason = "OpenWeatherInboxStale";

		public async Task<WeatherAlertQueryResult<WeatherAlertStatusDto>> GetAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			var access = await CompanyMapDeviceSetReader.CheckAccessAsync(repository, userId, companyId, cancellationToken);
			if (access == CompanyMapAccess.Forbidden) return new(WeatherAlertQueryOutcome.Forbidden);
			if (access != CompanyMapAccess.Allowed) return new(WeatherAlertQueryOutcome.CompanyUnavailable);
			var dto = await cache.GetAsync(() => ComputeAsync(cancellationToken));
			return new(WeatherAlertQueryOutcome.Done, dto);
		}

		private async Task<WeatherAlertStatusDto> ComputeAsync(CancellationToken cancellationToken)
		{
			var now = time.GetUtcNow().UtcDateTime;
			var settings = options.Value;
			var lifecycle = await repository.GetQueryable<WeatherAlertFeedState>(s => s.Job == LifecycleJob).AsNoTracking()
				.Select(s => s.LastSuccessDate).FirstOrDefaultAsync(cancellationToken);
			DateTime? inbox = await repository.GetQueryable<WeatherAlertInbox>().AsNoTracking()
				.OrderByDescending(i => i.ReceivedDate).Select(i => (DateTime?)i.ReceivedDate).FirstOrDefaultAsync(cancellationToken);

			var reasons = new List<string>();
			if (lifecycle == null || lifecycle.Value < now - TimeSpan.FromSeconds(settings.FeederStaleSeconds)) reasons.Add(LifecycleStaleReason);
			if (inbox == null || inbox.Value < now - TimeSpan.FromMinutes(settings.OpenWeatherStaleMinutes)) reasons.Add(OpenWeatherInboxStaleReason);
			return new WeatherAlertStatusDto { LifecycleLastSuccess = lifecycle, OpenWeatherInboxNewest = inbox, Stale = reasons.Count > 0, StaleReasons = reasons };
		}
	}
}
