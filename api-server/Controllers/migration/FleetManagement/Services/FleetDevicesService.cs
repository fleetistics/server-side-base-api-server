using api_server.FleetAssets;
using db_model.Gps;
using db_model.Map;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FleetManagement
{
	public interface IFleetDevicesService
	{
		/// <summary>The company's Active and MobileLogOutInactive devices, last communication first (devices without one last), then by name.</summary>
		Task<List<FleetDeviceDto>> ListAsync(int companyId, int userId, CancellationToken cancellationToken);

		/// <summary>Null when the device does not exist, belongs to another company or is not Active / MobileLogOutInactive.</summary>
		Task<FleetDeviceDto?> GetAsync(int companyId, int userId, int deviceId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Read model of Fleet ▸ Fleet Status: one query joins the device with its provider, type, state data and map state, and the
	/// JSON of the state data is read in memory. Nothing is written and nothing is computed over time: the dates go out as stored.
	/// </summary>
	public sealed class FleetDevicesService : IFleetDevicesService
	{
		private readonly IRepository mRepository;
		private readonly IFleetAssetsService mFleetAssets;
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;

		public FleetDevicesService(IRepository repository, IFleetAssetsService fleetAssets, api_server.OrgAccess.IOrgAccessService access)
		{
			mAccess = access;
			mRepository = repository;
			mFleetAssets = fleetAssets;
		}

		public async Task<List<FleetDeviceDto>> ListAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var rows = await QueryRows(reach, null).ToListAsync(cancellationToken);
			return rows.Select(ToDto)
				.OrderByDescending(d => d.LastCommunicationDate.HasValue)
				.ThenByDescending(d => d.LastCommunicationDate)
				.ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
				.ToList();
		}

		public async Task<FleetDeviceDto?> GetAsync(int companyId, int userId, int deviceId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var row = await QueryRows(reach, deviceId).FirstOrDefaultAsync(cancellationToken);
			return row == null ? null : ToDto(row);
		}

		// Company and status are filtered in the database; the joins to the lookups and the two state tables are left joins because
		// any of those rows may be missing (a device that never reported, a type or provider that is not in its table).
		private IQueryable<Row> QueryRows(api_server.OrgAccess.OrgReach reach, int? deviceId)
		{
			var companyId = reach.CompanyId;
			var devices = mRepository.GetQueryable<GpsDevice>(d => d.CompanyId == companyId
					&& (d.StatusId == GpsDeviceStatus.Active || d.StatusId == GpsDeviceStatus.MobileLogOutInactive)
					&& (deviceId == null || d.Id == deviceId))
				.AsNoTracking();
			if (!reach.IsAll)
			{
				var visible = mAccess.DeviceIds(reach);
				devices = devices.Where(d => visible.Contains(d.Id));
			}

			return from d in devices
				join p in mRepository.GetQueryable<GpsDeviceProvider>().AsNoTracking() on d.ProviderId equals (int)p.Id into providers
				from p in providers.DefaultIfEmpty()
				join t in mRepository.GetQueryable<GpsDeviceType>().AsNoTracking() on d.TypeId equals (int?)t.Id into types
				from t in types.DefaultIfEmpty()
				join s in mRepository.GetQueryable<GpsDeviceStateData>().AsNoTracking() on d.Id equals s.GpsDeviceId into states
				from s in states.DefaultIfEmpty()
				join m in mRepository.GetQueryable<GpsDeviceMapState>().AsNoTracking() on d.Id equals m.GpsDeviceId into mapStates
				from m in mapStates.DefaultIfEmpty()
				join fa in mFleetAssets.AssetsByDevice(companyId) on (int?)d.Id equals (int?)fa.GpsDeviceId into assetRows
				from fa in assetRows.DefaultIfEmpty()
				select new Row
				{
					Id = d.Id,
					Name = d.Name,
					SerialNumber = d.SerialNumber,
					ProviderId = d.ProviderId,
					ProviderName = p == null ? null : p.Name,
					TypeName = t == null ? null : t.Name,
					HasMapState = m != null,
					MapStatusId = m == null ? (short)0 : m.StatusId,
					WarningFlags = m == null ? (GpsDeviceWarning)0 : m.WarningFlags,
					HasStateData = s != null,
					Data = s == null ? null : s.Data,
					LastCommunicationDate = s == null ? null : s.LastCommunicationDeviceDate,
					LastLocationDate = s == null ? null : s.LastLocationDeviceDate,
					FirstLocationDate = s == null ? null : s.FirstLocationDeviceDate,
					AssetId = fa == null ? null : (int?)fa.AssetId,
					AssetCode = fa == null ? null : fa.AssetCode,
					AssetYear = fa == null ? null : fa.Year,
					AssetMake = fa == null ? null : fa.Make,
					AssetModel = fa == null ? null : fa.Model,
					OrgUnitId = fa == null ? null : fa.OrgUnitId,
					OrgUnitName = fa == null ? null : fa.OrgUnitName,
				};
		}

		private static FleetDeviceDto ToDto(Row r)
		{
			var state = DeviceStateData.Parse(r.Data);
			var battery = state.Battery?.Value;
			return new FleetDeviceDto
			{
				Id = r.Id,
				Name = string.IsNullOrWhiteSpace(r.Name) ? r.SerialNumber : r.Name,
				SerialNumber = r.SerialNumber,
				ProviderId = r.ProviderId,
				ProviderName = r.ProviderName,
				TypeName = r.TypeName,
				IsMobile = r.ProviderId == GpsDeviceProvider.Mobile,
				OnMap = r.HasMapState && r.MapStatusId == GpsDeviceMapStatus.Visible,
				HasStateData = r.HasStateData,
				LastCommunicationDate = r.LastCommunicationDate,
				LastLocationDate = r.LastLocationDate,
				FirstLocationDate = r.FirstLocationDate,
				OdometerMeters = state.Odometer?.Value,
				// The phone reports a fraction (0.85); a value above 1 is taken as already a percentage.
				BatteryPercent = battery == null ? null : (int)Math.Round(battery.Value <= 1 ? battery.Value * 100 : battery.Value, MidpointRounding.AwayFromZero),
				BatteryVoltage = state.BatteryVoltage?.Value,
				FuelLevelPercent = state.FuelLevel?.Value,
				EngineFault = state.EngineFault?.Value ?? false,
				EngineSeconds = state.EngineHours?.Value,
				AssetId = r.AssetId,
				AssetCode = r.AssetCode,
				AssetName = FleetAssetRow.NameOf(r.AssetYear, r.AssetMake, r.AssetModel),
				OrgUnitId = r.OrgUnitId,
				OrgUnitName = r.OrgUnitName,
				WarningFlags = (short)r.WarningFlags,
			};
		}

		private sealed class Row
		{
			public int Id { get; set; }
			public string? Name { get; set; }
			public string SerialNumber { get; set; } = default!;
			public int ProviderId { get; set; }
			public string? ProviderName { get; set; }
			public string? TypeName { get; set; }
			public bool HasMapState { get; set; }
			public short MapStatusId { get; set; }
			public GpsDeviceWarning WarningFlags { get; set; }
			public bool HasStateData { get; set; }
			public string? Data { get; set; }
			public DateTime? LastCommunicationDate { get; set; }
			public DateTime? LastLocationDate { get; set; }
			public DateTime? FirstLocationDate { get; set; }
			public int? AssetId { get; set; }
			public string? AssetCode { get; set; }
			public short? AssetYear { get; set; }
			public string? AssetMake { get; set; }
			public string? AssetModel { get; set; }
			public int? OrgUnitId { get; set; }
			public string? OrgUnitName { get; set; }
		}
	}
}
