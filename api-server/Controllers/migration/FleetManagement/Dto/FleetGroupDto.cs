namespace api_server.FleetManagement
{
	/// <summary>One group of the caller's company with the ids of the assets in it.</summary>
	public class FleetGroupDto
	{
		public required int Id { get; set; }
		public required string Name { get; set; }
		public string? Description { get; set; }
		/// <summary>blue, green, purple, orange, red, yellow, pink or indigo.</summary>
		public required string Color { get; set; }
		/// <summary>Every assigned asset, Sold ones included; in the order of the ids.</summary>
		public required List<int> AssetIds { get; set; }
	}
}
