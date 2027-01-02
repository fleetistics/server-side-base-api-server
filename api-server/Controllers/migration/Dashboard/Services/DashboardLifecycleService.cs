using api_server.Assets;
using api_server.CompanySettings;
using api_server.FleetAssets;
using db_model.Assets;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Dashboard
{
	public interface IDashboardLifecycleService
	{
		Task<LifecycleDto> FiguresAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<LifecyclePageDto> AssetsAsync(int companyId, int userId, string? filter, int page, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The age of the assets and their replacement targets; sold assets are left out. A target is the asset's turnover kind together with the value of that kind. The meters are those of the
	/// maintenance page (the newer of the device and the manual reading), so the assets are read and worked out in memory.
	/// </summary>
	public sealed class DashboardLifecycleService(IRepository repository, IFleetAssetsService fleetAssets, ICompanySettingsService settings, api_server.OrgAccess.IOrgAccessService access, TimeProvider time) : IDashboardLifecycleService
	{
		private const int PageSize = 20;
		private const int Shares = 8;

		public async Task<LifecycleDto> FiguresAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var assets = await ReadAsync(companyId, userId, cancellationToken);
			var ages = assets.Where(a => a.AgeDays != null).Select(a => a.AgeDays!.Value).ToList();
			var measured = assets.Where(a => a.Row.TargetMeters != null || a.Row.TargetEngineSeconds != null).ToList();
			return new LifecycleDto
			{
				Assets = assets.Count,
				AverageAgeYears = ages.Count == 0 ? null : Math.Round((decimal)(ages.Average() / 365.25), 1),
				UnknownAge = assets.Count - ages.Count,
				WithTarget = assets.Count(a => a.HasTarget),
				Due = assets.Count(a => a.Row.Due),
				Soon = assets.Count(a => a.Row.Soon),
				Ages = assets.GroupBy(a => a.Row.AgeYears).OrderBy(g => g.Key == null).ThenBy(g => g.Key).Select(g => new LifecycleAgeDto { Years = g.Key, Count = g.Count() }).ToList(),
				ShareUsed = measured.Where(a => a.Row.SharePercent != null).OrderByDescending(a => a.Row.SharePercent).Take(Shares)
					.Select(a => new DashboardNamedDto { Id = a.Row.Id.ToString(), Name = a.Row.AssetCode, Value = a.Row.SharePercent!.Value }).ToList(),
				ShareUnknown = measured.Count(a => a.Row.SharePercent == null),
			};
		}

		public async Task<LifecyclePageDto> AssetsAsync(int companyId, int userId, string? filter, int page, CancellationToken cancellationToken)
		{
			var assets = (await ReadAsync(companyId, userId, cancellationToken)).Where(a => filter switch
			{
				"target" => a.HasTarget,
				"due" => a.Row.Due,
				"soon" => a.Row.Soon,
				"unknown-age" => a.AgeDays == null,
				{ } age when age.StartsWith("age-") && int.TryParse(age.AsSpan(4), out var years) => a.Row.AgeYears == years,
				_ => true,
			}).OrderByDescending(a => a.Row.Due).ThenByDescending(a => a.Row.Soon).ThenByDescending(a => a.Row.SharePercent ?? -1).ThenBy(a => a.Row.AssetCode, StringComparer.OrdinalIgnoreCase).ToList();
			return new LifecyclePageDto { Items = assets.Skip((Math.Clamp(page, 1, 10_000) - 1) * PageSize).Take(PageSize).Select(a => a.Row).ToList(), Total = assets.Count, PageSize = PageSize };
		}

		private sealed record Asset(LifecycleAssetDto Row, int? AgeDays, bool HasTarget);

		private async Task<List<Asset>> ReadAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var zone = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var today = CompanyToday.In(zone, time.GetUtcNow(), out _);
			var assets = await access.Vehicles(await access.ReachAsync(companyId, userId, cancellationToken), repository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.StatusId != AssetStatus.Sold)).AsNoTracking()
				.Select(a => new
				{
					a.Id, a.AssetCode, a.Year, a.Make, a.Model, a.InServiceDate, a.AcquisitionDate, a.ManualOdometerMeters, a.ManualEngineSeconds, a.MeterReadingDate,
					a.TurnoverKindId, a.TurnoverDate, a.TurnoverMeters, a.TurnoverEngineSeconds, a.TurnoverNotifyDays,
				}).ToListAsync(cancellationToken);
			var readings = await fleetAssets.ReadDeviceMetersAsync(companyId, new DeviceMeterScope(ExcludeSold: true), cancellationToken);
			return assets.Select(a =>
			{
				var device = readings.ByAsset.GetValueOrDefault(a.Id);
				var odometer = AssetWarrantyRules.Choose(device?.OdometerMeters, device?.OdometerDate, a.ManualOdometerMeters, a.MeterReadingDate).Value;
				var engine = AssetWarrantyRules.Choose(device?.EngineSeconds, device?.EngineDate, a.ManualEngineSeconds, a.MeterReadingDate).Value;
				var start = a.InServiceDate ?? a.AcquisitionDate;
				var targetDate = a.TurnoverKindId == AssetTurnoverKind.Date ? a.TurnoverDate : null;
				var targetMeters = a.TurnoverKindId == AssetTurnoverKind.Distance && a.TurnoverMeters > 0 ? a.TurnoverMeters : null;
				var targetSeconds = a.TurnoverKindId == AssetTurnoverKind.EngineHours && a.TurnoverEngineSeconds > 0 ? a.TurnoverEngineSeconds : null;
				var share = targetMeters != null ? odometer / targetMeters : targetSeconds != null ? engine / targetSeconds : null;
				var due = targetDate <= today || share >= 1;
				var soon = !due && targetDate is { } date && a.TurnoverNotifyDays is { } days && date.DayNumber - today.DayNumber <= days;
				var row = new LifecycleAssetDto
				{
					Id = a.Id, AssetCode = a.AssetCode, Year = a.Year, Make = a.Make, Model = a.Model, AgeYears = start is { } from ? WholeYears(from, today) : null, OdometerMeters = odometer, EngineSeconds = engine,
					TurnoverKindId = a.TurnoverKindId, TargetDate = targetDate, TargetMeters = targetMeters, TargetEngineSeconds = targetSeconds,
					SharePercent = share is { } used ? Math.Round((decimal)Math.Min(used, 1000) * 100, 1) : null, Due = due, Soon = soon,
				};
				return new Asset(row, start is { } since ? Math.Max(0, today.DayNumber - since.DayNumber) : null, targetDate != null || targetMeters != null || targetSeconds != null);
			}).ToList();
		}

		private static int WholeYears(DateOnly from, DateOnly to)
		{
			var years = to.Year - from.Year;
			return Math.Max(0, from.AddYears(years) > to ? years - 1 : years);
		}
	}
}
