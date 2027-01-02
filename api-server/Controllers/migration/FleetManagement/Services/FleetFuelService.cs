using api_server.Controllers.Fleet.Services;
using api_server.FleetAssets;
using db_model.Gps;
using db_model.Map;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_server.FleetManagement
{
	public enum FleetFuelOutcome
	{
		Done,
		/// <summary>The range or the bucket size breaks a rule; the message says which. Answered as 400 <c>FleetFuelPeriodInvalid</c>.</summary>
		PeriodInvalid,
		/// <summary>The branch parameter is neither empty, "none" nor a unit id. Answered as 400 <c>FleetFuelBranchInvalid</c>.</summary>
		BranchInvalid,
	}

	public sealed record FleetFuelResult(FleetFuelOutcome Outcome, FleetFuelDto? Value = null, string? Message = null)
	{
		public static FleetFuelResult Ok(FleetFuelDto value) => new(FleetFuelOutcome.Done, value);
		public static FleetFuelResult Fail(FleetFuelOutcome outcome, string message) => new(outcome, null, message);
	}

	public interface IFleetFuelService
	{
		/// <summary>
		/// Fuel figures of the company's Active / MobileLogOutInactive devices that are not phones, for [from, to) (unix seconds, both rounded down to the
		/// hour), over the whole range and per bucket of <paramref name="bucketDays"/> days. <see cref="FleetFuelOutcome.PeriodInvalid"/> when the range or
		/// the bucket size is not allowed. <paramref name="branch"/> limits the device set before anything is computed: empty = all, "none" = devices whose asset has no branch or that have no asset,
		/// a unit id = devices of the assets on that branch (another company's id matches nothing); anything else is <see cref="FleetFuelOutcome.BranchInvalid"/>. A company without such a device gets empty lists and DeviceCount 0, not an error.
		/// </summary>
		Task<FleetFuelResult> GetAsync(int companyId, int userId, long fromUnix, long toUnix, int bucketDays, string? branch, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Read model of Fleet ▸ Fuel: the hourly counter readings of the company's devices through the existing <see cref="FuelEconomyCalculator"/>.
	/// The rows are read once, in one statement, and streamed device by device, so memory holds one device's rows at a time.
	/// </summary>
	public sealed class FleetFuelService : IFleetFuelService
	{
		private readonly IRepository mRepository;
		private readonly IFleetAssetsService mFleetAssets;
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;
		private readonly FuelEconomyOptions mOptions;

		public FleetFuelService(IRepository repository, IOptions<FuelEconomyOptions> options, IFleetAssetsService fleetAssets, api_server.OrgAccess.IOrgAccessService access)
		{
			mAccess = access;
			mRepository = repository;
			mFleetAssets = fleetAssets;
			mOptions = options.Value;
		}

		public async Task<FleetFuelResult> GetAsync(int companyId, int userId, long fromUnix, long toUnix, int bucketDays, string? branch, CancellationToken cancellationToken)
		{
			if (!FleetFuelPeriod.TryCreate(fromUnix, toUnix, bucketDays, mOptions.MaxPeriodDays, out var period, out var message))
			{
				return FleetFuelResult.Fail(FleetFuelOutcome.PeriodInvalid, message);
			}

			if (!TryParseBranch(branch, out var onlyNoBranch, out var branchId))
			{
				return FleetFuelResult.Fail(FleetFuelOutcome.BranchInvalid, "The branch is not valid.");
			}

			var assetRows = mFleetAssets.AssetsByDevice(companyId);
			var devices = mRepository.GetQueryable<GpsDevice>(d => d.CompanyId == companyId
					&& (d.StatusId == GpsDeviceStatus.Active || d.StatusId == GpsDeviceStatus.MobileLogOutInactive)
					&& d.ProviderId != GpsDeviceProvider.Mobile)
				.AsNoTracking();
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			if (!reach.IsAll)
			{
				var visible = mAccess.DeviceIds(reach);
				devices = devices.Where(d => visible.Contains(d.Id));
			}
			// The branch limits the device set here, before the hourly rows, the totals, the buckets and the device rows are computed.
			if (onlyNoBranch) devices = devices.Where(d => !assetRows.Any(f => f.GpsDeviceId == d.Id && f.OrgUnitId != null));
			else if (branchId != null) devices = devices.Where(d => assetRows.Any(f => f.GpsDeviceId == d.Id && f.OrgUnitId == branchId));

			var deviceInfos = await (from d in devices
				join f in assetRows on (int?)d.Id equals (int?)f.GpsDeviceId into assets
				from f in assets.DefaultIfEmpty()
				select new
				{
					d.Id, d.Name, d.SerialNumber,
					AssetId = f == null ? null : (int?)f.AssetId, AssetCode = f == null ? null : f.AssetCode,
					Year = f == null ? null : f.Year, Make = f == null ? null : f.Make, Model = f == null ? null : f.Model,
					OrgUnitId = f == null ? null : f.OrgUnitId, OrgUnitName = f == null ? null : f.OrgUnitName,
				}).ToListAsync(cancellationToken);
			var assetsById = deviceInfos.ToDictionary(d => d.Id);
			var names = deviceInfos.ToDictionary(d => d.Id, d => string.IsNullOrWhiteSpace(d.Name) ? d.SerialNumber : d.Name);

			var perDevice = new List<(int Id, FuelEconomy Whole)>(deviceInfos.Count);
			var perBucket = period.Buckets.Select(_ => new List<FuelEconomy>(deviceInfos.Count)).ToArray();

			void finish(int deviceId, IReadOnlyList<GpsDeviceHourlyTotal> rows)
			{
				perDevice.Add((deviceId, FuelEconomyCalculator.Calculate(deviceId, period.From, period.To, rows)));
				for (var k = 0; k < period.Buckets.Count; k++)
				{
					var (from, to) = period.Buckets[k];
					perBucket[k].Add(FuelEconomyCalculator.Calculate(deviceId, from, to, FleetFuelMath.SliceFor(rows, from, to)));
				}
			}

			// The one load of the hourly rows: the window of FuelEconomyService.CalculateAsync (the lookback before the range gives each counter its
			// starting value). Company scope is in the SQL through the join. The order is what makes a device change detectable below.
			var since = period.From - TimeSpan.FromDays(mOptions.BaselineLookbackDays);
			var rowsQuery = from h in mRepository.GetQueryable<GpsDeviceHourlyTotal>(h => h.HourUtc >= since && h.HourUtc < period.To).AsNoTracking()
				join d in devices on h.GpsDeviceId equals d.Id
				orderby h.GpsDeviceId, h.HourUtc
				select new GpsDeviceHourlyTotal
				{
					GpsDeviceId = h.GpsDeviceId, HourUtc = h.HourUtc, Odometer = h.Odometer, EngineHours = h.EngineHours,
					FuelTotal = h.FuelTotal, FuelIdleTotal = h.FuelIdleTotal,
				};

			var seen = new HashSet<int>();
			var currentId = 0;
			var current = new List<GpsDeviceHourlyTotal>();
			await foreach (var row in rowsQuery.AsAsyncEnumerable().WithCancellation(cancellationToken))
			{
				if (current.Count > 0 && row.GpsDeviceId != currentId)
				{
					if (names.ContainsKey(currentId)) { finish(currentId, current); seen.Add(currentId); }
					current = new List<GpsDeviceHourlyTotal>(); // a new list: the finished device's rows are dropped
				}
				currentId = row.GpsDeviceId;
				current.Add(row);
			}
			if (current.Count > 0 && names.ContainsKey(currentId)) { finish(currentId, current); seen.Add(currentId); }

			// Devices without a single reading in the window: the calculator answers "nothing is known" for them.
			foreach (var info in deviceInfos.Where(i => !seen.Contains(i.Id)))
			{
				finish(info.Id, Array.Empty<GpsDeviceHourlyTotal>());
			}

			var dto = new FleetFuelDto { From = period.From, To = period.To, BucketDays = period.BucketDays };
			dto.Devices = perDevice
				.OrderBy(d => names[d.Id], StringComparer.OrdinalIgnoreCase).ThenBy(d => d.Id)
				.Select(d => new FleetFuelDeviceDto
				{
					DeviceId = d.Id, Name = names[d.Id], Coverage = FleetFuelCoverage.Of(d.Whole.Coverage),
					DistanceMetres = d.Whole.DistanceMetres, EngineSeconds = d.Whole.EngineSeconds, FuelLitres = d.Whole.FuelLitres,
					IdleFuelLitres = d.Whole.IdleFuelLitres, LitresPer100Km = d.Whole.LitresPer100Km, IdleShare = d.Whole.IdleShare, Resets = d.Whole.Resets,
					AssetId = assetsById[d.Id].AssetId, AssetCode = assetsById[d.Id].AssetCode,
					AssetName = FleetAssetRow.NameOf(assetsById[d.Id].Year, assetsById[d.Id].Make, assetsById[d.Id].Model),
					OrgUnitId = assetsById[d.Id].OrgUnitId, OrgUnitName = assetsById[d.Id].OrgUnitName,
				}).ToList();

			var totals = FleetFuelMath.Combine(perDevice.Select(d => d.Whole));
			dto.Totals = new FleetFuelTotalsDto
			{
				DeviceCount = perDevice.Count,
				ReportingCount = perDevice.Count(d => d.Whole.Coverage != FuelEconomyCoverage.None),
				DistanceMetres = totals.DistanceMetres, EngineSeconds = totals.EngineSeconds, FuelLitres = totals.FuelLitres,
				IdleFuelLitres = totals.IdleFuelLitres, LitresPer100Km = totals.LitresPer100Km, IdleShare = totals.IdleShare,
			};

			dto.Buckets = period.Buckets.Select((b, k) =>
			{
				var sum = FleetFuelMath.Combine(perBucket[k]);
				return new FleetFuelBucketDto { From = b.From, To = b.To, DistanceMetres = sum.DistanceMetres, FuelLitres = sum.FuelLitres, IdleFuelLitres = sum.IdleFuelLitres };
			}).ToList();

			return FleetFuelResult.Ok(dto);
		}

		/// <summary>The `branch` parameter of the fuel pages: empty for all, "none" for assets without a branch, or a unit id.</summary>
		internal static bool TryParseBranch(string? branch, out bool onlyNoBranch, out int? branchId)
		{
			onlyNoBranch = false;
			branchId = null;
			if (string.IsNullOrWhiteSpace(branch)) return true;
			if (string.Equals(branch.Trim(), "none", StringComparison.OrdinalIgnoreCase)) { onlyNoBranch = true; return true; }
			if (int.TryParse(branch.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) && id > 0) { branchId = id; return true; }
			return false;
		}
	}
}
