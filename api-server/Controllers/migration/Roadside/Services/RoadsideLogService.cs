using System.Globalization;
using System.Text;
using api_server.AuditLogs;
using api_server.CompanySettings;
using api_server.Inventory;
using db_model.Assets;
using db_model.Roadside;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Roadside
{
	public interface IRoadsideLogService
	{
		Task<RoadsideLogDto> ListAsync(int companyId, int userId, RoadsideLogQuery query, CancellationToken cancellationToken);
		/// <summary>Every matching event in the list's order, as CSV with a byte order mark.</summary>
		Task<byte[]> ExportAsync(int companyId, int userId, RoadsideLogFilter filter, CancellationToken cancellationToken);
	}

	public sealed class RoadsideLogService(IRepository repository, ICompanySettingsService settings, api_server.OrgAccess.IOrgAccessService access) : IRoadsideLogService
	{
		private static readonly string[] StatusNames = ["Active", "Acknowledged", "Dispatched", "Resolved", "Cancelled"];

		private async Task<TimeZoneInfo> ZoneAsync(int companyId, CancellationToken cancellationToken) =>
			AuditLogRules.ZoneOf(await settings.GetTimeZoneIdAsync(companyId, cancellationToken));

		/// <summary>The events of the company that match the search and the days, whatever their status.</summary>
		private IQueryable<RoadsideEvent> Matching(api_server.OrgAccess.OrgReach reach, RoadsideLogFilter filter, TimeZoneInfo zone)
		{
			var companyId = reach.CompanyId;
			var events = access.Records(reach, repository.GetQueryable<RoadsideEvent>(e => e.CompanyId == companyId), e => (int?)e.CompanyAssetId, ownerId: e => e.DriverUserId).AsNoTracking().Started(filter.From, filter.To, zone);
			var search = filter.Search?.Trim();
			if (string.IsNullOrEmpty(search)) return events;

			var like = $"%{search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
			var digits = search.StartsWith("RS-", StringComparison.OrdinalIgnoreCase) ? search[3..] : search;
			int? number = int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
			var types = RoadsideType.Names.Select((name, i) => (name, id: (short)(i + 1))).Where(t => t.name.Contains(search, StringComparison.OrdinalIgnoreCase))
				.Select(t => t.id).ToList();
			// The asset code has a nondeterministic collation, which ILIKE does not take.
			var assets = repository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && EF.Functions.ILike(EF.Functions.Collate(a.AssetCode, "default"), like, "\\"))
				.Select(a => a.Id);
			// The name as it is shown: the display name, else first and last name.
			var drivers = repository.GetQueryable<User>(u => EF.Functions.ILike(
					u.DisplayName != null && u.DisplayName.Trim() != "" ? u.DisplayName : (u.FirstName ?? "") + " " + (u.LastName ?? ""), like, "\\"))
				.Select(u => u.Id);

			return events.Where(e => e.Number == number || types.Contains(e.TypeId) || assets.Contains(e.CompanyAssetId)
				|| (e.DriverUserId != null && drivers.Contains(e.DriverUserId.Value))
				|| EF.Functions.ILike(e.Location, like, "\\") || (e.Provider != null && EF.Functions.ILike(e.Provider, like, "\\")));
		}

		private static IQueryable<RoadsideEvent> Tab(IQueryable<RoadsideEvent> events, short? status) =>
			status is { } wanted ? events.Where(e => e.StatusId == wanted) : events.Counted();

		/// <summary>Events without the sorted value come last in both directions; the Id decides ties.</summary>
		private static IQueryable<RoadsideEvent> Ordered(IQueryable<RoadsideEvent> events, RoadsideLogFilter filter)
		{
			var down = filter.Descending ?? true;
			var ordered = filter.Sort switch
			{
				"response" => down ? events.OrderBy(e => e.AcknowledgedDate == null).ThenByDescending(e => e.AcknowledgedDate - e.CreationDate)
					: events.OrderBy(e => e.AcknowledgedDate == null).ThenBy(e => e.AcknowledgedDate - e.CreationDate),
				"downtime" => down ? events.OrderBy(e => e.DowntimeMinutes == null).ThenByDescending(e => e.DowntimeMinutes)
					: events.OrderBy(e => e.DowntimeMinutes == null).ThenBy(e => e.DowntimeMinutes),
				"cost" => down ? events.OrderBy(e => e.Cost == null).ThenByDescending(e => e.Cost) : events.OrderBy(e => e.Cost == null).ThenBy(e => e.Cost),
				_ => down ? events.OrderByDescending(e => e.CreationDate) : events.OrderBy(e => e.CreationDate),
			};
			return down ? ordered.ThenByDescending(e => e.Id) : ordered.ThenBy(e => e.Id);
		}

		private static int? Response(RoadsideEvent e) =>
			e.AcknowledgedDate is { } at ? (int)Math.Round((at - e.CreationDate).TotalMinutes, MidpointRounding.AwayFromZero) : null;

		public async Task<RoadsideLogDto> ListAsync(int companyId, int userId, RoadsideLogQuery query, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var matching = Matching(reach, query, await ZoneAsync(companyId, cancellationToken));
			var counts = (await matching.GroupBy(e => e.StatusId).Select(g => new { Status = g.Key, Count = g.Count() }).ToListAsync(cancellationToken))
				.ToDictionary(c => c.Status, c => c.Count);
			var rows = await Ordered(Tab(matching, query.Status), query).Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(cancellationToken);
			var names = await RoadsideNames.LoadAsync(repository, companyId, rows, cancellationToken);
			var all = counts.Where(c => c.Key != RoadsideStatus.Cancelled).Sum(c => c.Value);
			return new RoadsideLogDto
			{
				Rows = rows.Select(e => new RoadsideLogRowDto
				{
					Id = e.Id, Number = e.Number, AssetCode = names.Asset(e.CompanyAssetId)?.Code ?? "", DriverName = names.User(e.DriverUserId), TypeId = e.TypeId,
					Location = e.Location, WarningLights = e.WarningLights, ObjectInRoad = e.ObjectInRoad, LaneBlocked = e.LaneBlocked, CreationDate = e.CreationDate,
					ResponseMinutes = Response(e), DowntimeMinutes = e.DowntimeMinutes, Cost = e.Cost, StatusId = e.StatusId,
				}).ToList(),
				Total = query.Status is { } tab ? counts.GetValueOrDefault(tab) : all,
				All = all,
				Active = counts.GetValueOrDefault(RoadsideStatus.Active),
				Acknowledged = counts.GetValueOrDefault(RoadsideStatus.Acknowledged),
				Dispatched = counts.GetValueOrDefault(RoadsideStatus.Dispatched),
				Resolved = counts.GetValueOrDefault(RoadsideStatus.Resolved),
				Cancelled = counts.GetValueOrDefault(RoadsideStatus.Cancelled),
			};
		}

		public async Task<byte[]> ExportAsync(int companyId, int userId, RoadsideLogFilter filter, CancellationToken cancellationToken)
		{
			var zone = await ZoneAsync(companyId, cancellationToken);
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var events = await Ordered(Tab(Matching(reach, filter, zone), filter.Status), filter).ToListAsync(cancellationToken);
			var names = await RoadsideNames.LoadAsync(repository, companyId, events, cancellationToken);
			var csv = new StringBuilder("Event,Asset,Driver,Type,Location,Mile marker,Customer / job,Scene,Started,Response (minutes),Downtime (minutes),Cost,Status,Provider,Outcome,Cancel reason\r\n");
			foreach (var e in events)
			{
				var scene = string.Join("; ", new[] { e.WarningLights ? "Warning lights on" : null, e.ObjectInRoad ? "Object in road" : null, e.LaneBlocked ? "Lane blocked" : null }.OfType<string>());
				csv.AppendJoin(',', new[]
				{
					$"RS-{e.Number}", names.Asset(e.CompanyAssetId)?.Code, names.User(e.DriverUserId), RoadsideType.Names[e.TypeId - 1], e.Location, e.MileMarker, e.CustomerJob, scene,
					TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(e.CreationDate, DateTimeKind.Utc), zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
					Response(e)?.ToString(CultureInfo.InvariantCulture), e.DowntimeMinutes?.ToString(CultureInfo.InvariantCulture), e.Cost?.ToString("0.00", CultureInfo.InvariantCulture),
					StatusNames[e.StatusId - 1], e.Provider, e.Outcome, e.CancelReason,
				}.Select(StockService.CsvField)).Append("\r\n");
			}
			// With the byte order mark, so that a spreadsheet reads it as UTF-8.
			return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
		}
	}
}
