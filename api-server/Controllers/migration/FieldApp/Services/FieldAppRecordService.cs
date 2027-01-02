using System.Globalization;
using System.Text;
using api_server.AuditLogs;
using api_server.CompanySettings;
using api_server.Inventory;
using db_model.FieldApp;
using db_model.Gps;
using db_model.Messages;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FieldApp
{
	public enum FieldAppAcknowledgeOutcome { Done, AlertNotFound, AlertEnded }

	public interface IFieldAppRecordService
	{
		Task<List<FieldAppAlertDto>> OpenAlertsAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<(FieldAppAcknowledgeOutcome Outcome, FieldAppAlertDto? Alert)> AcknowledgeAsync(int companyId, int userId, int alertId, CancellationToken cancellationToken);
		Task<FieldAppRecordPageDto> ListAsync(int companyId, int userId, FieldAppRecordQuery query, int page, CancellationToken cancellationToken);
		Task<byte[]> ExportAsync(int companyId, int userId, FieldAppRecordQuery query, CancellationToken cancellationToken);
		Task<FieldAppFiguresDto> FiguresAsync(int companyId, int userId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// What the field app has sent: the emergency alerts of the company and the updates the caller may see, under the app's rule. Only the
	/// acknowledgement is written.
	/// </summary>
	public sealed class FieldAppRecordService(IRepository repository, ICompanySettingsService settings, api_server.OrgAccess.IOrgAccessService access, TimeProvider time) : IFieldAppRecordService
	{
		private const int PageSize = 25;
		private const int AlertKey = 1, UpdateKey = 2;
		private const string Open = "Open", Ended = "Ended";

		/// <summary>What the two sources are united on; the rest of a row is read for the answer only.</summary>
		private sealed class Key
		{
			public int Type { get; set; }
			public int Id { get; set; }
			public DateTime Date { get; set; }
		}

		private IQueryable<UserEmergencyAlert> Alerts(api_server.OrgAccess.OrgReach reach) =>
			access.People(reach, repository.GetQueryable<UserEmergencyAlert>(a => a.CompanyId == reach.CompanyId && a.StatusId != UserEmergencyAlertStatus.JustCreated), a => (int?)a.UserId).AsNoTracking();

		/// <summary>The app's visibility: to everybody, or sent by or to the caller. Another person's private message is never here.</summary>
		private IQueryable<UserMessage> Updates(api_server.OrgAccess.OrgReach reach)
		{
			var companyId = reach.CompanyId;
			var userId = reach.UserId;
			var rows = repository.GetQueryable<UserMessage>(m => m.CompanyId == companyId && m.CategoryId == UserMessageCategory.MissionMessage && m.StatusId == UserMessageStatus.Active
				&& (m.ToUserId == null || m.ToUserId == userId || m.UserId == userId)).AsNoTracking();
			if (reach.IsAll) return rows;
			// A limited person reads the updates of the people of their level, and what was sent by or to them.
			var persons = access.PersonIds(reach);
			return rows.Where(m => m.UserId == userId || m.ToUserId == userId || persons.Contains(m.UserId));
		}

		/// <summary>The alerts the Open alerts figure counts; the records list filters by the same condition.</summary>
		private static IQueryable<UserEmergencyAlert> Active(IQueryable<UserEmergencyAlert> alerts) => alerts.Where(a => a.StatusId == UserEmergencyAlertStatus.Active);

		private async Task<TimeZoneInfo> ZoneAsync(int companyId, CancellationToken cancellationToken) =>
			AuditLogRules.ZoneOf(await settings.GetTimeZoneIdAsync(companyId, cancellationToken));

		private DateOnly TodayIn(TimeZoneInfo zone) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).DateTime);

		/// <summary>The records that pass the filters, of one source or both, as one query.</summary>
		private IQueryable<Key> Keys(api_server.OrgAccess.OrgReach reach, string? type, string? q, DateTime? from, DateTime? until, bool activeOnly)
		{
			var sources = new List<IQueryable<Key>>();
			IQueryable<int>? people = null;
			string? like = null;
			if (!string.IsNullOrWhiteSpace(q))
			{
				like = "%" + q.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
				people = repository.GetQueryable<User>(u => EF.Functions.ILike(EF.Functions.Collate(u.DisplayName!, "default"), like, "\\")
					|| EF.Functions.ILike(EF.Functions.Collate(u.FirstName + " " + u.LastName, "default"), like, "\\")).Select(u => u.Id);
			}
			if (type != FieldAppRecordType.Update)
			{
				var rows = Alerts(reach);
				if (activeOnly) rows = Active(rows);
				if (from is { } start) rows = rows.Where(a => a.CreatedDate >= start);
				if (until is { } end) rows = rows.Where(a => a.CreatedDate < end);
				if (people != null) rows = rows.Where(a => people.Contains(a.UserId));
				sources.Add(rows.Select(a => new Key { Type = AlertKey, Id = a.Id, Date = a.CreatedDate }));
			}
			// Only an alert can be active, so that filter leaves no updates.
			if (type != FieldAppRecordType.Alert && !activeOnly)
			{
				var rows = Updates(reach);
				if (from is { } start) rows = rows.Where(m => m.Date >= start);
				if (until is { } end) rows = rows.Where(m => m.Date < end);
				if (people != null) rows = rows.Where(m => people.Contains(m.UserId) || EF.Functions.ILike(EF.Functions.Collate(m.Message, "default"), like!, "\\"));
				sources.Add(rows.Select(m => new Key { Type = UpdateKey, Id = m.Id, Date = m.Date }));
			}
			if (sources.Count == 0) return Alerts(reach).Where(a => false).Select(a => new Key { Type = AlertKey, Id = a.Id, Date = a.CreatedDate });
			return sources.Count == 1 ? sources[0] : sources[0].Concat(sources[1]);
		}

		private IQueryable<Key> Filtered(api_server.OrgAccess.OrgReach reach, FieldAppRecordQuery query, TimeZoneInfo zone)
		{
			DateTime? from = query.From is { } first ? AuditLogRules.StartOfDayUtc(first, zone) : null;
			// Both days are included.
			DateTime? until = query.To is { } last && last < DateOnly.MaxValue ? AuditLogRules.StartOfDayUtc(last.AddDays(1), zone) : null;
			return Keys(reach, query.Type, query.Q, from, until, query.Status == FieldAppRecordQuery.ActiveStatus);
		}

		private static IQueryable<Key> Newest(IQueryable<Key> keys) => keys.OrderByDescending(k => k.Date).ThenBy(k => k.Type).ThenBy(k => k.Id);

		private async Task<Dictionary<int, string>> NamesAsync(IEnumerable<int> ids, CancellationToken cancellationToken)
		{
			var wanted = ids.Distinct().ToList();
			return wanted.Count == 0 ? [] : await repository.GetQueryable<User>(u => wanted.Contains(u.Id)).AsNoTracking()
				.ToDictionaryAsync(u => u.Id, u => u.DisplayName ?? (u.FirstName + " " + u.LastName), cancellationToken);
		}

		/// <summary>The people and phones among these whose location is hidden now.</summary>
		private async Task<(HashSet<int> People, HashSet<int> Devices)> HiddenAsync(List<int> people, List<int> devices, CancellationToken cancellationToken)
		{
			var users = people.Count == 0 ? [] : await repository.GetQueryable<UserLocationPrivacy>(p => p.PrivacyMode == 1 && people.Contains(p.UserId))
				.AsNoTracking().Select(p => p.UserId).ToHashSetAsync(cancellationToken);
			var phones = devices.Count == 0 ? [] : await repository.GetQueryable<GpsDeviceLocationPrivacy>(p => p.PrivacyMode == 1 && devices.Contains(p.GpsDeviceId))
				.AsNoTracking().Select(p => p.GpsDeviceId).ToHashSetAsync(cancellationToken);
			return (users, phones);
		}

		/// <summary>The details of the records, one query per source, in the order of the keys.</summary>
		private async Task<List<FieldAppRecordDto>> RowsAsync(api_server.OrgAccess.OrgReach reach, List<Key> keys, CancellationToken cancellationToken)
		{
			var alertIds = keys.Where(k => k.Type == AlertKey).Select(k => k.Id).ToList();
			var updateIds = keys.Where(k => k.Type == UpdateKey).Select(k => k.Id).ToList();
			var alerts = alertIds.Count == 0 ? [] : await Alerts(reach).Where(a => alertIds.Contains(a.Id)).ToListAsync(cancellationToken);
			var updates = updateIds.Count == 0 ? [] : await Updates(reach).Where(m => updateIds.Contains(m.Id)).ToListAsync(cancellationToken);
			var acknowledged = alertIds.Count == 0 ? [] : await repository.GetQueryable<FieldAlertAcknowledgement>(a => alertIds.Contains(a.UserEmergencyAlertId))
				.AsNoTracking().ToDictionaryAsync(a => a.UserEmergencyAlertId, cancellationToken);
			var names = await NamesAsync(alerts.Select(a => a.UserId).Concat(acknowledged.Values.Select(a => a.UserId)).Concat(updates.Select(m => m.UserId))
				.Concat(updates.Select(m => m.ToUserId).OfType<int>()), cancellationToken);
			var ended = alerts.Where(a => a.StatusId != UserEmergencyAlertStatus.Active).ToList();
			var (hiddenPeople, hiddenDevices) = await HiddenAsync(ended.Select(a => a.UserId).Distinct().ToList(), ended.Select(a => a.GpsDeviceId).OfType<int>().Distinct().ToList(), cancellationToken);

			var rows = new Dictionary<(int, int), FieldAppRecordDto>();
			foreach (var a in alerts)
			{
				var open = a.StatusId == UserEmergencyAlertStatus.Active;
				// The place was sent with the call for help: shown while the alert is open, left out afterwards while the person is hidden.
				var place = open || !(hiddenPeople.Contains(a.UserId) || (a.GpsDeviceId is int phone && hiddenDevices.Contains(phone))) ? a.Location : null;
				var ack = acknowledged.GetValueOrDefault(a.Id);
				rows[(AlertKey, a.Id)] = new FieldAppRecordDto
				{
					Type = FieldAppRecordType.Alert, Id = a.Id, Date = a.CreatedDate, PersonName = names.GetValueOrDefault(a.UserId) ?? "",
					Latitude = place?.Y, Longitude = place?.X, Status = open ? Open : Ended, EndedDate = open ? null : a.CompletedDate,
					AcknowledgedByName = ack == null ? null : names.GetValueOrDefault(ack.UserId), AcknowledgedAt = ack?.Date,
				};
			}
			foreach (var m in updates)
			{
				rows[(UpdateKey, m.Id)] = new FieldAppRecordDto
				{
					Type = FieldAppRecordType.Update, Id = m.Id, Date = m.Date, PersonName = names.GetValueOrDefault(m.UserId) ?? "", Text = m.Message,
					RecipientName = m.ToUserId is int to ? names.GetValueOrDefault(to) : null,
				};
			}
			return keys.Select(k => rows.GetValueOrDefault((k.Type, k.Id))).OfType<FieldAppRecordDto>().ToList();
		}

		public async Task<FieldAppRecordPageDto> ListAsync(int companyId, int userId, FieldAppRecordQuery query, int page, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var keys = Filtered(reach, query, await ZoneAsync(companyId, cancellationToken));
			var matching = await keys.CountAsync(cancellationToken);
			var shown = await Newest(keys).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
			var all = await Alerts(reach).CountAsync(cancellationToken) + await Updates(reach).CountAsync(cancellationToken);
			return new FieldAppRecordPageDto
			{
				Items = await RowsAsync(reach, shown, cancellationToken), TotalMatching = matching, All = all, Page = page, PageSize = PageSize,
			};
		}

		public async Task<byte[]> ExportAsync(int companyId, int userId, FieldAppRecordQuery query, CancellationToken cancellationToken)
		{
			var zone = await ZoneAsync(companyId, cancellationToken);
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var keys = await Newest(Filtered(reach, query, zone)).ToListAsync(cancellationToken);
			string When(DateTime? date) => date is { } value
				? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(value, DateTimeKind.Utc), zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
				: "";
			// A number is not user text: a southern or western place keeps its minus sign.
			static string Degrees(double? value) => value?.ToString("0.000000", CultureInfo.InvariantCulture) ?? "";

			var csv = new StringBuilder("Time,Type,Person,Text,To,Latitude,Longitude,Status,Ended,Acknowledged by,Acknowledged at\r\n");
			foreach (var chunk in keys.Chunk(1000))
			{
				foreach (var r in await RowsAsync(reach, [.. chunk], cancellationToken))
				{
					csv.AppendJoin(',', StockService.CsvField(When(r.Date)), r.Type == FieldAppRecordType.Alert ? "Alert" : "Update", StockService.CsvField(r.PersonName),
						StockService.CsvField(r.Text), StockService.CsvField(r.RecipientName), Degrees(r.Latitude), Degrees(r.Longitude), r.Status ?? "",
						StockService.CsvField(When(r.EndedDate)), StockService.CsvField(r.AcknowledgedByName), StockService.CsvField(When(r.AcknowledgedAt))).Append("\r\n");
				}
			}
			// With the byte order mark, so that a spreadsheet reads it as UTF-8.
			return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
		}

		public async Task<List<FieldAppAlertDto>> OpenAlertsAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var alerts = await Alerts(reach).Where(a => a.StatusId == UserEmergencyAlertStatus.Active).OrderByDescending(a => a.CreatedDate).ThenByDescending(a => a.Id)
				.ToListAsync(cancellationToken);
			return await AlertDtosAsync(alerts, cancellationToken);
		}

		private async Task<List<FieldAppAlertDto>> AlertDtosAsync(List<UserEmergencyAlert> alerts, CancellationToken cancellationToken)
		{
			var ids = alerts.Select(a => a.Id).ToList();
			var acknowledged = ids.Count == 0 ? [] : await repository.GetQueryable<FieldAlertAcknowledgement>(a => ids.Contains(a.UserEmergencyAlertId))
				.AsNoTracking().ToDictionaryAsync(a => a.UserEmergencyAlertId, cancellationToken);
			var names = await NamesAsync(alerts.Select(a => a.UserId).Concat(acknowledged.Values.Select(a => a.UserId)), cancellationToken);
			return alerts.Select(a =>
			{
				var ack = acknowledged.GetValueOrDefault(a.Id);
				return new FieldAppAlertDto
				{
					Id = a.Id, PersonName = names.GetValueOrDefault(a.UserId) ?? "", CreatedDate = a.CreatedDate, Latitude = a.Location?.Y, Longitude = a.Location?.X,
					AcknowledgedByName = ack == null ? null : names.GetValueOrDefault(ack.UserId), AcknowledgedAt = ack?.Date,
					GpsDeviceId = a.GpsDeviceId,
				};
			}).ToList();
		}

		public async Task<(FieldAppAcknowledgeOutcome Outcome, FieldAppAlertDto? Alert)> AcknowledgeAsync(int companyId, int userId, int alertId, CancellationToken cancellationToken)
		{
			var outcome = await StockTransactions.RunAsync<FieldAppAcknowledgeOutcome>(repository, async () =>
			{
				// The alert row is locked until the end, so that of two people at once the second finds the first one's acknowledgement. It is not written.
				var locked = await repository.DbContext.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM user_emergency_alert WHERE "Id" = {alertId} AND "CompanyId" = {companyId} FOR UPDATE
					""").ToListAsync(cancellationToken);
				var reach = await access.ReachAsync(companyId, userId, cancellationToken);
				var alert = locked.Count == 0 ? null : await Alerts(reach).SingleOrDefaultAsync(a => a.Id == alertId, cancellationToken);
				if (alert == null) return (FieldAppAcknowledgeOutcome.AlertNotFound, false);
				if (alert.StatusId != UserEmergencyAlertStatus.Active) return (FieldAppAcknowledgeOutcome.AlertEnded, false);
				if (await repository.GetQueryable<FieldAlertAcknowledgement>(a => a.UserEmergencyAlertId == alertId).AnyAsync(cancellationToken))
					return (FieldAppAcknowledgeOutcome.Done, false);
				repository.Create(new FieldAlertAcknowledgement { UserEmergencyAlertId = alertId, UserId = userId, Date = time.GetUtcNow().UtcDateTime });
				await repository.SaveAsync(cancellationToken);
				return (FieldAppAcknowledgeOutcome.Done, true);
			}, cancellationToken);
			if (outcome != FieldAppAcknowledgeOutcome.Done) return (outcome, null);
			var row = await Alerts(await access.ReachAsync(companyId, userId, cancellationToken)).Where(a => a.Id == alertId).ToListAsync(cancellationToken);
			return (outcome, (await AlertDtosAsync(row, cancellationToken)).FirstOrDefault());
		}

		public async Task<FieldAppFiguresDto> FiguresAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var active = Active(Alerts(reach));
			var acknowledged = repository.GetQueryable<FieldAlertAcknowledgement>().AsNoTracking();
			var zone = await ZoneAsync(companyId, cancellationToken);
			var today = new FieldAppRecordQuery(null, null, TodayIn(zone), TodayIn(zone));
			return new FieldAppFiguresDto
			{
				OpenAlerts = await active.CountAsync(cancellationToken),
				NotAcknowledged = await active.CountAsync(a => !acknowledged.Any(k => k.UserEmergencyAlertId == a.Id), cancellationToken),
				RecordsToday = await Filtered(reach, today, zone).CountAsync(cancellationToken),
			};
		}
	}
}
