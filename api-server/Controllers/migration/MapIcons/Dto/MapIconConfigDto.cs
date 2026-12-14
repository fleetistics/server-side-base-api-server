namespace api_server.MapIcons
{
	/// <summary>How the map draws the icons of a category: the size in pixels and where on the icon the map position is.</summary>
	public class MapIconConfigCategoryDto
	{
		public string Key { get; set; } = default!;
		public short IconSize { get; set; }
		/// <summary>0 to 1 from the left (0.5 = centre).</summary>
		public double AnchorX { get; set; }
		/// <summary>0 to 1 from the top (0.5 = centre).</summary>
		public double AnchorY { get; set; }
	}

	/// <summary>One assignment row of the caller's effective configuration, with the file to draw.</summary>
	public class MapIconConfigRowDto
	{
		/// <summary><c>company</c> or <c>platform</c>. The client tries all company rows before any platform row.</summary>
		public string Scope { get; set; } = default!;
		public string Category { get; set; } = default!;
		/// <summary>Null = any kind.</summary>
		public string? Kind { get; set; }
		/// <summary>Null = any state.</summary>
		public string? State { get; set; }
		public int IconId { get; set; }
		public string ColorKey { get; set; } = default!;
		/// <summary>Absolute URL of the cleaned SVG (media rule). It contains the content hash, so a replaced file has a new URL.</summary>
		public string FileUrl { get; set; } = default!;
		/// <summary>Goes up each time the file is replaced.</summary>
		public int FileVersion { get; set; }
	}

	/// <summary>
	/// The effective icon configuration of the caller's company (GET /api/company/map-icons/config): the company's rows and all platform rows,
	/// and only the files they use. The server does no resolution; the client runs the chain of companyMapIcons_spec.md section 5.
	/// </summary>
	public class MapIconConfigDto
	{
		/// <summary><c>{platform}.{company}</c>, for example <c>12.3</c>; a scope that never changed counts as 0. It is also the ETag.</summary>
		public string ConfigVersion { get; set; } = default!;
		public List<MapIconConfigCategoryDto> Categories { get; set; } = [];
		public List<MapIconConfigRowDto> Rows { get; set; } = [];
	}
}
