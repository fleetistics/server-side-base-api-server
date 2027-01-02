using api_server.Assets;
using api_server.CompanySettings;
using api_server.Controllers.Fleet.Services;
using api_server.FleetAssets;
using db_model.Assets;
using db_model.FleetManagement;
using db_model.Gps;
using db_model.Map;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_server.FleetManagement
{
	/// <summary>Read models of Fleet ▸ Maintenance: the dashboard figures, the asset list and the report.</summary>
	public interface IMaintenanceService
	{
		Task<MaintenanceDashboardDto> DashboardAsync(int companyId, int userId, CancellationToken cancellationToken);

		/// <summary>Every asset that is not Sold, by code.</summary>
		Task<MaintenanceAssetsDto> AssetsAsync(int companyId, int userId, CancellationToken cancellationToken);

		/// <summary>The last 30 days against the 30 before, and twelve months of repair time.</summary>
		Task<MaintenanceReportDto> ReportAsync(int companyId, int userId, CancellationToken cancellationToken);
	}

	public sealed class MaintenanceService : IMaintenanceService
	{
		public const int PeriodDays = 30;

		public MaintenanceService(IRepository repository, IServiceSchedulesService schedules, IFleetAssetsService fleetAssets, ICompanySettingsService settings,
			IOptions<FuelEconomyOptions> options, api_server.OrgAccess.IOrgAccessService access, TimeProvider time)
		{
			mAccess = access;
			mRepository = repository;
			mSchedules = schedules;
			mFleetAssets = fleetAssets;
			mSettings = settings;
			mOptions = options.Value;
			mTime = time;
		}

		public async Task<MaintenanceDashboardDto> DashboardAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var pending = (await mSchedules.StatesAsync(companyId, userId, null, cancellationToken)).Where(s => s.IsPending).ToList();
			var today = CompanyToday.In(await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken), mTime.GetUtcNow(), out _);
			var orders = Orders(reach);
			var periods = mRepository.GetQueryable<FleetWorkOrderOutOfService>(p => p.EndDate == null).AsNoTracking();
			return new MaintenanceDashboardDto
			{
				DueThisWeek = pending.Count(s => s.Due.State == ServiceDueState.Week),
				Overdue = pending.Count(s => s.Due.State == ServiceDueState.Overdue),
				AssetsOutOfService = await (from p in periods join o in orders on p.WorkOrderId equals o.Id select o.CompanyAssetId).Distinct().CountAsync(cancellationToken),
				SlaRisk = await orders.CountAsync(WorkOrderRules.SlaRisk(today), cancellationToken),
			};
		}

		public async Task<MaintenanceAssetsDto> AssetsAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var assets = await Unsold(reach)
				.Select(a => new { a.Id, a.AssetCode, a.AssetTypeId, a.Vin, a.Year, a.Make, a.Model, a.StatusId, a.ManualOdometerMeters, a.ManualEngineSeconds, a.MeterReadingDate })
				.ToListAsync(cancellationToken);
			var readings = await mFleetAssets.ReadDeviceMetersAsync(companyId, new DeviceMeterScope(ExcludeSold: true), cancellationToken);
			return new MaintenanceAssetsDto
			{
				Items = assets.OrderBy(a => a.AssetCode, StringComparer.OrdinalIgnoreCase).Select(a =>
				{
					var device = readings.ByAsset.GetValueOrDefault(a.Id);
					return new MaintenanceAssetDto
					{
						Id = a.Id, AssetCode = a.AssetCode, AssetTypeId = a.AssetTypeId, Vin = a.Vin, Year = a.Year, Make = a.Make, Model = a.Model, StatusId = a.StatusId,
						OdometerMeters = AssetWarrantyRules.Choose(device?.OdometerMeters, device?.OdometerDate, a.ManualOdometerMeters, a.MeterReadingDate).Value,
						EngineSeconds = AssetWarrantyRules.Choose(device?.EngineSeconds, device?.EngineDate, a.ManualEngineSeconds, a.MeterReadingDate).Value,
					};
				}).ToList(),
			};
		}

		public async Task<MaintenanceReportDto> ReportAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var now = mTime.GetUtcNow().UtcDateTime;
			var from = now.AddDays(-PeriodDays);
			var previousFrom = from.AddDays(-PeriodDays);
			var zone = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			DateOnly MonthOf(DateTime utc)
			{
				var day = CompanyToday.DateOf(zone, utc);
				return new DateOnly(day.Year, day.Month, 1);
			}

			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var orders = Orders(reach);
			var repairs = await orders.Where(o => o.RepairTypeId == CorrectiveRepair || o.RepairTypeId == Emergency)
				.Select(o => new RepairOrder(o.CompanyAssetId, o.StatusId, o.CreationDate, o.CompletedDate)).ToListAsync(cancellationToken);
			var spans = await (from p in mRepository.GetQueryable<FleetWorkOrderOutOfService>(p => p.EndDate == null || p.EndDate > previousFrom).AsNoTracking()
				join o in orders on p.WorkOrderId equals o.Id
				select new OutOfServiceSpan(o.CompanyAssetId, p.StartDate, p.EndDate)).ToListAsync(cancellationToken);
			// Without any order by the end of a period nothing was recorded, which is not the same as no downtime.
			var firstOrder = await orders.MinAsync(o => (DateTime?)o.CreationDate, cancellationToken);

			var current = Figures(repairs, spans, firstOrder, from, now, now);
			var previous = Figures(repairs, spans, firstOrder, previousFrom, from, now);
			await CostAsync(reach, [(current, from, now), (previous, previousFrom, from)], cancellationToken);
			return new MaintenanceReportDto { Current = current, Previous = previous, Trend = MaintenanceReportMath.Trend(repairs, MonthOf(now), MonthOf) };
		}

		private static MaintenanceFiguresDto Figures(List<RepairOrder> repairs, List<OutOfServiceSpan> spans, DateTime? firstOrder, DateTime from, DateTime to, DateTime now)
		{
			var mttr = MaintenanceReportMath.Mttr(repairs, from, to);
			var mtbf = MaintenanceReportMath.Mtbf(repairs, from, to);
			var downtime = MaintenanceReportMath.Downtime(spans, from, to, now);
			var recorded = firstOrder < to;
			return new MaintenanceFiguresDto
			{
				MttrHours = mttr.Hours, MttrOrders = mttr.Orders, MtbfHours = mtbf.Hours, MtbfIntervals = mtbf.Intervals,
				DowntimeHours = recorded ? downtime.Hours : null, DowntimeAssets = downtime.Assets,
			};
		}

		// Cost per distance. The distance of an asset comes from the hourly odometer readings of the device it has now, and counts only with a reading
		// in the lookback days before the period starts and one in the lookback days before it ends.
		private async Task CostAsync(api_server.OrgAccess.OrgReach reach, (MaintenanceFiguresDto Figures, DateTime From, DateTime To)[] periods, CancellationToken cancellationToken)
		{
			var lookback = TimeSpan.FromDays(mOptions.BaselineLookbackDays);
			var companyId = reach.CompanyId;
			var assets = Unsold(reach);
			var total = await assets.CountAsync(cancellationToken);
			var windows = periods.Select(p => (From: HourOf(p.From), To: HourOf(p.To))).ToArray();
			var since = windows.Min(w => w.From) - lookback;
			var until = windows.Max(w => w.To);

			var distances = periods.Select(_ => new Dictionary<int, double>()).ToArray();
			// Streamed device by device, so memory holds one device's rows at a time.
			var query = from h in mRepository.GetQueryable<GpsDeviceHourlyTotal>(h => h.HourUtc >= since && h.HourUtc < until && h.Odometer != null).AsNoTracking()
				join a in assets on (int?)h.GpsDeviceId equals a.GpsDeviceId
				join g in mRepository.GetQueryable<GpsDevice>(g => g.CompanyId == companyId).AsNoTracking() on h.GpsDeviceId equals g.Id
				orderby a.Id, h.HourUtc
				select new { AssetId = a.Id, h.GpsDeviceId, h.HourUtc, h.Odometer };

			var rows = new List<GpsDeviceHourlyTotal>();
			var assetId = 0;
			void Finish()
			{
				if (rows.Count == 0) return;
				for (var i = 0; i < windows.Length; i++)
				{
					var (start, end) = windows[i];
					if (!rows.Any(r => r.HourUtc >= start - lookback && r.HourUtc < start) || !rows.Any(r => r.HourUtc >= end - lookback && r.HourUtc < end)) continue;
					// Odometer only: a missing fuel counter must not make the distance look partial.
					if (FuelEconomyCalculator.Calculate(rows[0].GpsDeviceId, start, end, rows).DistanceMetres is { } distance) distances[i][assetId] = distance;
				}
				rows = [];
			}
			await foreach (var row in query.AsAsyncEnumerable().WithCancellation(cancellationToken))
			{
				if (row.AssetId != assetId) Finish();
				assetId = row.AssetId;
				rows.Add(new GpsDeviceHourlyTotal { GpsDeviceId = row.GpsDeviceId, HourUtc = row.HourUtc, Odometer = row.Odometer });
			}
			Finish();

			for (var i = 0; i < periods.Length; i++)
			{
				var (figures, from, to) = periods[i];
				var costs = await FleetOrderReader.CompletedWithCost(mRepository, companyId, from, to)
					.Select(o => new { o.CompanyAssetId, Cost = (o.ActualParts ?? 0) + (o.ActualLabor ?? 0) }).ToListAsync(cancellationToken);
				var counted = costs.Where(c => distances[i].ContainsKey(c.CompanyAssetId)).ToList();
				figures.Cost = counted.Sum(c => c.Cost);
				figures.DistanceMeters = distances[i].Values.Sum();
				figures.CostAssets = distances[i].Count;
				figures.CostAssetsLeftOut = total - distances[i].Count;
				if (counted.Count > 0 && figures.DistanceMeters >= FuelEconomyCalculator.MinDistanceMetres)
					figures.CostPerKm = (double)figures.Cost / (figures.DistanceMeters / 1000);
			}
		}

		private static DateTime HourOf(DateTime utc) => new(utc.Ticks - utc.Ticks % TimeSpan.TicksPerHour, DateTimeKind.Utc);

		private const short CorrectiveRepair = 2;
		private const short Emergency = 3;

		private readonly IRepository mRepository;
		private readonly IServiceSchedulesService mSchedules;
		private readonly IFleetAssetsService mFleetAssets;
		private readonly ICompanySettingsService mSettings;
		private readonly FuelEconomyOptions mOptions;
		private readonly TimeProvider mTime;
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;

		private IQueryable<FleetWorkOrder> Orders(api_server.OrgAccess.OrgReach reach) =>
			WorkOrderReach.Seen(mAccess, reach, mRepository.GetQueryable<FleetWorkOrder>(o => o.CompanyId == reach.CompanyId)).AsNoTracking();

		private IQueryable<CompanyAsset> Unsold(api_server.OrgAccess.OrgReach reach) =>
			mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == reach.CompanyId && a.StatusId != AssetStatus.Sold)).AsNoTracking();
	}
}
