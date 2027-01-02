using System.Globalization;
using System.Text;
using api_server.AuditLogs;
using api_server.CompanySettings;
using api_server.FleetManagement;
using api_server.Inventory;
using api_server.Jobs;
using api_server.Training;
using db_model.Assets;
using db_model.Rideshare;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Rideshare
{
	public interface IRideshareReads
	{
		Task<RideshareFiguresDto> FiguresAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<RideshareDashboardDto> DashboardAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<RideshareBoardDto> BoardAsync(int companyId, int userId, DateOnly? from, bool showExcluded, CancellationToken cancellationToken);
		Task<RideshareReservationPageDto> ListAsync(int companyId, int userId, RideshareReservationQuery query, CancellationToken cancellationToken);
		/// <summary>The assets that are not sold, or one of them.</summary>
		Task<RideshareAssetListDto> AssetsAsync(int companyId, int userId, int? assetId, CancellationToken cancellationToken);
		Task<RideshareOptionsDto> OptionsAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<RideshareReportsDto> ReportsAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<byte[]> ExportAsync(int companyId, int userId, CancellationToken cancellationToken);
	}

	public sealed class RideshareReads(IRepository repository, ICompanySettingsService settings, api_server.OrgAccess.IOrgAccessService access, TimeProvider time) : IRideshareReads
	{
		private const int PageSize = 25;
		private const int BoardDays = 14;
		private const int ReportRows = 50;
		private const int UtilizationDays = 30;
		/// <summary>The hours of a day that count as the full day of sharing.</summary>
		private const int DayHours = 10;

		/// <summary>The Reserved (7 days) and Overdue figures; the list's filters 6 and 7 are the same conditions.</summary>
		private static IQueryable<RideshareReservation> ReservedWeek(IQueryable<RideshareReservation> rows, DateTime now)
		{
			var week = now.AddDays(7);
			return rows.Where(r => r.StatusId == RideshareStatus.Reserved && r.StartDate < week && r.EndDate > now);
		}

		private static IQueryable<RideshareReservation> Overdue(IQueryable<RideshareReservation> rows, DateTime now) =>
			rows.Where(r => r.StatusId == RideshareStatus.CheckedOut && r.EndDate < now);

		private DateTime Now() => time.GetUtcNow().UtcDateTime;
		/// <summary>The reservations of the vehicles the caller sees, and always those the caller drives.</summary>
		private IQueryable<RideshareReservation> Reservations(api_server.OrgAccess.OrgReach reach) =>
			access.Records(reach, RideshareCommon.Reservations(repository, reach.CompanyId), r => (int?)r.CompanyAssetId, ownerId: r => (int?)r.DriverUserId);
		private IQueryable<CompanyAsset> Assets(api_server.OrgAccess.OrgReach reach) => access.Vehicles(reach, RideshareCommon.Assets(repository, reach.CompanyId));
		private IQueryable<RideshareAsset> Shared(int companyId) => repository.GetQueryable<RideshareAsset>(a => a.CompanyId == companyId).AsNoTracking();

		private IQueryable<RideshareIssue> Issues(api_server.OrgAccess.OrgReach reach)
		{
			var reservations = Reservations(reach);
			return repository.GetQueryable<RideshareIssue>(i => reservations.Any(r => r.Id == i.ReservationId)).AsNoTracking();
		}

		public async Task<RideshareFiguresDto> FiguresAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var now = Now();
			var assets = Assets(reach).Where(a => a.StatusId != AssetStatus.Sold);
			var shared = await Shared(companyId).Where(s => s.ModeId != RideshareMode.Exclude && assets.Any(a => a.Id == s.CompanyAssetId))
				.Select(s => new { s.CompanyAssetId, s.ModeId }).ToListAsync(cancellationToken);
			var down = await RideshareCommon.OutOfServiceAsync(repository, companyId, cancellationToken);
			return new RideshareFiguresDto
			{
				OutNow = await Reservations(reach).CountAsync(r => r.StatusId == RideshareStatus.CheckedOut, cancellationToken),
				Overdue = await Overdue(Reservations(reach), now).CountAsync(cancellationToken),
				ReservedWeek = await ReservedWeek(Reservations(reach), now).CountAsync(cancellationToken),
				SharedAssets = shared.Count(s => s.ModeId == RideshareMode.Include),
				OutOfService = shared.Count(s => s.ModeId == RideshareMode.OutOfService || down.Contains(s.CompanyAssetId)),
				TimeZoneId = await settings.GetTimeZoneIdAsync(companyId, cancellationToken),
			};
		}

		public async Task<RideshareDashboardDto> DashboardAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var now = Now();
			var soon = now.AddDays(2);
			var pickups = await Reservations(reach).Where(r => r.StatusId == RideshareStatus.Reserved && r.StartDate < soon && r.EndDate > now)
				.OrderBy(r => r.StartDate).ThenBy(r => r.Id).ToListAsync(cancellationToken);
			var taken = await Reservations(reach).Where(r => r.StatusId == RideshareStatus.CheckedOut).OrderBy(r => r.EndDate).ThenBy(r => r.Id).ToListAsync(cancellationToken);
			var issues = await Issues(reach).OrderByDescending(i => i.Date).ThenByDescending(i => i.Id).Take(5).ToListAsync(cancellationToken);
			return new RideshareDashboardDto
			{
				Pickups = await RideshareCommon.RowsAsync(repository, companyId, pickups, now, cancellationToken),
				Out = await RideshareCommon.RowsAsync(repository, companyId, taken, now, cancellationToken),
				Issues = await RideshareCommon.IssuesAsync(repository, companyId, issues, now, cancellationToken),
				TimeZoneId = await settings.GetTimeZoneIdAsync(companyId, cancellationToken),
			};
		}

		public async Task<RideshareBoardDto> BoardAsync(int companyId, int userId, DateOnly? from, bool showExcluded, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var now = Now();
			var zoneId = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var zone = AuditLogRules.ZoneOf(zoneId);
			var today = RideshareCommon.Today(now, zone);
			var first = from is { Year: >= 2000 and <= 2200 } chosen ? chosen : today.AddDays(-3);
			var days = Enumerable.Range(0, BoardDays).Select(i => first.AddDays(i)).ToList();
			var start = AuditLogRules.StartOfDayUtc(first, zone);
			var end = AuditLogRules.StartOfDayUtc(first.AddDays(BoardDays), zone);

			// A returned one ends with its return, one that is out runs at least to now.
			var rows = await Reservations(reach).Where(r => r.BusyFrom < end
					&& ((r.StatusId == RideshareStatus.Reserved && r.EndDate > start)
						|| (r.StatusId == RideshareStatus.CheckedOut && (r.EndDate > start || now > start))
						|| (r.StatusId == RideshareStatus.Returned && r.ReturnedDate > start)))
				.OrderBy(r => r.BusyFrom).ThenBy(r => r.Id).ToListAsync(cancellationToken);

			var settingsOf = await Shared(companyId).ToDictionaryAsync(s => s.CompanyAssetId, cancellationToken);
			var down = await RideshareCommon.OutOfServiceAsync(repository, companyId, cancellationToken);
			var used = rows.Select(r => r.CompanyAssetId).ToHashSet();
			var listed = RideshareCommon.Assets(repository, companyId);
			if (!reach.IsAll)
			{
				var seen = access.VehicleIds(reach);
				var own = used.ToList();
				listed = listed.Where(a => seen.Contains(a.Id) || own.Contains(a.Id));
			}
			var assets = await listed.OrderBy(a => a.AssetCode).ThenBy(a => a.Id)
				.Select(a => new { a.Id, a.AssetCode, a.Year, a.Make, a.Model, a.StatusId }).ToListAsync(cancellationToken);

			return new RideshareBoardDto
			{
				From = Date(first), Today = Date(today), TimeZoneId = zoneId, End = end, Now = now,
				Days = days.Select(d => new RideshareBoardDayDto { Date = Date(d), Start = AuditLogRules.StartOfDayUtc(d, zone) }).ToList(),
				Reservations = await RideshareCommon.RowsAsync(repository, companyId, rows, now, cancellationToken),
				Assets = assets
					.Where(a => used.Contains(a.Id) || (a.StatusId != AssetStatus.Sold
						&& (showExcluded || (settingsOf.TryGetValue(a.Id, out var s) && s.ModeId != RideshareMode.Exclude))))
					.Select(a => new RideshareBoardAssetDto
					{
						Id = a.Id, Code = a.AssetCode, Name = RideshareCommon.AssetName(a.Year, a.Make, a.Model),
						ModeId = settingsOf.GetValueOrDefault(a.Id)?.ModeId ?? RideshareMode.Exclude, ParkingSpace = settingsOf.GetValueOrDefault(a.Id)?.ParkingSpace,
						IsOutOfService = down.Contains(a.Id),
					}).ToList(),
			};
		}

		private static string Date(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

		public async Task<RideshareReservationPageDto> ListAsync(int companyId, int userId, RideshareReservationQuery query, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var all = Reservations(reach);
			all = query.Filter switch
			{
				1 => all.Where(r => r.StatusId == RideshareStatus.Reserved),
				2 => all.Where(r => r.StatusId == RideshareStatus.CheckedOut),
				3 => all.Where(r => r.StatusId == RideshareStatus.Returned && !r.IsLate),
				4 => all.Where(r => r.StatusId == RideshareStatus.Returned && r.IsLate),
				5 => all.Where(r => r.StatusId == RideshareStatus.Canceled),
				6 => ReservedWeek(all, Now()),
				7 => Overdue(all, Now()),
				_ => all,
			};
			var total = await all.CountAsync(cancellationToken);
			// A page past the end is empty; the client moves to the last one.
			var skip = (long)(query.Page - 1) * PageSize;
			var rows = skip >= total ? [] : await all.OrderByDescending(r => r.StartDate).ThenByDescending(r => r.Id).Skip((int)skip).Take(PageSize).ToListAsync(cancellationToken);
			return new RideshareReservationPageDto
			{
				Total = total, Page = query.Page, PageSize = PageSize, TimeZoneId = await settings.GetTimeZoneIdAsync(companyId, cancellationToken),
				Items = await RideshareCommon.RowsAsync(repository, companyId, rows, Now(), cancellationToken),
			};
		}

		public async Task<RideshareAssetListDto> AssetsAsync(int companyId, int userId, int? assetId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var now = Now();
			var assets = Assets(reach).Where(a => a.StatusId != AssetStatus.Sold);
			var reservations = Reservations(reach);
			var shared = Shared(companyId);
			if (assetId is { } one)
			{
				assets = assets.Where(a => a.Id == one);
				reservations = reservations.Where(r => r.CompanyAssetId == one);
				shared = shared.Where(s => s.CompanyAssetId == one);
			}
			var list = await assets.OrderBy(a => a.AssetCode).ThenBy(a => a.Id).Select(a => new { a.Id, a.AssetCode, a.Year, a.Make, a.Model }).ToListAsync(cancellationToken);
			var settingsOf = await shared.ToDictionaryAsync(s => s.CompanyAssetId, cancellationToken);
			var counts = await reservations.GroupBy(r => r.CompanyAssetId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
			var open = await reservations.Where(r => r.StatusId == RideshareStatus.CheckedOut || (r.StatusId == RideshareStatus.Reserved && r.EndDate > now))
				.OrderBy(r => r.StartDate).Select(r => new { r.CompanyAssetId, r.StatusId, r.StartDate, r.DriverUserId }).ToListAsync(cancellationToken);
			var out_ = open.Where(r => r.StatusId == RideshareStatus.CheckedOut).Select(r => r.CompanyAssetId).ToHashSet();
			var next = open.Where(r => r.StatusId == RideshareStatus.Reserved).GroupBy(r => r.CompanyAssetId).ToDictionary(g => g.Key, g => g.First());
			var names = await JobContacts.NamesAsync(repository, next.Values.Select(n => n.DriverUserId), cancellationToken);
			var down = await RideshareCommon.OutOfServiceAsync(repository, companyId, cancellationToken);
			var boxes = await RideshareCommon.KeyBoxSerialsAsync(repository, list.Select(a => a.Id).ToList(), cancellationToken);

			return new RideshareAssetListDto
			{
				TimeZoneId = await settings.GetTimeZoneIdAsync(companyId, cancellationToken),
				Items = list.Select(a =>
				{
					var setting = settingsOf.GetValueOrDefault(a.Id);
					var coming = next.GetValueOrDefault(a.Id);
					return new RideshareAssetDto
					{
						Id = a.Id, Code = a.AssetCode, Name = RideshareCommon.AssetName(a.Year, a.Make, a.Model), ModeId = setting?.ModeId ?? RideshareMode.Exclude,
						ParkingSpace = setting?.ParkingSpace, Version = setting == null ? null : WorkOrderRules.Version(setting.LatestUpdate),
						IsOutOfService = down.Contains(a.Id), IsOut = out_.Contains(a.Id), Reservations = counts.GetValueOrDefault(a.Id),
						NextStart = coming?.StartDate, NextDriver = coming == null ? null : names.GetValueOrDefault(coming.DriverUserId),
						KeyBoxSerial = boxes.GetValueOrDefault(a.Id),
					};
				}).ToList(),
			};
		}

		public async Task<RideshareOptionsDto> OptionsAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var included = Shared(companyId).Where(s => s.ModeId == RideshareMode.Include);
			var assets = await Assets(reach).Where(a => a.StatusId != AssetStatus.Sold && included.Any(s => s.CompanyAssetId == a.Id))
				.OrderBy(a => a.AssetCode).ThenBy(a => a.Id).Select(a => new { a.Id, a.AssetCode, a.Year, a.Make, a.Model }).ToListAsync(cancellationToken);
			var members = await TrainingMembers.ListAsync(repository, companyId, cancellationToken);
			if (!reach.IsAll)
			{
				var persons = (await access.PersonIds(reach).ToListAsync(cancellationToken)).ToHashSet();
				members = members.Where(m => m.UserId == reach.UserId || persons.Contains(m.UserId)).ToList();
			}
			return new RideshareOptionsDto
			{
				TimeZoneId = await settings.GetTimeZoneIdAsync(companyId, cancellationToken),
				Assets = assets.Select(a => new RideshareChoiceDto
				{
					Id = a.Id, Name = string.Join(" · ", new[] { a.AssetCode, RideshareCommon.AssetName(a.Year, a.Make, a.Model) }.Where(p => p.Length > 0)),
				}).ToList(),
				Drivers = members.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.UserId)
					.Select(m => new RideshareChoiceDto { Id = m.UserId, Name = m.Name.Length > 0 ? m.Name : m.Email ?? "" }).ToList(),
			};
		}

		public async Task<RideshareReportsDto> ReportsAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var now = Now();
			var zoneId = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var zone = AuditLogRules.ZoneOf(zoneId);
			var today = RideshareCommon.Today(now, zone);

			// Utilization: per asset and company day of the last 30, today included, the hours checked out, at most 10.
			var edges = Enumerable.Range(0, UtilizationDays + 1).Select(i => AuditLogRules.StartOfDayUtc(today.AddDays(i - UtilizationDays + 1), zone)).ToList();
			var since = edges[0];
			var trips = await Reservations(reach).Where(r => r.OutDate != null && r.OutDate < now && (r.ReturnedDate == null || r.ReturnedDate > since))
				.Select(r => new { r.CompanyAssetId, r.OutDate, r.ReturnedDate }).ToListAsync(cancellationToken);
			var hours = trips.GroupBy(t => t.CompanyAssetId).ToDictionary(g => g.Key, g => Enumerable.Range(0, UtilizationDays).Sum(day => Math.Min(DayHours, g.Sum(t =>
			{
				var from = t.OutDate!.Value > edges[day] ? t.OutDate.Value : edges[day];
				var last = t.ReturnedDate ?? now;
				var to = last < edges[day + 1] ? last : edges[day + 1];
				return to > from ? (to - from).TotalHours : 0;
			}))));
			var included = (await Shared(companyId).Where(s => s.ModeId == RideshareMode.Include).Select(s => s.CompanyAssetId).ToListAsync(cancellationToken)).ToHashSet();
			var listed = RideshareCommon.Assets(repository, companyId);
			if (!reach.IsAll)
			{
				var seen = access.VehicleIds(reach);
				var own = hours.Keys.ToList();
				listed = listed.Where(a => seen.Contains(a.Id) || own.Contains(a.Id));
			}
			var assets = await listed.OrderBy(a => a.AssetCode).ThenBy(a => a.Id)
				.Select(a => new { a.Id, a.AssetCode, a.Year, a.Make, a.Model, a.StatusId }).ToListAsync(cancellationToken);

			var firstMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-5);
			var monthEdges = Enumerable.Range(0, 7).Select(i => AuditLogRules.StartOfDayUtc(firstMonth.AddMonths(i), zone)).ToList();
			var (firstEdge, lastEdge) = (monthEdges[0], monthEdges[^1]);
			var pickups = await Reservations(reach).Where(r => r.StatusId != RideshareStatus.Canceled && r.StartDate >= firstEdge && r.StartDate < lastEdge)
				.Select(r => r.StartDate).ToListAsync(cancellationToken);

			var late = Reservations(reach).Where(r => r.StatusId == RideshareStatus.Returned && r.IsLate);
			var lateRows = await late.OrderByDescending(r => r.ReturnedDate).ThenByDescending(r => r.Id).Take(ReportRows).ToListAsync(cancellationToken);
			var issues = await Issues(reach).OrderByDescending(i => i.Date).ThenByDescending(i => i.Id).Take(ReportRows).ToListAsync(cancellationToken);

			return new RideshareReportsDto
			{
				TimeZoneId = zoneId,
				Utilization = assets.Where(a => hours.GetValueOrDefault(a.Id) > 0 || (a.StatusId != AssetStatus.Sold && included.Contains(a.Id)))
					.Select(a => new RideshareUtilizationDto
					{
						CompanyAssetId = a.Id, AssetCode = a.AssetCode, AssetName = RideshareCommon.AssetName(a.Year, a.Make, a.Model),
						Hours = Math.Round(hours.GetValueOrDefault(a.Id), 1),
						Percent = (int)Math.Round(hours.GetValueOrDefault(a.Id) * 100 / (UtilizationDays * DayHours), MidpointRounding.AwayFromZero),
					}).ToList(),
				Months = Enumerable.Range(0, 6).Select(i => new RideshareMonthDto
				{
					Month = firstMonth.AddMonths(i).ToString("yyyy-MM", CultureInfo.InvariantCulture),
					Count = pickups.Count(p => p >= monthEdges[i] && p < monthEdges[i + 1]),
				}).ToList(),
				LateTotal = await late.CountAsync(cancellationToken),
				Late = await RideshareCommon.RowsAsync(repository, companyId, lateRows, now, cancellationToken),
				IssueTotal = await Issues(reach).CountAsync(cancellationToken),
				Issues = await RideshareCommon.IssuesAsync(repository, companyId, issues, now, cancellationToken),
			};
		}

		public async Task<byte[]> ExportAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var zone = await RideshareCommon.ZoneAsync(settings, companyId, cancellationToken);
			var rows = await Reservations(reach).OrderByDescending(r => r.StartDate).ThenByDescending(r => r.Id).ToListAsync(cancellationToken);
			var lines = (await RideshareCommon.RowsAsync(repository, companyId, rows, Now(), cancellationToken)).ToDictionary(r => r.Id);
			var issues = (await Issues(reach).OrderBy(i => i.Id).Select(i => new { i.ReservationId, i.KindId, i.Text }).ToListAsync(cancellationToken))
				.ToLookup(i => i.ReservationId);

			string[] statuses = ["Reserved", "Checked out", "Returned", "Cancelled"];
			string[] kinds = ["Damage", "Mechanical", "Cleanliness", "Fuel", "Other"];
			string[] fuel = ["Empty", "1/4", "1/2", "3/4", "Full"];
			string At(DateTime? utc) => utc == null ? "" : RideshareCommon.Local(utc.Value, zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

			var csv = new StringBuilder("Reservation,Asset,Driver,Pickup,Return,Returned,Status,Fuel out,Fuel in,Issues,Purpose\r\n");
			foreach (var r in rows)
			{
				var line = lines[r.Id];
				csv.AppendJoin(',', new[]
				{
					line.Number, line.AssetCode, line.DriverName, At(r.StartDate), At(r.EndDate), At(r.ReturnedDate),
					r.StatusId == RideshareStatus.Returned && r.IsLate ? "Late return" : statuses[r.StatusId - 1],
					line.FuelOut is { } o ? fuel[o] : "", line.FuelIn is { } i ? fuel[i] : "",
					string.Join("; ", issues[r.Id].Select(x => $"{kinds[x.KindId - 1]}: {x.Text}")), r.Purpose,
				}.Select(StockService.CsvField)).Append("\r\n");
			}
			return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
		}
	}
}
