using System.ComponentModel.DataAnnotations;
using System.Globalization;
using db_model.Geocoding;
using exs.Geocoding;

namespace api_server.Geocoding
{
	/// <summary>Query of <c>GET /api/geocoding/reverse</c>. Property names are the query names (binding ignores case): <c>lat</c>, <c>lon</c>, <c>language</c>.</summary>
	public class GeocodingReverseQuery : IValidatableObject
	{
		/// <summary>Latitude in degrees, -90..90.</summary>
		[Required]
		public double? Lat { get; set; }
		/// <summary>Longitude in degrees, -180..180.</summary>
		[Required]
		public double? Lon { get; set; }
		/// <summary>ISO 639-1 language of the answer ("en", "uk"); empty means English.</summary>
		[MaxLength(GeocodingLimits.Language)]
		public string? Language { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (Lat is { } lat && (double.IsNaN(lat) || lat < -90 || lat > 90))
			{
				yield return new ValidationResult("Latitude must be between -90 and 90.", [nameof(Lat)]);
			}
			if (Lon is { } lon && (double.IsNaN(lon) || lon < -180 || lon > 180))
			{
				yield return new ValidationResult("Longitude must be between -180 and 180.", [nameof(Lon)]);
			}
		}
	}

	/// <summary>
	/// Query of <c>GET /api/geocoding/search</c>: free text in <c>q</c>, or the structured parts <c>street</c>, <c>city</c>, <c>state</c>, <c>postalCode</c>, <c>country</c>; never both.
	/// </summary>
	public class GeocodingSearchQuery : IValidatableObject
	{
		public const int DefaultLimit = 5;
		public const int MaxLimit = 10;

		/// <summary>Free text.</summary>
		[MaxLength(GeocodingLimits.QueryText)]
		public string? Q { get; set; }
		[MaxLength(GeocodingLimits.QueryText)]
		public string? Street { get; set; }
		[MaxLength(GeocodingLimits.QueryText)]
		public string? City { get; set; }
		[MaxLength(GeocodingLimits.QueryText)]
		public string? State { get; set; }
		[MaxLength(GeocodingLimits.QueryText)]
		public string? PostalCode { get; set; }
		/// <summary>The country as text of the structured address (a name or a code).</summary>
		[MaxLength(GeocodingLimits.QueryText)]
		public string? Country { get; set; }

		[MaxLength(GeocodingLimits.Language)]
		public string? Language { get; set; }
		/// <summary>Comma-separated ISO 3166-1 alpha-2 codes that limit the answer ("US,CA"); empty means anywhere.</summary>
		[MaxLength(GeocodingLimits.Countries)]
		public string? Countries { get; set; }
		/// <summary>Bias: "lat,lon", usually the centre of the map.</summary>
		[MaxLength(GeocodingLimits.NearAndBounds)]
		public string? Near { get; set; }
		/// <summary>Bias: "west,south,east,north", usually the visible map.</summary>
		[MaxLength(GeocodingLimits.NearAndBounds)]
		public string? Bounds { get; set; }
		/// <summary>1..10, default 5.</summary>
		public int? Limit { get; set; }
		/// <summary>True while the user is still typing (fewer details, cheaper, never stored).</summary>
		public bool Autocomplete { get; set; }

		public bool HasStructuredParts => !string.IsNullOrWhiteSpace(Street) || !string.IsNullOrWhiteSpace(City) || !string.IsNullOrWhiteSpace(State)
			|| !string.IsNullOrWhiteSpace(PostalCode) || !string.IsNullOrWhiteSpace(Country);

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			var hasQuery = !string.IsNullOrWhiteSpace(Q);
			if (hasQuery && HasStructuredParts)
			{
				yield return new ValidationResult("Use either q or the street, city, state, postalCode and country parts, not both.", [nameof(Q)]);
			}
			else if (!hasQuery && !HasStructuredParts)
			{
				yield return new ValidationResult("Give a search text in q, or at least one of street, city, state, postalCode and country.", [nameof(Q)]);
			}
			if (Limit is { } limit && (limit < 1 || limit > MaxLimit))
			{
				yield return new ValidationResult($"Limit must be between 1 and {MaxLimit}.", [nameof(Limit)]);
			}
			if (!TryParseCountries(Countries, out _))
			{
				yield return new ValidationResult("Countries must be two-letter country codes separated by commas, for example US,CA.", [nameof(Countries)]);
			}
			if (!string.IsNullOrWhiteSpace(Near) && !TryParseNear(Near, out _))
			{
				yield return new ValidationResult("Near must be latitude,longitude, for example 32.78,-96.80.", [nameof(Near)]);
			}
			if (!string.IsNullOrWhiteSpace(Bounds) && !TryParseBounds(Bounds, out _))
			{
				yield return new ValidationResult("Bounds must be west,south,east,north in degrees, for example -97.1,32.6,-96.5,33.0.", [nameof(Bounds)]);
			}
		}

