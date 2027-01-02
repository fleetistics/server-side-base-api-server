using System.Globalization;
using api_server.AuditLogs;
using api_server.CompanySettings;
using api_server.Jobs;
using db_model.Assets;
using db_model.FleetManagement;
using db_model.Rideshare;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Rideshare
{
	/// <summary>What the commands, reads and emails of rideshare share. Every query filters by the company.</summary>
	internal static class RideshareCommon
	{
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): the numbering of reservations and the company's settings. The second key is the company id.</summary>
		private const int LockClass = 0x52445348; // "RDSH"
		public const string LocalFormat = "yyyy-MM-dd'T'HH:mm";

		public static Task CompanyLockAsync(IRepository repository, int companyId, CancellationToken cancellationToken) =>
			repository.DbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);

		public static string Number(int number) => string.Create(CultureInfo.InvariantCulture, $"RV-{number}");

		public static async Task<List<RideshareBreakdownContactDto>> BreakdownContactsAsync(IRepository repository, int companyId, CancellationToken cancellationToken) =>
			await repository.GetQueryable<RideshareBreakdownContact>(c => c.CompanyId == companyId).AsNoTracking().OrderBy(c => c.Position)
				.Select(c => new RideshareBreakdownContactDto { Name = c.Name, WhenToCall = c.WhenToCall, Phone = c.Phone }).ToListAsync(cancellationToken);

		/// <summary>The serial of the box on each asset that has one. Serials only: a code never leaves the key box service.</summary>
		public static async Task<Dictionary<int, string>> KeyBoxSerialsAsync(IRepository repository, IReadOnlyCollection<int> assetIds, CancellationToken cancellationToken) =>
			await repository.GetQueryable<RideshareKeyBox>(b => b.CompanyAssetId != null && assetIds.Contains(b.CompanyAssetId.Value)).AsNoTracking()
				.Select(b => new { AssetId = b.CompanyAssetId!.Value, b.Serial }).ToDictionaryAsync(b => b.AssetId, b => b.Serial, cancellationToken);

		public static async Task<TimeZoneInfo> ZoneAsync(ICompanySettingsService settings, int companyId, CancellationToken cancellationToken) =>
			AuditLogRules.ZoneOf(await settings.GetTimeZoneIdAsync(companyId, cancellationToken));

		public static DateTime Local(DateTime utc, TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);

		public static string LocalText(DateTime utc, TimeZoneInfo zone) => Local(utc, zone).ToString(LocalFormat, CultureInfo.InvariantCulture);

		public static DateOnly Today(DateTime now, TimeZoneInfo zone) => DateOnly.FromDateTime(Local(now, zone));

		public static IQueryable<RideshareReservation> Reservations(IRepository repository, int companyId) =>
			repository.GetQueryable<RideshareReservation>(r => r.CompanyId == companyId).AsNoTracking();

		public static IQueryable<CompanyAsset> Assets(IRepository repository, int companyId) =>
			repository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId).AsNoTracking();

		public static string AssetName(short? year, string? make, string? model) => string.Join(' ', new[] { year?.ToString(CultureInfo.InvariantCulture), make, model }.Where(p => !string.IsNullOrWhiteSpace(p)));

		/// <summary>The assets that are out of service by an open maintenance order or by their own status.</summary>
		public static async Task<HashSet<int>> OutOfServiceAsync(IRepository repository, int companyId, CancellationToken cancellationToken)
		{
			var byOrder = await repository.GetQueryable<FleetWorkOrder>(o => o.CompanyId == companyId && o.IsOutOfService
					&& o.StatusId != WorkOrderStatus.Completed && o.StatusId != WorkOrderStatus.Archived)
				.AsNoTracking().Select(o => o.CompanyAssetId).ToListAsync(cancellationToken);
			var byStatus = await Assets(repository, companyId).Where(a => a.StatusId == AssetStatus.OutOfService).Select(a => a.Id).ToListAsync(cancellationToken);
			return byOrder.Concat(byStatus).ToHashSet();
		}

		/// <summary>The rows of reservations with their asset, driver, fuel levels and number of issues, in the order given.</summary>
		public static async Task<List<RideshareReservationRowDto>> RowsAsync(IRepository repository, int companyId, List<RideshareReservation> reservations, DateTime now,
			CancellationToken cancellationToken)
		{
			if (reservations.Count == 0) return [];
			var ids = reservations.Select(r => r.Id).ToList();
			var assetIds = reservations.Select(r => r.CompanyAssetId).Distinct().ToList();
			var assets = await Assets(repository, companyId).Where(a => assetIds.Contains(a.Id)).Select(a => new { a.Id, a.AssetCode, a.Year, a.Make, a.Model })
				.ToDictionaryAsync(a => a.Id, cancellationToken);
			var names = await JobContacts.NamesAsync(repository, reservations.Select(r => r.DriverUserId), cancellationToken);
			var fuel = (await repository.GetQueryable<RideshareInspection>(i => ids.Contains(i.ReservationId)).AsNoTracking()
					.Select(i => new { i.ReservationId, i.KindId, i.Fuel }).ToListAsync(cancellationToken))
				.ToDictionary(i => (i.ReservationId, i.KindId), i => i.Fuel);
			var issues = await repository.GetQueryable<RideshareIssue>(i => ids.Contains(i.ReservationId)).AsNoTracking()
				.GroupBy(i => i.ReservationId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);

			return reservations.Select(r =>
			{
				var row = new RideshareReservationRowDto();
				var asset = assets[r.CompanyAssetId];
				Fill(row, r, asset.AssetCode, AssetName(asset.Year, asset.Make, asset.Model), names.GetValueOrDefault(r.DriverUserId, ""), now);
				row.FuelOut = fuel.TryGetValue((r.Id, RideshareStage.Out), out var o) ? o : null;
				row.FuelIn = fuel.TryGetValue((r.Id, RideshareStage.In), out var i) ? i : null;
				row.IssueCount = issues.GetValueOrDefault(r.Id);
				return row;
			}).ToList();
		}

		public static void Fill(RideshareReservationRowDto row, RideshareReservation r, string assetCode, string assetName, string driver, DateTime now)
		{
			row.Id = r.Id;
			row.Number = Number(r.Number);
			row.CompanyAssetId = r.CompanyAssetId;
			row.AssetCode = assetCode;
			row.AssetName = assetName;
			row.DriverUserId = r.DriverUserId;
			row.DriverName = driver;
			row.Start = r.StartDate;
			row.End = r.EndDate;
			row.BusyFrom = r.BusyFrom;
			row.ReturnedDate = r.ReturnedDate;
			row.StatusId = r.StatusId;
			row.IsLate = r.IsLate;
			row.IsOverdue = r.StatusId == RideshareStatus.CheckedOut && r.EndDate < now;
		}

		/// <summary>Issues with their reservation's number, asset and driver, in the order given.</summary>
		public static async Task<List<RideshareIssueDto>> IssuesAsync(IRepository repository, int companyId, List<RideshareIssue> issues, DateTime now,
			CancellationToken cancellationToken)
		{
			var ids = issues.Select(i => i.ReservationId).Distinct().ToList();
			var reservations = await Reservations(repository, companyId).Where(r => ids.Contains(r.Id)).ToListAsync(cancellationToken);
			var rows = (await RowsAsync(repository, companyId, reservations, now, cancellationToken)).ToDictionary(r => r.Id);
			return issues.Select(i => new RideshareIssueDto
			{
				Id = i.Id, KindId = i.KindId, Text = i.Text, Date = i.Date, ReservationId = i.ReservationId, Number = rows[i.ReservationId].Number,
				AssetCode = rows[i.ReservationId].AssetCode, DriverName = rows[i.ReservationId].DriverName,
			}).ToList();
		}
	}
}
