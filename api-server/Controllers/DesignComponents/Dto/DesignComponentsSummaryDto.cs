namespace api_server.DesignComponents
{
	public class DesignComponentsSummaryDto
	{
		public required int TotalRoutes { get; set; }

		/// <summary>Routes with at least one linked page.</summary>
		public required int MigratedRoutes { get; set; }

		/// <summary>0 to 100 with one decimal; 0 when there are no routes.</summary>
		public required decimal MigratedPercent { get; set; }
	}
}
