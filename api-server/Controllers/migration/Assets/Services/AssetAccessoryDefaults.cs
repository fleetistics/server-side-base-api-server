namespace api_server.Assets
{
	/// <summary>The accessory choices every company starts from, until it saves its own catalog.</summary>
	public static class AssetAccessoryDefaults
	{
		public static readonly IReadOnlyList<string> Names =
		[
			"GPS Tracker", "Dash Cam", "Backup Camera", "Lift Gate", "Refrigeration Unit",
			"Tool Rack", "Ladder Rack", "Toolbox", "Snow Plow Mount", "Winch",
			"Power Inverter", "PTO", "Tow Hitch", "Fifth Wheel", "Bluetooth Audio",
			"Telematics Device", "Spill Kit", "Fire Extinguisher", "First Aid Kit",
		];
	}
}
