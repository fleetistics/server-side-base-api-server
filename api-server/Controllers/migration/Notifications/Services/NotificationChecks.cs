using System.Globalization;
using api_server.AuditLogs;
using api_server.CompanySettings;
using api_server.FleetManagement;
using db_model.Assets;
using db_model.CustomerNotices;
using db_model.FleetManagement;
using db_model.Gps;
using db_model.Map;
using db_model.Notifications;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Notifications
{
	/// <summary>
	/// The events the server finds by looking: services due or overdue, assets not reporting and geofence crossings. One rule of one company in its own
	/// transaction, with the rule row locked, so two servers never check it at once; what was reported is saved together with the notice.
	/// </summary>
	public sealed class NotificationChecks(IRepository repository, IServiceSchedulesService schedules, ICompanySettingsService companySettings, TimeProvider time)
	{
		private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(15);
		private static readonly TimeSpan GeofenceWindow = TimeSpan.FromMinutes(5);
		/// <summary>The rule of the portal's Fleet Status: not reporting after 21 days.</summary>
		private static readonly TimeSpan SilentAfter = TimeSpan.FromDays(21);
		private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

		public Task<List<int>> DueAsync(CancellationToken cancellationToken)
		{
			var now = time.GetUtcNow().UtcDateTime;
			return repository.GetQueryable<NotificationRule>(r => (r.BellOn || r.EmailOn) && r.EventId != NotificationEvent.Order
					&& (r.NextCheckDate == null || r.NextCheckDate <= now))
				.AsNoTracking().OrderBy(r => r.NextCheckDate).ThenBy(r => r.Id).Select(r => r.Id).ToListAsync(cancellationToken);
		}

		public async Task CheckAsync(int ruleId, CancellationToken cancellationToken)
		{
			var db = repository.DbContext;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var now = time.GetUtcNow().UtcDateTime;
				var locked = await db.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM notification_rule
					WHERE "Id" = {ruleId} AND ("BellOn" OR "EmailOn") AND ("NextCheckDate" IS NULL OR "NextCheckDate" <= {now})
					FOR UPDATE SKIP LOCKED
					""").ToListAsync(cancellationToken);
				if (locked.Count == 0) return;
				var rule = await repository.GetQueryable<NotificationRule>(r => r.Id == ruleId).AsTracking().SingleAsync(cancellationToken);

				// The rule row is changed only once, at the end: the writing of a notice saves in between.
				if (rule.EventId == NotificationEvent.Geofence)
				{
					if (await GeofenceAsync(rule, now, cancellationToken) is { } last) rule.LastGeofenceEventId = last;
				}
				else
				{
					if (rule.EventId == NotificationEvent.Maintenance) await MaintenanceAsync(rule, now, cancellationToken);
					else await SilentAsync(rule, now, cancellationToken);
					rule.NextCheckDate = now + CheckInterval;
				}
				await repository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
		}

		private Task<List<NotificationState>> StatesAsync(NotificationRule rule, CancellationToken cancellationToken) =>
			repository.GetQueryable<NotificationState>(s => s.CompanyId == rule.CompanyId && s.EventId == rule.EventId).AsTracking().ToListAsync(cancellationToken);

		private async Task ForgetAsync(List<int> ids, CancellationToken cancellationToken)
		{
			if (ids.Count > 0) await repository.GetQueryable<NotificationState>(s => ids.Contains(s.Id)).ExecuteDeleteAsync(cancellationToken);
		}

		private void Remember(NotificationRule rule, int subjectId, short state, string? cycle = null) =>
			repository.Create(new NotificationState { CompanyId = rule.CompanyId, EventId = rule.EventId, SubjectId = subjectId, StateId = state, Cycle = cycle });

		/// <summary>The starting point of a schedule: it moves when the service is done, not when only its title or interval is changed.</summary>
		private static string CycleOf(FleetServiceSchedule s) =>
			string.Create(CultureInfo.InvariantCulture, $"{s.LastServiceDate:yyyy-MM-dd}|{s.LastServiceMeters:R}|{s.LastServiceEngineSeconds:R}");

		/// <summary>A pending service is told once as due and once more as overdue in each cycle; a service that is later again is forgotten.</summary>
		private async Task MaintenanceAsync(NotificationRule rule, DateTime now, CancellationToken cancellationToken)
		{
			var known = (await StatesAsync(rule, cancellationToken)).ToDictionary(s => s.SubjectId);
			var found = new List<(ServiceScheduleState Service, bool Overdue)>();
			var later = new List<int>();
			foreach (var service in (await schedules.StatesAsync(rule.CompanyId, null, null, cancellationToken)).Where(s => s.IsPending))
			{
				var row = known.GetValueOrDefault(service.Schedule.Id);
				if (service.Due.State == ServiceDueState.Later)
				{
					if (row != null) later.Add(row.Id);
					continue;
				}
				if (service.Due.State is not (ServiceDueState.Week or ServiceDueState.Overdue)) continue;
				var overdue = service.Due.State == ServiceDueState.Overdue;
				var state = overdue ? NotificationReported.Overdue : NotificationReported.Due;
				var cycle = CycleOf(service.Schedule);
				if (row == null) Remember(rule, service.Schedule.Id, state, cycle);
				// Done since it was told, and already due again: a new cycle, which was not told yet.
				else if (row.Cycle != cycle) (row.StateId, row.Cycle) = (state, cycle);
				else if (row.StateId == NotificationReported.Due && overdue) row.StateId = state;
				else continue;
				found.Add((service, overdue));
			}
			await ForgetAsync(later, cancellationToken);
			if (found.Count == 0) return;

			var lines = found.OrderByDescending(f => f.Overdue).ThenBy(f => f.Service.Schedule.Number).Take(NoticeWriter.Lines)
				.Select(f => $"**S-{f.Service.Schedule.Number}** {NoticeWriter.Value(f.Service.Schedule.Task)} ({NoticeWriter.Value(f.Service.AssetCode)}): {(f.Overdue ? "overdue" : "due")}")
				.ToList();
			var anyOverdue = found.Any(f => f.Overdue);
			var title = found.Count > 1 ? $"{found.Count} services are due or overdue" : anyOverdue ? "A service is overdue" : "A service is due";
			await NoticeWriter.AddAsync(repository, rule, title,
				NoticeWriter.Body(lines, found.Count, "Open pending services", "/fleet-management/maintenance?tab=pending"),
				anyOverdue ? NoticeSeverity.Warning : NoticeSeverity.Info,
				await NoticeWriter.ChosenAsync(repository, rule.CompanyId, rule.EventId, cancellationToken), now, cancellationToken);
		}

		/// <summary>An asset whose device has reported, but not for 21 days. Phones and sold assets are left out. It is forgotten when it reports again.</summary>
		private async Task SilentAsync(NotificationRule rule, DateTime now, CancellationToken cancellationToken)
		{
			var companyId = rule.CompanyId;
			var assets = await (
				from a in repository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.StatusId != AssetStatus.Sold && a.GpsDeviceId != null).AsNoTracking()
				join g in repository.GetQueryable<GpsDevice>(g => g.CompanyId == companyId && g.ProviderId != GpsDeviceProvider.Mobile
					&& (g.StatusId == GpsDeviceStatus.Active || g.StatusId == GpsDeviceStatus.MobileLogOutInactive)).AsNoTracking() on a.GpsDeviceId equals (int?)g.Id
				join s in repository.GetQueryable<GpsDeviceStateData>().AsNoTracking() on g.Id equals s.GpsDeviceId
				where s.LastCommunicationDeviceDate != null || s.LastLocationDeviceDate != null
				select new { a.Id, a.AssetCode, s.LastCommunicationDeviceDate, s.LastLocationDeviceDate }).ToListAsync(cancellationToken);
			var reports = assets.Select(a => new
			{
				a.Id, a.AssetCode,
				Last = (a.LastCommunicationDeviceDate ?? DateTime.MinValue) > (a.LastLocationDeviceDate ?? DateTime.MinValue)
					? a.LastCommunicationDeviceDate!.Value
					: a.LastLocationDeviceDate!.Value,
			}).ToList();

			var cutoff = now - SilentAfter;
			var known = (await StatesAsync(rule, cancellationToken)).ToDictionary(s => s.SubjectId);
			var back = reports.Where(r => r.Last > cutoff && known.ContainsKey(r.Id)).Select(r => known[r.Id].Id).ToList();
			await ForgetAsync(back, cancellationToken);
			var found = reports.Where(r => r.Last <= cutoff && !known.ContainsKey(r.Id)).OrderBy(r => r.AssetCode, StringComparer.OrdinalIgnoreCase).ToList();
			if (found.Count == 0) return;
			foreach (var asset in found) Remember(rule, asset.Id, NotificationReported.Silent);

			var zone = await ZoneAsync(companyId, cancellationToken);
			var lines = found.Take(NoticeWriter.Lines)
				.Select(f => $"**{NoticeWriter.Value(f.AssetCode)}**: last report {Local(f.Last, zone).ToString("MMM d, yyyy", English)}").ToList();
			var title = found.Count == 1 ? "An asset is not reporting" : $"{found.Count} assets are not reporting";
			await NoticeWriter.AddAsync(repository, rule, title, NoticeWriter.Body(lines, found.Count, "Open fleet status", "/fleet-management/maintenance?tab=status"),
				NoticeSeverity.Warning, await NoticeWriter.ChosenAsync(repository, companyId, rule.EventId, cancellationToken), now, cancellationToken);
		}

		/// <summary>
		/// The crossings after the last one told. When the oldest is five minutes old, all go out as one notice. The new last id, or null while nothing goes out.
		/// The events of one company are stored under its geofence lock, so their ids become visible in order.
		/// </summary>
		private async Task<int?> GeofenceAsync(NotificationRule rule, DateTime now, CancellationToken cancellationToken)
		{
			var after = rule.LastGeofenceEventId;
			var events = repository.GetQueryable<FleetGeofenceEvent>(e => e.CompanyId == rule.CompanyId && e.Id > after).AsNoTracking();
			var oldest = await events.MinAsync(e => (DateTime?)e.CreationDate, cancellationToken);
			if (oldest == null || oldest > now - GeofenceWindow) return null;
			var last = await events.MaxAsync(e => e.Id, cancellationToken);
			var taken = events.Where(e => e.Id <= last);
			var total = await taken.CountAsync(cancellationToken);
			var first = await taken.OrderBy(e => e.Id).Take(NoticeWriter.Lines).ToListAsync(cancellationToken);

			var zone = await ZoneAsync(rule.CompanyId, cancellationToken);
			var lines = first.Select(e => $"**{NoticeWriter.Value(e.AssetCode)}** {(e.DirectionId == FleetGeofenceDirection.Enter ? "entered" : "left")} "
				+ $"{NoticeWriter.Value(e.GeofenceName)}, {Local(e.EventDate, zone).ToString("MMM d, h:mm tt", English)}").ToList();
			var title = total == 1 ? "A geofence was crossed" : $"{total} geofence crossings";
			await NoticeWriter.AddAsync(repository, rule, title, NoticeWriter.Body(lines, total, "Open geofences", "/fleet-management/geofences"), NoticeSeverity.Info,
				await NoticeWriter.ChosenAsync(repository, rule.CompanyId, rule.EventId, cancellationToken), now, cancellationToken);
			return last;
		}

		private async Task<TimeZoneInfo> ZoneAsync(int companyId, CancellationToken cancellationToken) =>
			AuditLogRules.ZoneOf(await companySettings.GetTimeZoneIdAsync(companyId, cancellationToken));

		private static DateTime Local(DateTime utc, TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);
	}
}
