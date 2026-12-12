using api_server.Medias;
using db_model.Companies;
using db_model.Gps;
using db_model.Map;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.CompanyMap
{
	public enum CompanyMapDetailsOutcome { Ok, Forbidden, CompanyUnavailable, NotFound }

	public sealed record CompanyMapDetailsResult<T>(CompanyMapDetailsOutcome Outcome, T? Value) where T : class;

	public interface ICompanyMapDetailsService
	{
		const int MaxBatch = 50;

		/// <summary>Details of a device on the caller's company map: a fleet device of the company, or the phone of one of its users.</summary>
		Task<CompanyMapDetailsResult<CompanyMapDeviceDetailsDto>> GetDeviceAsync(int currentUserId, int companyId, int deviceId, CancellationToken cancellationToken);

		/// <summary>
		/// The details of several devices at once (the side list of the map loads the cards on screen). Ids that are not on the caller's
		/// map (another company, unknown, inactive) are left out of the answer, never reported. At most <see cref="MaxBatch"/> ids.
		/// </summary>
		Task<CompanyMapDetailsResult<List<CompanyMapDeviceDetailsDto>>> GetDevicesAsync(int currentUserId, int companyId, IReadOnlyCollection<int> deviceIds, CancellationToken cancellationToken);

		/// <summary>Details of an Active user of the caller's company.</summary>
		Task<CompanyMapDetailsResult<CompanyMapUserDetailsDto>> GetUserAsync(int currentUserId, int companyId, int userId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The details behind a click on the company map (companyMapContext_spec.md): loaded when the panel opens, not part of the
	/// polled context. Same company and caller rules as the context; anything outside the company is a plain 404, never a leak.
	/// </summary>
	public sealed class CompanyMapDetailsService : ICompanyMapDetailsService
	{
		public CompanyMapDetailsService(IRepository repository, MediaUrlResolver mediaUrls)
		{
			mRepository = repository;
			mMediaUrls = mediaUrls;
		}

		public async Task<CompanyMapDetailsResult<CompanyMapDeviceDetailsDto>> GetDeviceAsync(int currentUserId, int companyId, int deviceId, CancellationToken cancellationToken)
		{
			var denied = await checkAccessAsync<CompanyMapDeviceDetailsDto>(currentUserId, companyId, cancellationToken);
			if (denied != null) return denied;

			var device = await mRepository.GetQueryable<GpsDevice>(d => d.Id == deviceId && d.StatusId == GpsDeviceStatus.Active)
				.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (device == null) return notFound<CompanyMapDeviceDetailsDto>();

			// Which devices are on the map: fleet devices of the company, and phones of its Active users.
			User? owner = null;
			if (device.UserId != null)
			{
				owner = await mRepository.GetQueryable<User>(u => u.Id == device.UserId.Value).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			}
			var onMap = device.ProviderId == GpsDeviceProvider.Mobile
				? owner != null && owner.CompanyId == companyId && owner.StatusId == UserStatus.Active
				: device.CompanyId == companyId;
			if (!onMap) return notFound<CompanyMapDeviceDetailsDto>();

			var hidden = await mRepository.GetQueryable<GpsDeviceLocationPrivacy>(p => p.GpsDeviceId == deviceId && p.PrivacyMode == 1).AnyAsync(cancellationToken);
			if (!hidden && owner != null)
			{
				hidden = await mRepository.GetQueryable<UserLocationPrivacy>(p => p.UserId == owner.Id && p.PrivacyMode == 1).AnyAsync(cancellationToken);
			}

			var state = hidden ? null : await mRepository.GetQueryable<GpsDeviceMapState>(s => s.GpsDeviceId == deviceId && s.StatusId == GpsDeviceMapStatus.Visible)
				.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			var stateData = hidden ? null : await mRepository.GetQueryable<GpsDeviceStateData>(s => s.GpsDeviceId == deviceId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			var dto = buildDeviceDto(device, owner, hidden, state, stateData);
			return ok(dto);
		}

		public async Task<CompanyMapDetailsResult<List<CompanyMapDeviceDetailsDto>>> GetDevicesAsync(int currentUserId, int companyId, IReadOnlyCollection<int> deviceIds, CancellationToken cancellationToken)
		{
			var denied = await checkAccessAsync<List<CompanyMapDeviceDetailsDto>>(currentUserId, companyId, cancellationToken);
			if (denied != null) return denied;

			var ids = deviceIds.Distinct().Take(ICompanyMapDetailsService.MaxBatch).ToList();
			var devices = await mRepository.GetQueryable<GpsDevice>(d => ids.Contains(d.Id) && d.StatusId == GpsDeviceStatus.Active)
				.AsNoTracking().ToListAsync(cancellationToken);

			var ownerIds = devices.Where(d => d.UserId != null).Select(d => d.UserId!.Value).Distinct().ToList();
			var owners = ownerIds.Count == 0
				? new Dictionary<int, User>()
				: (await mRepository.GetQueryable<User>(u => ownerIds.Contains(u.Id)).AsNoTracking().ToListAsync(cancellationToken)).ToDictionary(u => u.Id);

			// The same rule as the single device: fleet devices of the company, and phones of its Active users.
			var onMap = devices.Where(d =>
			{
				var owner = d.UserId != null && owners.TryGetValue(d.UserId.Value, out var o) ? o : null;
				return d.ProviderId == GpsDeviceProvider.Mobile
					? owner != null && owner.CompanyId == companyId && owner.StatusId == UserStatus.Active
					: d.CompanyId == companyId;
			}).ToList();
			var mapIds = onMap.Select(d => d.Id).ToList();

			var hiddenDevices = (await mRepository.GetQueryable<GpsDeviceLocationPrivacy>(p => mapIds.Contains(p.GpsDeviceId) && p.PrivacyMode == 1)
				.Select(p => p.GpsDeviceId).ToListAsync(cancellationToken)).ToHashSet();
			var onMapOwnerIds = onMap.Where(d => d.UserId != null).Select(d => d.UserId!.Value).Distinct().ToList();
			var hiddenUsers = onMapOwnerIds.Count == 0
				? new HashSet<int>()
				: (await mRepository.GetQueryable<UserLocationPrivacy>(p => onMapOwnerIds.Contains(p.UserId) && p.PrivacyMode == 1)
					.Select(p => p.UserId).ToListAsync(cancellationToken)).ToHashSet();

			var states = (await mRepository.GetQueryable<GpsDeviceMapState>(s => mapIds.Contains(s.GpsDeviceId) && s.StatusId == GpsDeviceMapStatus.Visible)
				.AsNoTracking().ToListAsync(cancellationToken)).ToDictionary(s => s.GpsDeviceId);
			var stateDatas = (await mRepository.GetQueryable<GpsDeviceStateData>(s => mapIds.Contains(s.GpsDeviceId))
				.AsNoTracking().ToListAsync(cancellationToken)).ToDictionary(s => s.GpsDeviceId);

			var result = new List<CompanyMapDeviceDetailsDto>(onMap.Count);
			foreach (var device in onMap.OrderBy(d => d.Id))
			{
				var owner = device.UserId != null && owners.TryGetValue(device.UserId.Value, out var o) ? o : null;
				var hidden = hiddenDevices.Contains(device.Id) || (owner != null && hiddenUsers.Contains(owner.Id));
				states.TryGetValue(device.Id, out var state);
				stateDatas.TryGetValue(device.Id, out var stateData);
				result.Add(buildDeviceDto(device, owner, hidden, hidden ? null : state, hidden ? null : stateData));
			}
			return ok(result);
		}

		public async Task<CompanyMapDetailsResult<CompanyMapUserDetailsDto>> GetUserAsync(int currentUserId, int companyId, int userId, CancellationToken cancellationToken)
		{
			var denied = await checkAccessAsync<CompanyMapUserDetailsDto>(currentUserId, companyId, cancellationToken);
			if (denied != null) return denied;

			var user = await mRepository.GetQueryable<User>(u => u.Id == userId && u.CompanyId == companyId && u.StatusId == UserStatus.Active)
				.Include(u => u.AvatarImage).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (user == null) return notFound<CompanyMapUserDetailsDto>();

			var deviceIds = await mRepository.GetQueryable<GpsDevice>(d => d.UserId == userId && d.StatusId == GpsDeviceStatus.Active)
				.AsNoTracking().OrderBy(d => d.Id).Select(d => d.Id).ToListAsync(cancellationToken);
			return ok(new CompanyMapUserDetailsDto
			{
				Id = user.Id,
				DisplayName = user.DisplayName,
				AvatarUrl = avatarUrlOf(user),
				Phone = user.Phone,
				Email = user.Email,
				DeviceIds = deviceIds
			});
		}

		/// <summary>Null when the caller may look; otherwise the result to return. The same two checks as the context.</summary>
		private async Task<CompanyMapDetailsResult<T>?> checkAccessAsync<T>(int currentUserId, int companyId, CancellationToken cancellationToken) where T : class
		{
			var companyOk = await mRepository.GetQueryable<Company>(c => c.Id == companyId && c.StatusId == CompanyStatus.Active && c.KindId == CompanyKind.Account)
				.AnyAsync(cancellationToken);
			if (!companyOk) return new(CompanyMapDetailsOutcome.CompanyUnavailable, null);

			var callerOk = await mRepository.GetQueryable<User>(u => u.Id == currentUserId && u.CompanyId == companyId && u.StatusId == UserStatus.Active)
				.AnyAsync(cancellationToken);
			return callerOk ? null : new(CompanyMapDetailsOutcome.Forbidden, null);
		}

		/// <summary>The details of one device. A hidden device gets its identity only (`state` and `stateData` are then null).</summary>
		private static CompanyMapDeviceDetailsDto buildDeviceDto(GpsDevice device, User? owner, bool hidden, GpsDeviceMapState? state, GpsDeviceStateData? stateData)
		{
			var dto = new CompanyMapDeviceDetailsDto
			{
				Id = device.Id,
				Name = device.Name,
				SerialNumber = device.SerialNumber,
				AssetTypeId = device.AssetTypeId,
				TypeId = device.TypeId,
				ProviderId = device.ProviderId,
				UserId = device.UserId,
				UserDisplayName = owner?.DisplayName,
				IsHidden = hidden
			};
			if (hidden) return dto;

			var parameters = DeviceStateData.Parse(stateData?.Data);
			if (state != null)
			{
				dto.Latitude = state.Location.Y;
				dto.Longitude = state.Location.X;
				dto.Speed = state.Speed;
				dto.Dir = state.Dir;
				dto.ActivityStatusId = state.ActivityStatusId;
				dto.ActivitySince = parameters.ActivityStatus?.Since;
				dto.WarningFlags = (short)state.WarningFlags;
				dto.LocationAccuracyId = state.LocationAccuracyId;
				dto.LatestUpdate = state.LatestUpdate;
			}
			dto.LastCommunicationAt = stateData?.LastCommunicationDeviceDate;
			dto.LastLocationAt = stateData?.LastLocationDeviceDate;
			dto.Sensors = sensorsOf(parameters, device.ProviderId);
			return dto;
		}

		internal static MapDeviceSensorsDto? sensorsOf(DeviceStateData p, int providerId)
		{
			var geotab = providerId == GpsDeviceProvider.Geotab;
			var sensors = new MapDeviceSensorsDto
			{
				Ignition = p.Ignition == null ? null : new(p.Ignition.Value > 0.5 ? 1 : 0, p.Ignition.At),
				BatteryVoltage = p.BatteryVoltage == null ? null : new(p.BatteryVoltage.Value, p.BatteryVoltage.At),
				PhoneBatteryPercent = p.Battery == null ? null : new(p.Battery.Value <= 1 ? p.Battery.Value * 100 : p.Battery.Value, p.Battery.At),
				Charging = p.Charging == null ? null : new(p.Charging.Value ? 1 : 0, p.Charging.At),
				FuelLevelPercent = p.FuelLevel == null ? null : new(p.FuelLevel.Value, p.FuelLevel.At),
				OdometerKm = geotab && p.Odometer != null ? new(p.Odometer.Value / 1000.0, p.Odometer.At) : null,
				EngineHours = geotab && p.EngineHours != null ? new(p.EngineHours.Value / 3600.0, p.EngineHours.At) : null,
				SeatBeltUnbuckled = p.SeatBelt == null || p.SeatBelt.Value < 0 ? null : new(p.SeatBelt.Value > 0 ? 1 : 0, p.SeatBelt.At),
				AltitudeM = p.Altitude == null ? null : new(p.Altitude.Value, p.Altitude.At)
			};
			var any = sensors.Ignition != null || sensors.BatteryVoltage != null || sensors.PhoneBatteryPercent != null || sensors.Charging != null
				|| sensors.FuelLevelPercent != null || sensors.OdometerKm != null || sensors.EngineHours != null || sensors.SeatBeltUnbuckled != null || sensors.AltitudeM != null;
			return any ? sensors : null;
		}

		private string? avatarUrlOf(User user)
		{
			if (user.AvatarImage == null) return null;
			var dto = new UploadedMediaDto(user.AvatarImage);
			mMediaUrls.ApplyAbsoluteUrl(dto);
			return string.IsNullOrEmpty(dto.PreviewUrl) ? dto.Url : dto.PreviewUrl;
		}

		private static CompanyMapDetailsResult<T> ok<T>(T value) where T : class => new(CompanyMapDetailsOutcome.Ok, value);
		private static CompanyMapDetailsResult<T> notFound<T>() where T : class => new(CompanyMapDetailsOutcome.NotFound, null);

		private readonly IRepository mRepository;
		private readonly MediaUrlResolver mMediaUrls;
	}
}
