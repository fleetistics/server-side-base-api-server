using api_server.Geocoding;
using exs.Geocoding;

namespace api_server.Geocoding
{
	/// <summary>Why a lookup gave no answer. A place that is not found is not an outcome: it is a normal answer.</summary>
	public enum GeocodingOutcome
	{
		Done,
		/// <summary>Every provider that was eligible for the request failed (timeout, rate limit, error): the answer is not known. 503 <c>GeocodingUnavailable</c>.</summary>
		Unavailable,
	}

	public sealed record GeocodingResult<T>(GeocodingOutcome Outcome, T? Value = default)
	{
		public static GeocodingResult<T> Ok(T value) => new(GeocodingOutcome.Done, value);
		public static GeocodingResult<T> Fail(GeocodingOutcome outcome) => new(outcome);
	}

	public interface IGeocodingService
	{
		/// <summary>Done with an empty <c>Place</c> when there is no address at the point; Unavailable when every eligible provider failed.</summary>
		Task<GeocodingResult<GeoReverseDto>> ReverseAsync(GeocodingReverseQuery query, CancellationToken cancellationToken);

		/// <summary>Done with an empty list when nothing matches; Unavailable when every eligible provider failed.</summary>
		Task<GeocodingResult<GeoSearchDto>> SearchAsync(GeocodingSearchQuery query, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Turns the validated query of the endpoints into a library request and the library's answer into DTOs. The routing, the chain, the caches and the
	/// breakers are all in <see cref="IGeocoder"/> (exs.geocoding). The lookups hold no company data, so nothing here depends on the caller.
	/// </summary>
	public sealed class GeocodingService : IGeocodingService
	{
		private readonly IGeocoder mGeocoder;

		public GeocodingService(IGeocoder geocoder)
		{
			mGeocoder = geocoder;
		}

		public async Task<GeocodingResult<GeoReverseDto>> ReverseAsync(GeocodingReverseQuery query, CancellationToken cancellationToken)
		{
			var result = await mGeocoder.ReverseAsync(new GeoReverseRequest
			{
				Latitude = query.Lat!.Value,
				Longitude = query.Lon!.Value,
				Language = query.Language ?? "en",
			}, cancellationToken);
			return result.Status switch
			{
				GeoResultStatus.Found => GeocodingResult<GeoReverseDto>.Ok(new GeoReverseDto { Place = new GeoPlaceDto(result.Place!) }),
				GeoResultStatus.NotFound => GeocodingResult<GeoReverseDto>.Ok(new GeoReverseDto()),
				_ => GeocodingResult<GeoReverseDto>.Fail(GeocodingOutcome.Unavailable),
			};
		}

		public async Task<GeocodingResult<GeoSearchDto>> SearchAsync(GeocodingSearchQuery query, CancellationToken cancellationToken)
		{
			GeocodingSearchQuery.TryParseCountries(query.Countries, out var countries);
			var request = new GeoSearchRequest
			{
				Query = string.IsNullOrWhiteSpace(query.Q) ? null : query.Q.Trim(),
				Street = Trimmed(query.Street),
				City = Trimmed(query.City),
				State = Trimmed(query.State),
				PostalCode = Trimmed(query.PostalCode),
				Country = Trimmed(query.Country),
				Mode = query.Autocomplete ? GeoSearchMode.Autocomplete : GeoSearchMode.Full,
				Countries = countries,
				Near = GeocodingSearchQuery.TryParseNear(query.Near, out var near) ? near : null,
				Bounds = GeocodingSearchQuery.TryParseBounds(query.Bounds, out var bounds) ? bounds : null,
				Limit = query.Limit ?? GeocodingSearchQuery.DefaultLimit,
				Language = query.Language ?? "en",
			};
			var result = await mGeocoder.SearchAsync(request, cancellationToken);
			return result.Status switch
			{
				GeoResultStatus.Found => GeocodingResult<GeoSearchDto>.Ok(new GeoSearchDto
				{
					Places = result.Places.Select(p => new GeoPlaceDto(p)).ToList(),
					Limited = result.Limited?.ToList(),
				}),
				GeoResultStatus.NotFound => GeocodingResult<GeoSearchDto>.Ok(new GeoSearchDto()),
				_ => GeocodingResult<GeoSearchDto>.Fail(GeocodingOutcome.Unavailable),
			};
		}

		private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
	}
}