		/// <summary>Upper-case codes without duplicates; true for an empty text (no limit).</summary>
		public static bool TryParseCountries(string? text, out IReadOnlyList<string> countries)
		{
			var list = new List<string>();
			countries = list;
			if (string.IsNullOrWhiteSpace(text)) return true;
			foreach (var part in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
			{
				if (part.Length != 2 || !part.All(char.IsAsciiLetter)) return false;
				var code = part.ToUpperInvariant();
				if (!list.Contains(code)) list.Add(code);
				if (list.Count > 20) return false;
			}
			return true;
		}

		public static bool TryParseNear(string? text, out GeoPoint point)
		{
			point = default;
			if (!TryParseNumbers(text, 2, out var n)) return false;
			if (n[0] < -90 || n[0] > 90 || n[1] < -180 || n[1] > 180) return false;
			point = new GeoPoint(n[0], n[1]);
			return true;
		}

		public static bool TryParseBounds(string? text, out GeoBounds bounds)
		{
			bounds = default;
			if (!TryParseNumbers(text, 4, out var n)) return false;
			// west and east may cross the date line (west > east); south must not be above north
			if (n[0] < -180 || n[0] > 180 || n[2] < -180 || n[2] > 180 || n[1] < -90 || n[1] > 90 || n[3] < -90 || n[3] > 90 || n[1] > n[3]) return false;
			bounds = new GeoBounds(n[0], n[1], n[2], n[3]);
			return true;
		}

		private static bool TryParseNumbers(string? text, int count, out double[] numbers)
		{
			numbers = [];
			if (string.IsNullOrWhiteSpace(text)) return false;
			var parts = text.Split(',', StringSplitOptions.TrimEntries);
			if (parts.Length != count) return false;
			var values = new double[count];
			for (var i = 0; i < count; i++)
			{
				if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) || !double.IsFinite(values[i])) return false;
			}
			numbers = values;
			return true;
		}
	}

	/// <summary><c>GeoAddress</c> of the library, field for field.</summary>
	public class GeoAddressDto
	{
		/// <summary>One line for display, built by the server.</summary>
		public string Label { get; set; } = "";
		public string? HouseNumber { get; set; }
		public string? Street { get; set; }
		public string? District { get; set; }
		public string? Locality { get; set; }
		public string? County { get; set; }
		public string? State { get; set; }
		public string? PostalCode { get; set; }
		public string? Country { get; set; }
		/// <summary>ISO 3166-2 subdivision such as "US-TX", when the provider gives it.</summary>
		public string? StateCode { get; set; }
		/// <summary>ISO 3166-1 alpha-2, upper case.</summary>
		public string? CountryCode { get; set; }

		public GeoAddressDto() { }

		public GeoAddressDto(GeoAddress a)
		{
			Label = a.Label;
			HouseNumber = a.HouseNumber;
			Street = a.Street;
			District = a.District;
			Locality = a.Locality;
			County = a.County;
			State = a.State;
			PostalCode = a.PostalCode;
			Country = a.Country;
			StateCode = a.StateCode;
			CountryCode = a.CountryCode;
		}
	}

	public class GeoBoundsDto
	{
		public double West { get; set; }
		public double South { get; set; }
		public double East { get; set; }
		public double North { get; set; }

		public GeoBoundsDto() { }

		public GeoBoundsDto(GeoBounds b)
		{
			West = b.West;
			South = b.South;
			East = b.East;
			North = b.North;
		}
	}

	/// <summary><c>GeoPlace</c> of the library, field for field (geocoding_spec.md section 4.2).</summary>
	public class GeoPlaceDto
	{
		public double Latitude { get; set; }
		public double Longitude { get; set; }
		/// <summary>House, Street, Locality, PostalCode, Region, Country or Other: how exact the place is.</summary>
		public string Precision { get; set; } = default!;
		/// <summary>A named place (a business, a landmark), when the result is one.</summary>
		public string? Name { get; set; }
		public GeoAddressDto Address { get; set; } = new();
		/// <summary>So the map can zoom to a city or a state.</summary>
		public GeoBoundsDto? Bounds { get; set; }
		/// <summary>The provider that answered, as configured.</summary>
		public string Provider { get; set; } = "";
		/// <summary>The text the map must show for this provider (its licence).</summary>
		public string Attribution { get; set; } = "";

		public GeoPlaceDto() { }

		public GeoPlaceDto(GeoPlace p)
		{
			Latitude = p.Latitude;
			Longitude = p.Longitude;
			Precision = p.Precision.ToString();
			Name = p.Name;
			Address = new GeoAddressDto(p.Address);
			Bounds = p.Bounds is { } b ? new GeoBoundsDto(b) : null;
			Provider = p.Provider;
			Attribution = p.Attribution;
		}
	}

	/// <summary>Answer of the reverse lookup. A missing <c>Place</c> is a normal answer: there is no address here (sea, desert).</summary>
	public class GeoReverseDto
	{
		public GeoPlaceDto? Place { get; set; }
	}

	/// <summary>Answer of the search. An empty <c>Places</c> is a normal answer: nothing found.</summary>
	public class GeoSearchDto
	{
		/// <summary>Best first.</summary>
		public List<GeoPlaceDto> Places { get; set; } = [];
		/// <summary>Set when only providers that know some countries answered: the countries the results are limited to.</summary>
		public List<string>? Limited { get; set; }
	}
}
