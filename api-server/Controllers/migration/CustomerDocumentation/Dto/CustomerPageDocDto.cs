namespace api_server.CustomerDocumentation
{
	/// <summary>One customer-visible portal screen with its guidance. Pages without guidance have <c>HasDoc</c> false, no <c>Overview</c> or <c>Tips</c>, and no steps.</summary>
	public class CustomerPageDocDto
	{
		public int ApplicationPageId { get; set; }

		/// <summary>The page path, e.g. <c>jobs/index</c>.</summary>
		public string Path { get; set; } = default!;

		/// <summary>The screen's route in the portal, e.g. <c>/jobs</c>.</summary>
		public string Route { get; set; } = default!;

		public string? Title { get; set; }

		/// <summary>The page's own description (fallback text when there is no guidance).</summary>
		public string? Description { get; set; }

		public bool HasDoc { get; set; }

		public string? Overview { get; set; }

		public string[] Steps { get; set; } = [];

		public string? Tips { get; set; }

		public DateOnly? ReviewedAt { get; set; }

		/// <summary>Send back when saving. Null when <c>HasDoc</c> is false.</summary>
		public string? Version { get; set; }
	}
}
