using db_model.WeatherAlerts;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace api_server.WeatherAlerts
{
	/// <summary>What the company map context needs from the alert tables (companyMapWeather_v2_plan.md S4).</summary>
	public sealed record WeatherAlertMapChanges(
		List<WeatherAlertMapDto> Alerts, List<int> RemovedAlertIds, List<WeatherAlertDeviceMapDto> Devices, List<long> RemovedDeviceIds);

	/// <summary>
	/// The active alerts and the company's vehicles in reach of them (inside, or nearby for alerts with a nearby zone), by the map context's cursor protocol: the caller reads the database time first and passes the cursor minus its overlap.
	/// The feeder is the only writer; nothing here changes a table. Geometry is never loaded (only <c>IS NOT NULL</c> and the icon point), so a full reload stays light.
	/// <para>
	/// Indexes: the active alerts are the filtered index <c>IX_weather_alert_active</c>, ended ones <c>EndedDate</c>; the company's open stays <c>IX_weather_alert_device_company_open</c>,
	/// closed ones <c>LeftDate</c>. No new index is needed (checked 18 Dec 2026): every query starts from one of them.
	/// </para>
	/// </summary>
	public static class WeatherAlertMapReader
	{
		/// <summary>
		/// How long after its own end (<c>COALESCE(EndDate, ExpirationDate)</c>) an alert that the feeder has not ended yet is still sent. The feeder's housekeeping ends expired alerts every 60 s,
		/// so in the normal case the feeder decides and this never matters; it only covers a late or stopped feeder (the map must not show alerts that are over), and it is long enough that
		/// the feeder's own end (and a reopen by a late renewal) comes first. An alert with neither date is never ended by time (only by the feed).
		/// </summary>
		public static readonly TimeSpan ExpiryGrace = TimeSpan.FromMinutes(2);

		/// <param name="now">The database time of this request (the context service reads it first): an alert that ended by time more than <see cref="ExpiryGrace"/> ago is not sent, and one that crossed that line since the cursor is reported as removed.</param>
		/// <param name="since">The cursor minus the overlap; null for a full reload (everything active, nothing removed).</param>
		/// <param name="activeDeviceIds">The company's current Active devices.</param>
		/// <param name="hiddenDeviceIds">Devices whose location is private: they never appear in a stay, and a stay of theirs that was sent before is removed.</param>
		/// <param name="privacyChangedDeviceIds">Devices whose privacy changed since the cursor: their open stays are decided again (shown or removed).</param>
		public static async Task<WeatherAlertMapChanges> ReadAsync(IRepository repository, int companyId, DateTime now, DateTime? since, bool includeMarine,
			IReadOnlyCollection<int> activeDeviceIds, IReadOnlySet<int> hiddenDeviceIds, IReadOnlyCollection<int> privacyChangedDeviceIds, CancellationToken cancellationToken)
		{
			// Active = not ended by the feeder and not over by time for longer than the grace (see ExpiryGrace). An alert whose end moved out again (a renewal) is changed, so it comes back through LatestUpdate.
			var overBefore = now - ExpiryGrace;
			Expression<Func<WeatherAlert, bool>> isActive = a => a.EndedDate == null && (includeMarine || !a.IsMarine)
				&& ((a.EndDate ?? a.ExpirationDate) == null || (a.EndDate ?? a.ExpirationDate) >= overBefore);

			// Alerts that are active and (on an update) changed after the cursor; on a full reload all active ones.
			var alertQuery = repository.GetQueryable<WeatherAlert>(isActive);
			if (since != null) alertQuery = alertQuery.Where(a => a.LatestUpdate > since.Value);
			var alerts = await alertQuery.AsNoTracking()
				.OrderBy(a => a.Id)
				.Select(a => new WeatherAlertMapDto
				{
					Id = a.Id,
					ProviderId = a.ProviderId,
					EventKindId = a.EventKindId,
					LevelId = a.LevelId,
					SeverityId = a.SeverityId,
					IsMarine = a.IsMarine,
					Headline = a.Headline,
					AreaDescription = a.AreaDescription,
					EffectiveDate = a.EffectiveDate,
					OnsetDate = a.OnsetDate,
					EndDate = a.EndDate,
					ExpirationDate = a.ExpirationDate,
					IconLat = a.IconPoint != null ? a.IconPoint.Y : (double?)null,
					IconLon = a.IconPoint != null ? a.IconPoint.X : (double?)null,
					BboxMinLon = a.BboxMinLongitude,
					BboxMinLat = a.BboxMinLatitude,
					BboxMaxLon = a.BboxMaxLongitude,
					BboxMaxLat = a.BboxMaxLatitude,
					AreaVersion = a.AreaVersion,
					HasArea = a.AreaSimplified != null,
				})
				.ToListAsync(cancellationToken);

			// Removed since the cursor: ended by the feeder, or over by time (the grace ran out between the cursor and now) while the feeder has not ended them yet: that one changes no row,
			// so only this check tells the client. The marine switch does not matter here (removing an alert the client never had is harmless).
			var removedAlertIds = new List<int>();
			var expiredByTimeIds = new List<int>();
			if (since != null)
			{
				var sinceOver = since.Value - ExpiryGrace;
				removedAlertIds.AddRange(await repository.GetQueryable<WeatherAlert>(a => a.EndedDate != null && a.EndedDate > since.Value)
					.AsNoTracking().OrderBy(a => a.Id).Select(a => a.Id).ToListAsync(cancellationToken));
				expiredByTimeIds = await repository.GetQueryable<WeatherAlert>(a => a.EndedDate == null
						&& (a.EndDate ?? a.ExpirationDate) != null && (a.EndDate ?? a.ExpirationDate) >= sinceOver && (a.EndDate ?? a.ExpirationDate) < overBefore)
					.AsNoTracking().OrderBy(a => a.Id).Select(a => a.Id).ToListAsync(cancellationToken);
				removedAlertIds = removedAlertIds.Union(expiredByTimeIds).OrderBy(id => id).ToList();
			}

			// The company's open stays (inside or nearby) of alerts that are still active (and, with the marine switch off, not marine).
			var openQuery = from d in repository.GetQueryable<WeatherAlertDevice>(d => d.CompanyId == companyId && d.LeftDate == null)
							join a in repository.GetQueryable<WeatherAlert>(isActive) on d.WeatherAlertId equals a.Id
							select d;
			if (since != null)
			{
				var changed = privacyChangedDeviceIds.ToList();
				// The stays of an alert that comes in this delta are sent again too: an alert that was dropped as over by time and then renewed comes back, and its unchanged stays must come back with it.
				var changedAlertIds = alerts.Select(a => a.Id).ToList();
				openQuery = openQuery.Where(d => d.LatestUpdate > since.Value || changed.Contains(d.GpsDeviceId) || changedAlertIds.Contains(d.WeatherAlertId));
			}
			var open = await openQuery.AsNoTracking().OrderBy(d => d.Id)
				.Select(d => new { d.Id, d.WeatherAlertId, d.GpsDeviceId, d.EnteredDate, d.ProximityId, d.InsideEnteredDate, d.DistanceM, d.IsApproaching })
				.ToListAsync(cancellationToken);
			var active = activeDeviceIds as IReadOnlySet<int> ?? activeDeviceIds.ToHashSet();
			var devices = new List<WeatherAlertDeviceMapDto>();
			var removedDeviceIds = new List<long>();
			foreach (var stay in open)
			{
				// A stay of a hidden or no longer active device is not sent, and an earlier one is withdrawn: membership would reveal where the vehicle is.
				if (active.Contains(stay.GpsDeviceId) && !hiddenDeviceIds.Contains(stay.GpsDeviceId))
				{
					// Nearby stays are kept (the portal shows "N km away"); the client tells them apart by ProximityId.
					devices.Add(new WeatherAlertDeviceMapDto
					{
						Id = stay.Id, WeatherAlertId = stay.WeatherAlertId, GpsDeviceId = stay.GpsDeviceId, EnteredDate = stay.EnteredDate,
						ProximityId = stay.ProximityId, InsideEnteredDate = stay.InsideEnteredDate, DistanceM = stay.DistanceM, IsApproaching = stay.IsApproaching,
					});
				}
				else if (since != null)
				{
					removedDeviceIds.Add(stay.Id);
				}
			}
			if (since != null)
			{
				// Stays that closed since the cursor (the vehicle left, or the alert ended and the feeder closed them).
				var closed = await repository.GetQueryable<WeatherAlertDevice>(d => d.CompanyId == companyId && d.LeftDate != null && d.LeftDate > since.Value)
					.AsNoTracking().OrderBy(d => d.Id).Select(d => new { d.Id, d.GpsDeviceId }).ToListAsync(cancellationToken);
				removedDeviceIds.AddRange(closed.Where(d => !hiddenDeviceIds.Contains(d.GpsDeviceId)).Select(d => d.Id));
				// Open stays of an alert that is over by time but not ended yet are no longer sent (isActive above), so the client is told to drop them too.
				if (expiredByTimeIds.Count > 0)
				{
					var overStays = await repository.GetQueryable<WeatherAlertDevice>(d => d.CompanyId == companyId && d.LeftDate == null && expiredByTimeIds.Contains(d.WeatherAlertId))
						.AsNoTracking().OrderBy(d => d.Id).Select(d => new { d.Id, d.GpsDeviceId }).ToListAsync(cancellationToken);
					removedDeviceIds.AddRange(overStays.Where(d => !hiddenDeviceIds.Contains(d.GpsDeviceId)).Select(d => d.Id));
				}
			}
			return new WeatherAlertMapChanges(alerts, removedAlertIds, devices, removedDeviceIds.Distinct().ToList());
		}
	}
}
