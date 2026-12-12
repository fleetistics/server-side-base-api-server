using System.Diagnostics.CodeAnalysis;

namespace api_server.CompanyMap
{
	/// <summary>One sensor reading with the time the device reported it (each reading has its own age).</summary>
	public class MapSensorDto
	{
		public MapSensorDto() { }

		[SetsRequiredMembers]
		public MapSensorDto(double value, DateTime at)
		{
			Value = value;
			At = at;
		}

		public required double Value { get; set; }
		public required DateTime At { get; set; }
	}

	/// <summary>
	/// The readings the feeders keep for a device, in display units. A reading the device never reported is null. Units that
	/// the providers do not agree on are converted only where they are known (Geotab); for any other provider they stay null.
	/// </summary>
	public class MapDeviceSensorsDto
	{
		/// <summary>1 when the ignition is on, 0 when it is off.</summary>
		public MapSensorDto? Ignition { get; set; }
		/// <summary>Vehicle battery voltage, in volts.</summary>
		public MapSensorDto? BatteryVoltage { get; set; }
		/// <summary>Phone battery, 0 to 100. The phones' scale is not pinned down: a level of 1 or less is read as a fraction.</summary>
		public MapSensorDto? PhoneBatteryPercent { get; set; }
		/// <summary>1 when the phone is charging, else 0.</summary>
		public MapSensorDto? Charging { get; set; }
		/// <summary>Fuel level, percent of the tank.</summary>
		public MapSensorDto? FuelLevelPercent { get; set; }
		/// <summary>Odometer in km. Geotab only (the provider reports metres).</summary>
		public MapSensorDto? OdometerKm { get; set; }
		/// <summary>Engine hours. Geotab only (the provider reports seconds).</summary>
		public MapSensorDto? EngineHours { get; set; }
		/// <summary>1 when the driver's seat belt is unbuckled, 0 when buckled; null when unknown.</summary>
		public MapSensorDto? SeatBeltUnbuckled { get; set; }
		/// <summary>Altitude in metres above sea level.</summary>
		public MapSensorDto? AltitudeM { get; set; }
	}

	/// <summary>
	/// Everything the details panel shows for a fleet device or a phone. A device hidden by location privacy comes back with
	/// its identity only: no position, state or readings.
	/// </summary>
	public class CompanyMapDeviceDetailsDto
	{
		public required int Id { get; set; }
		public string? Name { get; set; }
		public required string SerialNumber { get; set; }
		public int? AssetTypeId { get; set; }
		public int? TypeId { get; set; }
		/// <summary>A <c>GpsDeviceProvider</c> value.</summary>
		public required int ProviderId { get; set; }
		/// <summary>The user the device is assigned to (always set for a phone).</summary>
		public int? UserId { get; set; }
		public string? UserDisplayName { get; set; }
		public required bool IsHidden { get; set; }

		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		public float? Speed { get; set; }
		public short? Dir { get; set; }
		public short? ActivityStatusId { get; set; }
		/// <summary>Since when the activity status has been what it is now ("parked since").</summary>
		public DateTime? ActivitySince { get; set; }
		/// <summary>A <c>GpsDeviceWarning</c> bit set: 1 low battery, 2 engine fault, 4 stale position.</summary>
		public short? WarningFlags { get; set; }
		public short? LocationAccuracyId { get; set; }
		/// <summary>When the newest map state was written.</summary>
		public DateTime? LatestUpdate { get; set; }
		public DateTime? LastCommunicationAt { get; set; }
		public DateTime? LastLocationAt { get; set; }

		public MapDeviceSensorsDto? Sensors { get; set; }
	}

	/// <summary>A company member for the details panel: unlike <see cref="MapUserDto"/> it carries the phone and the email.</summary>
	public class CompanyMapUserDetailsDto
	{
		public required int Id { get; set; }
		public required string DisplayName { get; set; }
		public string? AvatarUrl { get; set; }
		public string? Phone { get; set; }
		public string? Email { get; set; }
		/// <summary>The devices assigned to the user (their phone, and any other).</summary>
		public required List<int> DeviceIds { get; set; }
	}

	/// <summary>The devices whose details the side list wants (at most 50).</summary>
	public class CompanyMapDevicesDetailsRequest
	{
		public List<int> Ids { get; set; } = new();
	}
}
