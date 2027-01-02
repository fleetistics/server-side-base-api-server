using api_server.Controllers.Contacts.Services;
using api_server.Geocoding;
using db_model.Geocoding;
using exs.Geocoding;

namespace api_server.CompanyMap
{
	public interface ICompanyMapCustomerService
	{
		Task<MapCustomerLocationsDto> ListAsync(int companyId, int userId, CancellationToken cancellationToken);
		/// <summary>Looks up the addresses of the given locations the caller sees, one after the other. Nothing is stored in the company's data.</summary>
		Task<MapLocateDto> LocateAsync(int companyId, int userId, IReadOnlyCollection<int> locationIds, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The Customer Locations layer: the Active companies the caller sees in Contacts. Coordinates found here are answered, never written into
	/// CompanyLocation (storing a provider's results is open, geocoding_spec.md open point 7). An address is never logged.
	/// </summary>
	public sealed class CompanyMapCustomerService(ICompanyMapPlacesService places, IGeocodingService geocoding, NotFoundAddresses notFound) : ICompanyMapCustomerService
	{
		public const int MaxCompanies = 2000;
		public const int MaxLocate = 25;
		private static readonly string[] FineEnough = ["House", "Street", "Locality", "PostalCode"];

		public async Task<MapCustomerLocationsDto> ListAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var rows = await places.CustomerPlacesAsync(companyId, userId, MaxCompanies + 1, cancellationToken);
			var limited = rows.Count > MaxCompanies;
			if (limited) rows.RemoveAt(MaxCompanies);
			foreach (var row in rows)
			{
				row.CanLocate = row.Latitude == null && (!string.IsNullOrWhiteSpace(row.City) || !string.IsNullOrWhiteSpace(row.Zip));
				row.NotFound = row.CanLocate && notFound.Contains(row.Street, row.City, row.State, row.Zip);
			}
			return new MapCustomerLocationsDto { Items = rows, IsLimited = limited };
		}

		public async Task<MapLocateDto> LocateAsync(int companyId, int userId, IReadOnlyCollection<int> locationIds, CancellationToken cancellationToken)
		{
			var locations = await places.VisibleLocationsAsync(companyId, userId, locationIds.Distinct().Take(MaxLocate).ToList(), cancellationToken);
			var answer = new MapLocateDto();
			var unavailable = false;
			foreach (var l in locations)
			{
				if (l.Latitude != null || (string.IsNullOrWhiteSpace(l.City) && string.IsNullOrWhiteSpace(l.Zip))) continue;
				var row = new MapLocatedDto { LocationId = l.Id, Status = MapLocateStatus.NotFound };
				answer.Items.Add(row);
				if (notFound.Contains(l.Street, l.City, l.State, l.Zip)) continue;
				if (unavailable)
				{
					row.Status = MapLocateStatus.NotAnswered;
					continue;
				}
				var result = await geocoding.SearchAsync(new GeocodingSearchQuery { Street = Part(l.Street), City = Part(l.City), State = Part(l.State), PostalCode = Part(l.Zip), Limit = 1 }, cancellationToken);
				if (result.Outcome != GeocodingOutcome.Done)
				{
					unavailable = true;
					row.Status = MapLocateStatus.NotAnswered;
					continue;
				}
				var place = result.Value!.Places.FirstOrDefault();
				if (place == null || !FineEnough.Contains(place.Precision))
				{
					notFound.Add(l.Street, l.City, l.State, l.Zip);
					continue;
				}
				row.Status = MapLocateStatus.Found;
				row.Latitude = place.Latitude;
				row.Longitude = place.Longitude;
				row.Precision = place.Precision;
			}
			return answer;
		}

		private static string? Part(string? text)
		{
			var value = text?.Trim();
			if (string.IsNullOrEmpty(value)) return null;
			return value.Length <= GeocodingLimits.QueryText ? value : value[..GeocodingLimits.QueryText];
		}
	}
}
