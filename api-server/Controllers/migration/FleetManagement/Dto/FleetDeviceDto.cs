namespace api_server.FleetManagement
{
	/// <summary>
	/// One GPS device of the caller's company as Fleet ▸ Fleet Status shows it: identity, provider and type, map visibility,
	/// the report dates as stored and the latest diagnostic values. The status bucket (Not Reporting, Delayed ...) is a display
	/// grouping the client computes from the dates.
	/// </summary>
	public sealed class FleetDeviceDto
	{
		public int Id { get; set; }

		/// <summary>The device's name, or its serial number when it has none.</summary>
		public string Name { get; set; } = default!;

		/// <summary>The ESN / hardware serial (for phones, the app's device id).</summary>
		public string SerialNumber { get; set; } = default!;

		/// <summary><see cref="db_model.Gps.GpsDeviceProvider"/> id.</summary>
		public int ProviderId { get; set; }

		/// <summary>Null when the provider row is missing.</summary>
		public string? ProviderName { get; set; }

		/// <summary>The device type's name; null when the type is unknown.</summary>
		public string? TypeName { get; set; }

		/// <summary>A phone running our app (<see cref="db_model.Gps.GpsDeviceProvider.Mobile"/>).</summary>
		public bool IsMobile { get; set; }

		/// <summary>The device has a map state row and the map shows it (<see cref="db_model.Map.GpsDeviceMapStatus.Visible"/>).</summary>
		public bool OnMap { get; set; }

		/// <summary>False when the device never reported anything (no state data row, for example not installed yet); all dates are then null.</summary>
		public bool HasStateData { get; set; }

		/// <summary>UTC device time of the last update of any parameter. Can be later than <see cref="LastLocationDate"/>.</summary>
		public DateTime? LastCommunicationDate { get; set; }

		/// <summary>UTC device time of the last report of the current map position.</summary>
		public DateTime? LastLocationDate { get; set; }

		/// <summary>UTC device time when the device arrived at the current map position (equal to <see cref="LastLocationDate"/> while it moves).</summary>
		public DateTime? FirstLocationDate { get; set; }

		/// <summary>Odometer as the vehicle reports it, in metres; the provider's adjustment is not applied.</summary>
		public double? OdometerMeters { get; set; }

		/// <summary>Phone battery level, 0-100.</summary>
		public int? BatteryPercent { get; set; }

		/// <summary>Vehicle battery voltage, in volts.</summary>
		public double? BatteryVoltage { get; set; }

		/// <summary>Fuel level, in percent of the tank.</summary>
		public double? FuelLevelPercent { get; set; }

		/// <summary>The check engine light is on; false when unknown.</summary>
		public bool EngineFault { get; set; }

		/// <summary>Engine hours as the vehicle reports them, in seconds; the provider's adjustment is not applied. Null when the device reports none.</summary>
		public double? EngineSeconds { get; set; }

		/// <summary>The asset that is on this device (step 8); null when no asset holds it.</summary>
		public int? AssetId { get; set; }

		/// <summary>The asset's Asset ID.</summary>
		public string? AssetCode { get; set; }

		/// <summary>"year make model" of the asset (the non-empty parts); null when the asset has none of them or there is no asset.</summary>
		public string? AssetName { get; set; }

		/// <summary>The asset's branch (an org unit); null when there is no asset or it has no branch.</summary>
		public int? OrgUnitId { get; set; }

		public string? OrgUnitName { get; set; }

		/// <summary><see cref="db_model.Map.GpsDeviceWarning"/> bit flags of the map state; 0 without a map state row.</summary>
		public short WarningFlags { get; set; }
	}
}
