using api_server.CompanyMap;
using db_model.Map;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.MapWeather
{
	public enum RoadOutcome
	{
		Done,
		/// <summary>The caller is not an active user of the company (403, as the company map).</summary>
		Forbidden,
		/// <summary>The company is not an active Account company (410, as the company map).</summary>
		CompanyUnavailable,
		/// <summary>The Road Risk key is not configured (503).</summary>
		NotConfigured,
	}

	public sealed record RoadResult(RoadOutcome Outcome, MapWeatherRoadDto? Value = null);

	public interface IRoadConditionService
	{
		/// <summary>The road state at the current position of every visible device of the caller's company (hidden devices are left out completely).</summary>
		Task<RoadResult> GetRoadAsync(int currentUserId, int companyId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Road conditions at the company's vehicles (companyMapWeather_spec.md section 4.5). The company check, the device set and the privacy rules are the company map's
	/// (<see cref="CompanyMapDeviceSetReader"/>); the positions are read here, never sent by the client; the provider calls and their cache are <see cref="RoadConditionCache"/>.
	/// </summary>
	public sealed class RoadConditionService : IRoadConditionService
	{
		public RoadConditionService(IRepository repository, RoadConditionCache cache, MapWeatherOptions options)
		{
			mRepository = repository;
			mCache = cache;
			mOptions = options;
		}

		public async Task<RoadResult> GetRoadAsync(int currentUserId, int companyId, CancellationToken cancellationToken)
		{
			var access = await CompanyMapDeviceSetReader.CheckAccessAsync(mRepository, currentUserId, companyId, cancellationToken);
			if (access == CompanyMapAccess.CompanyUnavailable) return new(RoadOutcome.CompanyUnavailable);
			if (access == CompanyMapAccess.Forbidden) return new(RoadOutcome.Forbidden);
			if (mOptions.ResolveRoadRiskApiKey() == null) return new(RoadOutcome.NotConfigured);

			var memberIds = await CompanyMapDeviceSetReader.ReadMemberIdsAsync(mRepository, companyId, cancellationToken);
			var deviceSet = await CompanyMapDeviceSetReader.ReadAsync(mRepository, companyId, memberIds, cancellationToken);
			// A hidden (private) device is left out before anything else: its road state would reveal where it is.
			var shownIds = deviceSet.ActiveDeviceIds.Where(id => !deviceSet.HiddenDeviceIds.Contains(id)).ToList();
			var positions = await mRepository.GetQueryable<GpsDeviceMapState>(s => shownIds.Contains(s.GpsDeviceId) && s.StatusId == GpsDeviceMapStatus.Visible)
				.AsNoTracking()
				.Select(s => new { s.GpsDeviceId, s.Location })
				.ToListAsync(cancellationToken);
			var devices = positions
				.Where(p => p.Location != null && !p.Location.IsEmpty)
				.Select(p => new RoadDevicePosition(p.GpsDeviceId, p.Location.Y, p.Location.X))
				.OrderBy(p => p.DeviceId)
				.ToList();

			var readings = await mCache.GetAsync(devices, cancellationToken);
			return new(RoadOutcome.Done, new MapWeatherRoadDto { Items = readings.Select(toDto).ToList() });
		}

		private static MapWeatherRoadItemDto toDto(RoadDeviceReading r) => new()
		{
			DeviceId = r.DeviceId,
			Time = r.Reading.Time,
			Latitude = r.Latitude,
			Longitude = r.Longitude,
			RoadState = r.Reading.RoadState,
			RoadTempC = r.Reading.RoadTempC,
			AirTempC = r.Reading.AirTempC,
			PrecipitationMmH = r.Reading.PrecipitationMmH,
			WindMs = r.Reading.WindMs,
			Alerts = r.Reading.Alerts.Select(a => new MapWeatherAlertDto { Event = a.Event, Level = a.Level, Sender = a.Sender }).ToList(),
		};

		private readonly IRepository mRepository;
		private readonly RoadConditionCache mCache;
		private readonly MapWeatherOptions mOptions;
	}
}
