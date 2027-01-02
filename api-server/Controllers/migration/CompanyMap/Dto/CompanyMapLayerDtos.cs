namespace api_server.CompanyMap
{
	/// <summary>The last fuel level of one vehicle on the caller's map. A vehicle without a reading has no row.</summary>
	public class MapFuelDto
	{
		public int GpsDeviceId { get; set; }
		/// <summary>Percent of the tank.</summary>
		public double Percent { get; set; }
		public DateTime At { get; set; }
	}

	public class MapCustomerLocationDto
	{
		public int CompanyId { get; set; }
		public string Name { get; set; } = default!;
		public short TypeId { get; set; }
		public string? MainPhone { get; set; }
		public string? Website { get; set; }
		/// <summary>The billing address, otherwise the first one.</summary>
		public int LocationId { get; set; }
		public string? Street { get; set; }
		public string? City { get; set; }
		public string? State { get; set; }
		public string? Zip { get; set; }
		/// <summary>The stored coordinates; null when none are stored.</summary>
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		/// <summary>Without stored coordinates and with at least a city or a postal code: the address can be looked up.</summary>
		public bool CanLocate { get; set; }
		/// <summary>The address was looked up lately and not found.</summary>
		public bool NotFound { get; set; }
	}

	public class MapCustomerLocationsDto
	{
		public List<MapCustomerLocationDto> Items { get; set; } = [];
		/// <summary>There are more companies than the answer holds.</summary>
		public bool IsLimited { get; set; }
	}

	public class MapLocateRequestDto
	{
		public List<int> LocationIds { get; set; } = [];
	}

	public static class MapLocateStatus
	{
		public const string Found = "found";
		public const string NotFound = "notFound";
		/// <summary>The lookup did not answer; ask again later.</summary>
		public const string NotAnswered = "notAnswered";
	}

	public class MapLocatedDto
	{
		public int LocationId { get; set; }
		/// <summary>found, notFound or notAnswered.</summary>
		public string Status { get; set; } = default!;
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		/// <summary>House, Street, Locality or PostalCode (only with found).</summary>
		public string? Precision { get; set; }
	}

	public class MapLocateDto
	{
		public List<MapLocatedDto> Items { get; set; } = [];
	}
}
