namespace api_server.FleetAssets
{
	/// <summary>The meter values of an asset's linked GPS device. A value the device does not report, or reports as 0 (no odometer or hours source), is absent.</summary>
	public sealed class AssetDeviceReading
	{
		public int AssetId { get; set; }
		/// <summary>Metres.</summary>
		public double? OdometerMeters { get; set; }
		/// <summary>The day of the reading in the company time zone.</summary>
		public DateOnly? OdometerDate { get; set; }
		/// <summary>Seconds.</summary>
		public double? EngineSeconds { get; set; }
		public DateOnly? EngineDate { get; set; }
	}
}
