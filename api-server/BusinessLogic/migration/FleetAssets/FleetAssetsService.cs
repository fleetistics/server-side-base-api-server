using api_server.CompanySettings;
using db_model.Assets;
using db_model.Gps;
using db_model.Map;
using db_model.OrgStructure;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace api_server.FleetAssets
{
	/// <summary>The asset a GPS device is on, with its branch. One row per device that is held by an asset of the company.</summary>
	public sealed class FleetAssetRow
	{
		public int GpsDeviceId { get; set; }
		public int AssetId { get; set; }
		public string AssetCode { get; set; } = default!;
		public short? Year { get; set; }
		public string? Make { get; set; }
		public string? Model { get; set; }
		public int? OrgUnitId { get; set; }
		public string? OrgUnitName { get; set; }

		/// <summary>"year make model": the non-empty parts joined by a space; null when all are empty.</summary>
		public static string? NameOf(short? year, string? make, string? model)
		{
			var parts = new[] { year?.ToString(), make, model }.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
			return parts.Count == 0 ? null : string.Join(' ', parts);
		}
	}

	/// <summary>
	/// Mixed area of fleet devices and assets: the asset-by-device projection that the Fleet Status and Fuel services join, so each of their requests stays one SQL statement.
	/// The partial unique index on asset_company_asset.GpsDeviceId guarantees at most one row per device, so a join cannot duplicate a device. Calls no area service.
	/// </summary>
	public interface IFleetAssetsService
	{
		/// <summary>The company's assets that hold a GPS device, with their branch, as a query to left-join to devices (join on <c>(int?)device.Id equals row.GpsDeviceId</c>).</summary>
		IQueryable<FleetAssetRow> AssetsByDevice(int companyId);

		/// <summary>
		/// The company's today (its time zone) and the meter readings of the assets' linked GPS devices, in one call (the settings read and one statement over the selected assets, never one per asset).
		/// Only a device of the company that is Active or MobileLogOutInactive (the set the fleet list shows) and has a state row counts; a value the device does not report, or reports as 0, is left out so the caller falls back to the manual reading.
		/// The device's own adjustments are not applied (as Fleet Status). The device unit is read as metres and seconds, as Fleet Status does.
		/// </summary>
		Task<DeviceMeterReadings> ReadDeviceMetersAsync(int companyId, DeviceMeterScope scope, CancellationToken cancellationToken);
	}

	public sealed class FleetAssetsService : IFleetAssetsService
	{
		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
		private readonly ILogger<FleetAssetsService> mLogger;

		public FleetAssetsService(IRepository repository, ICompanySettingsService settings, TimeProvider time, ILogger<FleetAssetsService> logger)
		{
			mRepository = repository;
			mSettings = settings;
			mTime = time;
			mLogger = logger;
		}

		public async Task<DeviceMeterReadings> ReadDeviceMetersAsync(int companyId, DeviceMeterScope scope, CancellationToken cancellationToken)
		{
			var zoneId = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var result = new DeviceMeterReadings { Today = CompanyToday.In(zoneId, mTime.GetUtcNow(), out var known) };
			if (!known) mLogger.LogWarning("Time zone {TimeZoneId} of company {CompanyId} is not known on this machine; UTC is used for warranties.", zoneId, companyId);

			var assets = mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.GpsDeviceId != null).AsNoTracking();
			if (scope.AssetId is { } assetId) assets = assets.Where(a => a.Id == assetId);
			if (scope.ExcludeSold) assets = assets.Where(a => a.StatusId != AssetStatus.Sold);
			if (scope.OnlyAssetsWithMeterLimits)
			{
				var warranties = mRepository.GetQueryable<AssetWarranty>(w => w.ExpiryMeters != null || w.ExpiryEngineSeconds != null).AsNoTracking();
				assets = assets.Where(a => warranties.Any(w => w.CompanyAssetId == a.Id));
			}
			var rows = await (from a in assets
				join g in mRepository.GetQueryable<GpsDevice>(g => g.CompanyId == companyId && (g.StatusId == GpsDeviceStatus.Active || g.StatusId == GpsDeviceStatus.MobileLogOutInactive)).AsNoTracking() on a.GpsDeviceId equals (int?)g.Id
				join s in mRepository.GetQueryable<GpsDeviceStateData>().AsNoTracking() on g.Id equals s.GpsDeviceId
				select new { AssetId = a.Id, s.Data }).ToListAsync(cancellationToken);
			foreach (var row in rows)
			{
				var state = DeviceStateData.Parse(row.Data);
				var odometer = state.Odometer is { Value: > 0 } o && double.IsFinite(o.Value) ? o : null;
				var hours = state.EngineHours is { Value: > 0 } h && double.IsFinite(h.Value) ? h : null;
				if (odometer == null && hours == null) continue;
				result.ByAsset[row.AssetId] = new AssetDeviceReading
				{
					AssetId = row.AssetId,
					OdometerMeters = odometer?.Value,
					OdometerDate = odometer == null ? null : CompanyToday.DateOf(zoneId, odometer.At),
					EngineSeconds = hours?.Value,
					EngineDate = hours == null ? null : CompanyToday.DateOf(zoneId, hours.At),
				};
			}
			return result;
		}

		public IQueryable<FleetAssetRow> AssetsByDevice(int companyId) =>
			from a in mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.GpsDeviceId != null).AsNoTracking()
			join u in mRepository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).AsNoTracking() on a.OrgUnitId equals (int?)u.Id into units
			from u in units.DefaultIfEmpty()
			select new FleetAssetRow
			{
				GpsDeviceId = a.GpsDeviceId!.Value,
				AssetId = a.Id,
				AssetCode = a.AssetCode,
				Year = a.Year,
				Make = a.Make,
				Model = a.Model,
				OrgUnitId = a.OrgUnitId,
				OrgUnitName = u == null ? null : u.Name,
			};
	}
}
