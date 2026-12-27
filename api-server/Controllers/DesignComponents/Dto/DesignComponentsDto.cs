namespace api_server.DesignComponents
{
	/// <summary>The design routes and how many of them are migrated.</summary>
	public class DesignComponentsDto
	{
		public required DesignComponentsSummaryDto Summary { get; set; }

		public required IReadOnlyList<DesignRouteDto> Items { get; set; }

		/// <summary>Every area by name, also when the routes are of one design.</summary>
		public required IReadOnlyList<DesignAreaDto> Areas { get; set; }
	}
}
