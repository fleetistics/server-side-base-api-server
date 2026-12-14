namespace api_server.FleetAssets
{
	/// <summary>The company's today and the device readings by asset id (only assets whose device reported something).</summary>
	public sealed class DeviceMeterReadings
	{
		public DateOnly Today { get; set; }
		public Dictionary<int, AssetDeviceReading> ByAsset { get; set; } = new();
	}
}
