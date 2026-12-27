namespace api_server.DesignComponents
{
	public class DesignRoutePageDto
	{
		public required int Id { get; set; }

		public required string Path { get; set; }

		public string? Title { get; set; }
	}
}
