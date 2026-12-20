namespace api_server.PortalAdminDocumentation
{
	/// <summary>One Portal Admin screen with its authored guidance. Screens without guidance have <c>HasDoc</c> false, empty lists and a null <c>Version</c>.</summary>
	public class PortalAdminPageDocDto
	{
		public int ApplicationPageId { get; set; }

		/// <summary>The page path, e.g. "portal-admin/accounting/summary".</summary>
		public string Path { get; set; } = default!;

		/// <summary>The route the page is served at, e.g. "/portal-admin/accounting/summary" (the portal menu item path to join on).</summary>
		public string Route { get; set; } = default!;

		public string? Title { get; set; }

		public string? Description { get; set; }

		public string? KbItemKey { get; set; }

		/// <summary>True when guidance has been saved for the page.</summary>
		public bool HasDoc { get; set; }

		public string? Overview { get; set; }

		public string[] Capabilities { get; set; } = [];

		public string[] Steps { get; set; } = [];

		public DateOnly? ReviewedAt { get; set; }

		/// <summary>Opaque version of the guidance, to send back on save. Null when <c>HasDoc</c> is false.</summary>
		public string? Version { get; set; }
	}
}
