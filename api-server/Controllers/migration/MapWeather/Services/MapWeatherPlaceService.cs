using db_model.MapWeather;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.MapWeather
{
	public enum MapWeatherPlaceOutcome
	{
		Done,
		/// <summary>An empty or too long name, a coordinate or zoom out of range or not a number, a missing field (400).</summary>
		Invalid,
		/// <summary>The caller already has a place of that name in this company, ignoring case (409).</summary>
		NameTaken,
		/// <summary>The caller already has <see cref="MapWeatherPlaceLimits.MaxPlacesPerUser"/> places (409).</summary>
		LimitReached,
		/// <summary>No such place, or it is somebody else's: the same answer for both (404).</summary>
		NotFound,
	}

	public sealed record MapWeatherPlaceResult(MapWeatherPlaceOutcome Outcome, MapWeatherPlaceDto? Value = null, string? Detail = null);

	/// <summary>The caller's saved places. Every call is scoped to the user and company of the token; nothing here talks to a provider.</summary>
	public interface IMapWeatherPlaceService
	{
		Task<List<MapWeatherPlaceDto>> ListAsync(int userId, int companyId, CancellationToken cancellationToken);
		Task<MapWeatherPlaceResult> CreateAsync(int userId, int companyId, MapWeatherPlaceCreateRequest request, CancellationToken cancellationToken);
		Task<MapWeatherPlaceResult> RenameAsync(int userId, int companyId, int placeId, MapWeatherPlaceRenameRequest request, CancellationToken cancellationToken);
		Task<MapWeatherPlaceOutcome> DeleteAsync(int userId, int companyId, int placeId, CancellationToken cancellationToken);
	}

	public sealed class MapWeatherPlaceService(IRepository repository, TimeProvider time) : IMapWeatherPlaceService
	{
		public const string NameIndex = "UX_map_weather_place_user_company_name";

		public async Task<List<MapWeatherPlaceDto>> ListAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			// The Name column compares case-insensitively, so ORDER BY Name is the case-insensitive order.
			var rows = await repository.GetQueryable<MapWeatherPlace>(p => p.UserId == userId && p.CompanyId == companyId)
				.AsNoTracking().OrderBy(p => p.Name).ThenBy(p => p.Id).ToListAsync(cancellationToken);
			return rows.Select(toDto).ToList();
		}

		public async Task<MapWeatherPlaceResult> CreateAsync(int userId, int companyId, MapWeatherPlaceCreateRequest request, CancellationToken cancellationToken)
		{
			var name = CleanName(request.Name);
			if (name == null) return invalid("The name must be 1 to " + MapWeatherPlaceLimits.MaxNameLength + " characters.");
			if (request.Latitude is not { } latitude || !double.IsFinite(latitude) || latitude is < -90 or > 90) return invalid("The latitude must be a number from -90 to 90.");
			if (request.Longitude is not { } longitude || !double.IsFinite(longitude) || longitude is < -180 or > 180) return invalid("The longitude must be a number from -180 to 180.");
			if (request.Zoom is { } zoom && (!double.IsFinite(zoom) || zoom is < 0 or > MapWeatherPlaceLimits.MaxZoom)) return invalid("The zoom must be a number from 0 to " + MapWeatherPlaceLimits.MaxZoom + ".");

			var mine = repository.GetQueryable<MapWeatherPlace>(p => p.UserId == userId && p.CompanyId == companyId);
			if (await mine.AnyAsync(p => p.Name == name, cancellationToken)) return new(MapWeatherPlaceOutcome.NameTaken);
			if (await mine.CountAsync(cancellationToken) >= MapWeatherPlaceLimits.MaxPlacesPerUser) return new(MapWeatherPlaceOutcome.LimitReached);

			var row = new MapWeatherPlace
			{
				UserId = userId,
				CompanyId = companyId,
				Name = name,
				Latitude = latitude,
				Longitude = longitude,
				Zoom = request.Zoom,
				CreationDate = time.GetUtcNow().UtcDateTime,
			};
			repository.Create(row);
			try
			{
				await repository.SaveAsync(cancellationToken);
			}
			catch (DbUpdateException ex) when (isNameClash(ex))
			{
				// Two saves of the same name at once: the unique index decides.
				return new(MapWeatherPlaceOutcome.NameTaken);
			}
			return new(MapWeatherPlaceOutcome.Done, toDto(row));
		}

		public async Task<MapWeatherPlaceResult> RenameAsync(int userId, int companyId, int placeId, MapWeatherPlaceRenameRequest request, CancellationToken cancellationToken)
		{
			var row = await repository.GetQueryable<MapWeatherPlace>(p => p.Id == placeId && p.UserId == userId && p.CompanyId == companyId).FirstOrDefaultAsync(cancellationToken);
			if (row == null) return new(MapWeatherPlaceOutcome.NotFound);
			var name = CleanName(request.Name);
			if (name == null) return invalid("The name must be 1 to " + MapWeatherPlaceLimits.MaxNameLength + " characters.");
			if (await repository.GetQueryable<MapWeatherPlace>(p => p.UserId == userId && p.CompanyId == companyId && p.Id != placeId && p.Name == name).AnyAsync(cancellationToken))
			{
				return new(MapWeatherPlaceOutcome.NameTaken);
			}
			row.Name = name;
			try
			{
				await repository.SaveAsync(cancellationToken);
			}
			catch (DbUpdateException ex) when (isNameClash(ex))
			{
				return new(MapWeatherPlaceOutcome.NameTaken);
			}
			return new(MapWeatherPlaceOutcome.Done, toDto(row));
		}

		public async Task<MapWeatherPlaceOutcome> DeleteAsync(int userId, int companyId, int placeId, CancellationToken cancellationToken)
		{
			var row = await repository.GetQueryable<MapWeatherPlace>(p => p.Id == placeId && p.UserId == userId && p.CompanyId == companyId).FirstOrDefaultAsync(cancellationToken);
			if (row == null) return MapWeatherPlaceOutcome.NotFound;
			repository.Delete(row);
			await repository.SaveAsync(cancellationToken);
			return MapWeatherPlaceOutcome.Done;
		}

		/// <summary>The trimmed name, or null when it is empty or longer than the limit.</summary>
		public static string? CleanName(string? name)
		{
			var trimmed = name?.Trim();
			return string.IsNullOrEmpty(trimmed) || trimmed.Length > MapWeatherPlaceLimits.MaxNameLength ? null : trimmed;
		}

		private static MapWeatherPlaceResult invalid(string detail) => new(MapWeatherPlaceOutcome.Invalid, Detail: detail);

		private static bool isNameClash(DbUpdateException ex) => ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: NameIndex };

		private static MapWeatherPlaceDto toDto(MapWeatherPlace p) => new()
		{
			Id = p.Id, Name = p.Name, Latitude = p.Latitude, Longitude = p.Longitude, Zoom = p.Zoom, CreationDate = p.CreationDate,
		};
	}
}
