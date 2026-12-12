namespace api_server.FleetAssets
{
	/// <summary>Which assets <see cref="IFleetAssetsService.ReadDeviceMetersAsync"/> reads.</summary>
	/// <param name="AssetId">One asset; null = every asset of the company.</param>
	/// <param name="OnlyAssetsWithMeterLimits">Only assets that have a warranty with a distance or engine-hours limit (the others need no reading).</param>
	/// <param name="ExcludeSold">Leave Sold assets out.</param>
	public sealed record DeviceMeterScope(int? AssetId = null, bool OnlyAssetsWithMeterLimits = false, bool ExcludeSold = false);
}
