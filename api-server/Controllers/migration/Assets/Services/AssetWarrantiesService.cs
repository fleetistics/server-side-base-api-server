using api_server.FleetAssets;
using api_server.OrgAccess;
using db_model.Assets;
using db_model.OrgStructure;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Assets
{
	/// <summary>The worst-first warranty summary of one asset (the Inventory column).</summary>
	public readonly record struct WarrantySummary(int Count, short? StatusId);

	public interface IAssetWarrantiesService
	{
		/// <summary>Warranty count and summary status per asset id (only assets that have a warranty). Constant number of statements, whatever the number of assets.</summary>
		Task<Dictionary<int, WarrantySummary>> SummariesAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>The asset's warranties, Id ascending, evaluated with its current meters and the company's today.</summary>
		Task<List<AssetWarrantyDto>> ForAssetAsync(int companyId, CompanyAsset asset, CancellationToken cancellationToken);

		/// <summary>The Asset Warranty Status report: non-Sold assets, one row per warranty and one "no coverage" row per asset without any.</summary>
		Task<AssetWarrantyReportDto> ReportAsync(int companyId, int userId, CancellationToken cancellationToken);

		/// <summary>
		/// Step 1 of a write (changes nothing): loads the asset's stored warranties into <c>asset.Warranties</c> (not for a new asset) and returns the index of the first entry whose id is not a warranty of this asset
		/// (any id on a new asset), else null.
		/// </summary>
		Task<int?> CheckAsync(CompanyAsset? asset, IReadOnlyList<AssetWarrantyInputDto> wanted, bool isNew, CancellationToken cancellationToken);

		/// <summary>Step 2, after <see cref="CheckAsync"/> passed, in the caller's unit of work (nothing is saved here): an id keeps and updates that row, no id adds one, a stored row that is missing is deleted.</summary>
		void Apply(CompanyAsset asset, IReadOnlyList<AssetWarrantyInputDto> wanted);
	}

	/// <summary>
	/// The warranties of the assets. A warranty is reached only through its asset; every query joins the asset filtered by the company. The status is computed on every read by the pure
	/// <see cref="AssetWarrantyRules"/> from the asset's current meters (the linked device's reading through the mixed area <see cref="IFleetAssetsService"/>, else the manual reading) and the company's today.
	/// Nothing is stored and nothing runs outside a request.
	/// </summary>
	public sealed class AssetWarrantiesService : IAssetWarrantiesService
	{
		private readonly IRepository mRepository;
		private readonly IFleetAssetsService mFleetAssets;
		private readonly TimeProvider mTime;
		private readonly IOrgAccessService mAccess;

		public AssetWarrantiesService(IRepository repository, IFleetAssetsService fleetAssets, IOrgAccessService access, TimeProvider time)
		{
			mAccess = access;
			mRepository = repository;
			mFleetAssets = fleetAssets;
			mTime = time;
		}

		public async Task<Dictionary<int, WarrantySummary>> SummariesAsync(int companyId, CancellationToken cancellationToken)
		{
			// One statement: the limits of every warranty with the asset's manual readings.
			var rows = await (from w in mRepository.GetQueryable<AssetWarranty>().AsNoTracking()
				join a in mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId).AsNoTracking() on w.CompanyAssetId equals a.Id
				select new { w.CompanyAssetId, w.ExpiryDate, w.ExpiryMeters, w.ExpiryEngineSeconds, a.ManualOdometerMeters, a.ManualEngineSeconds, a.MeterReadingDate }).ToListAsync(cancellationToken);
			var result = new Dictionary<int, WarrantySummary>();
			if (rows.Count == 0) return result;
			// The company's today, and the device readings of the assets that have a meter limit (none = the statement returns no rows).
			var readings = await mFleetAssets.ReadDeviceMetersAsync(companyId, new DeviceMeterScope(OnlyAssetsWithMeterLimits: true), cancellationToken);
			foreach (var group in rows.GroupBy(r => r.CompanyAssetId))
			{
				var first = group.First();
				var meters = MetersOf(readings.ByAsset.GetValueOrDefault(group.Key), first.ManualOdometerMeters, first.ManualEngineSeconds, first.MeterReadingDate, out _, out _);
				var statuses = group.Select(r => AssetWarrantyRules.Evaluate(new WarrantyLimits(r.ExpiryDate, r.ExpiryMeters, r.ExpiryEngineSeconds), meters, readings.Today).StatusId).ToList();
				result[group.Key] = new WarrantySummary(statuses.Count, AssetWarrantyRules.Summarize(statuses));
			}
			return result;
		}

		public async Task<List<AssetWarrantyDto>> ForAssetAsync(int companyId, CompanyAsset asset, CancellationToken cancellationToken)
		{
			var rows = await mRepository.GetQueryable<AssetWarranty>(w => w.CompanyAssetId == asset.Id).AsNoTracking().OrderBy(w => w.Id).ToListAsync(cancellationToken);
			if (rows.Count == 0) return new List<AssetWarrantyDto>();
			var readings = await mFleetAssets.ReadDeviceMetersAsync(companyId, new DeviceMeterScope(AssetId: asset.Id), cancellationToken);
			var meters = MetersOf(readings.ByAsset.GetValueOrDefault(asset.Id), asset.ManualOdometerMeters, asset.ManualEngineSeconds, asset.MeterReadingDate, out _, out _);
			return rows.Select(w => new AssetWarrantyDto
			{
				Id = w.Id, WarrantyTypeId = w.WarrantyTypeId, Provider = w.Provider, PolicyNumber = w.PolicyNumber, StartDate = w.StartDate, ExpiryDate = w.ExpiryDate,
				ExpiryMeters = w.ExpiryMeters, ExpiryEngineSeconds = w.ExpiryEngineSeconds, Notes = w.Notes,
				Evaluation = AssetWarrantyRules.Evaluate(new WarrantyLimits(w.ExpiryDate, w.ExpiryMeters, w.ExpiryEngineSeconds), meters, readings.Today),
			}).ToList();
		}

		public async Task<AssetWarrantyReportDto> ReportAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			// Statement 1: the non-Sold assets with their branch and manual readings. Statement 2: their warranties. Then the device readings (settings + one statement).
			var assets = await (from a in mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.StatusId != AssetStatus.Sold)).AsNoTracking()
				join u in mRepository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).AsNoTracking() on a.OrgUnitId equals (int?)u.Id into units
				from u in units.DefaultIfEmpty()
				orderby a.AssetCode, a.Id
				select new
				{
					a.Id, a.AssetCode, a.AssetTypeId, a.Year, a.Make, a.Model, a.OrgUnitId, OrgUnitName = u == null ? null : u.Name,
					a.ManualOdometerMeters, a.ManualEngineSeconds, a.MeterReadingDate,
				}).ToListAsync(cancellationToken);
			var warranties = await (from w in mRepository.GetQueryable<AssetWarranty>().AsNoTracking()
				join a in mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.StatusId != AssetStatus.Sold)).AsNoTracking() on w.CompanyAssetId equals a.Id
				orderby w.Id
				select w).ToListAsync(cancellationToken);
			var readings = await mFleetAssets.ReadDeviceMetersAsync(companyId, new DeviceMeterScope(ExcludeSold: true), cancellationToken);
			var byAsset = warranties.ToLookup(w => w.CompanyAssetId);

			var report = new AssetWarrantyReportDto { Today = readings.Today };
			foreach (var a in assets)
			{
				var meters = MetersOf(readings.ByAsset.GetValueOrDefault(a.Id), a.ManualOdometerMeters, a.ManualEngineSeconds, a.MeterReadingDate, out var odometer, out var engine);
				AssetWarrantyReportRowDto Row() => new()
				{
					AssetId = a.Id, AssetCode = a.AssetCode, AssetTypeId = a.AssetTypeId, Year = a.Year, Make = a.Make, Model = a.Model, OrgUnitId = a.OrgUnitId, OrgUnitName = a.OrgUnitName,
					OdometerMeters = odometer.Value, OdometerSourceId = odometer.SourceId, OdometerDate = odometer.Date,
					EngineSeconds = engine.Value, EngineSourceId = engine.SourceId, EngineDate = engine.Date,
				};
				var own = byAsset[a.Id].ToList();
				if (own.Count == 0)
				{
					var row = Row();
					row.Evaluation = new WarrantyEvaluationDto { StatusId = WarrantyStatus.NoCoverage };
					report.Rows.Add(row);
					continue;
				}
				foreach (var w in own)
				{
					var row = Row();
					row.WarrantyId = w.Id; row.WarrantyTypeId = w.WarrantyTypeId; row.Provider = w.Provider; row.PolicyNumber = w.PolicyNumber; row.StartDate = w.StartDate;
					row.ExpiryDate = w.ExpiryDate; row.ExpiryMeters = w.ExpiryMeters; row.ExpiryEngineSeconds = w.ExpiryEngineSeconds;
					row.Evaluation = AssetWarrantyRules.Evaluate(new WarrantyLimits(w.ExpiryDate, w.ExpiryMeters, w.ExpiryEngineSeconds), meters, readings.Today);
					report.Rows.Add(row);
				}
			}
			return report;
		}

		public async Task<int?> CheckAsync(CompanyAsset? asset, IReadOnlyList<AssetWarrantyInputDto> wanted, bool isNew, CancellationToken cancellationToken)
		{
			// Tracked: the rows are fixed up into asset.Warranties, which Apply then works on.
			var stored = new HashSet<int>();
			if (!isNew)
			{
				await mRepository.GetQueryable<AssetWarranty>(w => w.CompanyAssetId == asset!.Id).ToListAsync(cancellationToken);
				stored = asset.Warranties.Select(w => w.Id).ToHashSet();
			}
			for (var i = 0; i < wanted.Count; i++)
			{
				if (wanted[i].Id is { } id && !stored.Contains(id)) return i;
			}
			return null;
		}

		public void Apply(CompanyAsset asset, IReadOnlyList<AssetWarrantyInputDto> wanted)
		{
			var byId = asset.Warranties.Where(w => w.Id != 0).ToDictionary(w => w.Id);
			var keep = new HashSet<int>(wanted.Where(w => w.Id != null).Select(w => w.Id!.Value));
			foreach (var row in byId.Values.Where(w => !keep.Contains(w.Id)).ToList())
			{
				asset.Warranties.Remove(row);
				mRepository.Delete(row);
			}
			var now = mTime.GetUtcNow().UtcDateTime;
			foreach (var w in wanted)
			{
				if (w.Id is { } id) Copy(byId[id], w);
				else
				{
					var row = new AssetWarranty { CreationDate = now };
					Copy(row, w);
					asset.Warranties.Add(row);
				}
			}
		}

		/// <summary>The stored fields of a warranty from its input: text trimmed (empty = null). Assigning an unchanged value does not make EF update the row.</summary>
		private static void Copy(AssetWarranty row, AssetWarrantyInputDto w)
		{
			row.WarrantyTypeId = w.WarrantyTypeId;
			row.Provider = AssetWarrantyRules.Text(w.Provider);
			row.PolicyNumber = AssetWarrantyRules.Text(w.PolicyNumber);
			row.StartDate = w.StartDate;
			row.ExpiryDate = w.ExpiryDate;
			row.ExpiryMeters = w.ExpiryMeters;
			row.ExpiryEngineSeconds = w.ExpiryEngineSeconds;
			row.Notes = AssetWarrantyRules.Text(w.Notes);
		}

		/// <summary>The asset's current meters: the device's reading, else the manual one (distance and hours chosen separately).</summary>
		private static WarrantyMeters MetersOf(AssetDeviceReading? device, double? manualOdometer, double? manualEngine, DateOnly? manualDate, out MeterChoice odometer, out MeterChoice engine)
		{
			odometer = AssetWarrantyRules.Choose(device?.OdometerMeters, device?.OdometerDate, manualOdometer, manualDate);
			engine = AssetWarrantyRules.Choose(device?.EngineSeconds, device?.EngineDate, manualEngine, manualDate);
			return new WarrantyMeters(odometer.Value, engine.Value);
		}
	}
}
