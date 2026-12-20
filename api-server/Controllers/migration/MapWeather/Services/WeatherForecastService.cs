using api_server.CompanyMap;
using db_model.Contacts;
using db_model.Map;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.MapWeather
{
	public enum WeatherForecastRequestOutcome
	{
		Done,
		/// <summary>The caller is not an active user of the company (403, as the company map).</summary>
		Forbidden,
		/// <summary>The company is not an active Account company (410, as the company map).</summary>
		CompanyUnavailable,
		/// <summary>The device is not one of the company's shown devices: unknown, foreign, not Active, hidden (private) or without a position. All the same answer (404), so a hidden device is not revealed.</summary>
		DeviceNotFound,
		/// <summary>The company has no stored coordinates (404 NoCompanyLocation; the portal asks again with the map centre).</summary>
		NoCompanyLocation,
		/// <summary>No One Call key is configured (503).</summary>
		NotConfigured,
		/// <summary>The provider refused the key: the account has no One Call subscription (503 ForecastNotSubscribed).</summary>
		NotSubscribed,
		/// <summary>The provider failed (502).</summary>
		ProviderFailed,
	}

	public sealed record WeatherForecastResult(WeatherForecastRequestOutcome Outcome, MapWeatherForecastDto? Value = null);

	public interface IWeatherForecastService
	{
		/// <summary>The forecast at coordinates (a search result or the map centre).</summary>
		Task<WeatherForecastResult> ForPointAsync(int currentUserId, int companyId, double latitude, double longitude, CancellationToken cancellationToken);

		/// <summary>The forecast at the current position of one device of the caller's company; the server reads the position, a hidden or foreign device is 404.</summary>
		Task<WeatherForecastResult> ForDeviceAsync(int currentUserId, int companyId, int deviceId, CancellationToken cancellationToken);

		/// <summary>The forecast at the company's stored address ("All assets" of the Pro view).</summary>
		Task<WeatherForecastResult> ForCompanyAsync(int currentUserId, int companyId, CancellationToken cancellationToken);
	}

	/// <summary>Where a company is, for "All assets": the stored coordinates of one of its addresses (<see cref="CompanyLocationForecastLocation"/>), or null.</summary>
	public interface ICompanyForecastLocation
	{
		Task<(double Latitude, double Longitude)?> ReadAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>The company's best address for a lookup when it has no coordinates: job sites first, then the lowest id, skipping addresses without any text. Null when there is none.</summary>
		Task<CompanyAddress?> ReadBestAddressAsync(int companyId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The company's address coordinates (<c>crm_company_location</c>): the first job site that has them, else the first address that has them (lowest id). Null when no address has
	/// coordinates, so "All assets" answers 404 NoCompanyLocation and the portal uses the map centre. Nothing fills the columns yet: by hand today, from geocoding later.
	/// </summary>
	public sealed class CompanyLocationForecastLocation(IRepository repository) : ICompanyForecastLocation
	{
		public async Task<(double Latitude, double Longitude)?> ReadAsync(int companyId, CancellationToken cancellationToken)
		{
			var place = await repository.GetQueryable<CompanyLocation>(l => l.CompanyId == companyId && l.Latitude != null && l.Longitude != null)
				.AsNoTracking().OrderByDescending(l => l.IsJobSite).ThenBy(l => l.Id)
				.Select(l => new { Latitude = l.Latitude!.Value, Longitude = l.Longitude!.Value }).FirstOrDefaultAsync(cancellationToken);
			// Hand-filled values may be wrong: a place outside the valid range is treated as no place instead of reaching the provider.
			return place is { Latitude: >= -90 and <= 90, Longitude: >= -180 and <= 180 } ? (place.Latitude, place.Longitude) : null;
		}

		public async Task<CompanyAddress?> ReadBestAddressAsync(int companyId, CancellationToken cancellationToken)
		{
			var rows = await repository.GetQueryable<CompanyLocation>(l => l.CompanyId == companyId)
				.AsNoTracking().OrderByDescending(l => l.IsJobSite).ThenBy(l => l.Id)
				.Select(l => new { l.Street, l.City, l.State, l.Zip }).ToListAsync(cancellationToken);
			// The stored address has no country column: the country stays null.
			return rows.Select(r => new CompanyAddress(r.Street, r.City, r.State, r.Zip, null)).FirstOrDefault(a => a.HasText);
		}
	}

	/// <summary>
	/// The forecast endpoints (companyMapWeather_v2_plan.md S3). The company check, the device set and the privacy rules are the company map's (<see cref="CompanyMapDeviceSetReader"/>);
	/// the device position is read here and never sent by the client; the provider calls and their cache are <see cref="WeatherForecastCache"/>.
	/// </summary>
	public sealed class WeatherForecastService : IWeatherForecastService
	{
		public WeatherForecastService(IRepository repository, WeatherForecastCache cache, ICompanyForecastLocation companyLocation, CompanyAddressPlaceCache addressPlaces)
		{
			mRepository = repository;
			mCache = cache;
			mCompanyLocation = companyLocation;
			mAddressPlaces = addressPlaces;
		}

		public async Task<WeatherForecastResult> ForPointAsync(int currentUserId, int companyId, double latitude, double longitude, CancellationToken cancellationToken)
		{
			if (await deniedAsync(currentUserId, companyId, cancellationToken) is { } denied) return denied;
			return await lookupAsync(latitude, longitude, cancellationToken);
		}

		public async Task<WeatherForecastResult> ForDeviceAsync(int currentUserId, int companyId, int deviceId, CancellationToken cancellationToken)
		{
			if (await deniedAsync(currentUserId, companyId, cancellationToken) is { } denied) return denied;

			var memberIds = await CompanyMapDeviceSetReader.ReadMemberIdsAsync(mRepository, companyId, cancellationToken);
			var deviceSet = await CompanyMapDeviceSetReader.ReadAsync(mRepository, companyId, memberIds, cancellationToken);
			// A foreign, inactive or hidden device is the same 404 as an unknown one: its position must not be revealed, not even by the weather there.
			if (!deviceSet.ActiveDeviceIds.Contains(deviceId) || deviceSet.HiddenDeviceIds.Contains(deviceId)) return new(WeatherForecastRequestOutcome.DeviceNotFound);

			var location = await mRepository.GetQueryable<GpsDeviceMapState>(s => s.GpsDeviceId == deviceId && s.StatusId == GpsDeviceMapStatus.Visible)
				.AsNoTracking().Select(s => s.Location).FirstOrDefaultAsync(cancellationToken);
			if (location == null || location.IsEmpty) return new(WeatherForecastRequestOutcome.DeviceNotFound);
			return await lookupAsync(location.Y, location.X, cancellationToken);
		}

		public async Task<WeatherForecastResult> ForCompanyAsync(int currentUserId, int companyId, CancellationToken cancellationToken)
		{
			if (await deniedAsync(currentUserId, companyId, cancellationToken) is { } denied) return denied;
			// Stored coordinates first. Without them the best address is looked up (a failure or no result is the same 404); the result is not written back.
			var place = await mCompanyLocation.ReadAsync(companyId, cancellationToken);
			if (place == null)
			{
				var address = await mCompanyLocation.ReadBestAddressAsync(companyId, cancellationToken);
				if (address != null) place = await mAddressPlaces.GetAsync(companyId, address, cancellationToken);
			}
			if (place == null) return new(WeatherForecastRequestOutcome.NoCompanyLocation);
			return await lookupAsync(place.Value.Latitude, place.Value.Longitude, cancellationToken);
		}

		private async Task<WeatherForecastResult?> deniedAsync(int currentUserId, int companyId, CancellationToken cancellationToken)
		{
			var access = await CompanyMapDeviceSetReader.CheckAccessAsync(mRepository, currentUserId, companyId, cancellationToken);
			return access switch
			{
				CompanyMapAccess.CompanyUnavailable => new(WeatherForecastRequestOutcome.CompanyUnavailable),
				CompanyMapAccess.Forbidden => new(WeatherForecastRequestOutcome.Forbidden),
				_ => null,
			};
		}

		private async Task<WeatherForecastResult> lookupAsync(double latitude, double longitude, CancellationToken cancellationToken)
		{
			var lookup = await mCache.GetAsync(latitude, longitude, cancellationToken);
			return lookup.Outcome switch
			{
				WeatherForecastOutcome.Done => new(WeatherForecastRequestOutcome.Done, lookup.Value),
				WeatherForecastOutcome.NotConfigured => new(WeatherForecastRequestOutcome.NotConfigured),
				WeatherForecastOutcome.NotSubscribed => new(WeatherForecastRequestOutcome.NotSubscribed),
				_ => new(WeatherForecastRequestOutcome.ProviderFailed),
			};
		}

		private readonly IRepository mRepository;
		private readonly WeatherForecastCache mCache;
		private readonly ICompanyForecastLocation mCompanyLocation;
		private readonly CompanyAddressPlaceCache mAddressPlaces;
	}
}
