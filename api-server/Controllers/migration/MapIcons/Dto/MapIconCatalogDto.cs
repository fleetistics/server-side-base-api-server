using db_model.MapIcons;

namespace api_server.MapIcons
{
	/// <summary>The fixed lists the icon screens and the map are built on: colours, categories, kinds and states (companyMapIcons_spec.md section 4). Small and the same for everybody.</summary>
	public class MapIconCatalogDto
	{
		public List<MapIconColorDto> Colors { get; set; } = [];
		public List<MapIconCategoryDto> Categories { get; set; } = [];
		public List<MapIconKindDto> Kinds { get; set; } = [];
		public List<MapIconStateDto> States { get; set; } = [];
	}

	public class MapIconColorDto
	{
		public MapIconColorDto() { }
		public MapIconColorDto(MapIconColor x) { Id = x.Id; Key = x.Key; Name = x.Name; Hex = x.Hex; }
		public short Id { get; set; }
		public string Key { get; set; } = default!;
		public string Name { get; set; } = default!;
		/// <summary>The colour as #rrggbb. Cluster rings use the same values.</summary>
		public string Hex { get; set; } = default!;
	}

	public class MapIconCategoryDto
	{
		public MapIconCategoryDto() { }
		public MapIconCategoryDto(MapIconCategory x) { Id = x.Id; Key = x.Key; Name = x.Name; SortOrder = x.SortOrder; IconSize = x.IconSize; AnchorX = x.AnchorX; AnchorY = x.AnchorY; }
		public short Id { get; set; }
		public string Key { get; set; } = default!;
		public string Name { get; set; } = default!;
		/// <summary>Order of the category in lists and on tabs.</summary>
		public short SortOrder { get; set; }
		/// <summary>Size in pixels the map draws the icons of this category at. Null = the map does not draw this category: it only groups the library and takes no assignments.</summary>
		public short? IconSize { get; set; }
		/// <summary>Where on the icon the map position is: 0 to 1 from the left (0.5 = centre). Null when IconSize is.</summary>
		public double? AnchorX { get; set; }
		/// <summary>Where on the icon the map position is: 0 to 1 from the top (0.5 = centre). Null when IconSize is.</summary>
		public double? AnchorY { get; set; }
	}

	public class MapIconKindDto
	{
		public MapIconKindDto() { }
		public MapIconKindDto(MapIconKind x) { Id = x.Id; CategoryId = x.CategoryId; Key = x.Key; Name = x.Name; }
		public short Id { get; set; }
		public short CategoryId { get; set; }
		public string Key { get; set; } = default!;
		public string Name { get; set; } = default!;
	}

	public class MapIconStateDto
	{
		public MapIconStateDto() { }
		public MapIconStateDto(MapIconState x) { Id = x.Id; CategoryId = x.CategoryId; Key = x.Key; Name = x.Name; }
		public short Id { get; set; }
		public short CategoryId { get; set; }
		public string Key { get; set; } = default!;
		public string Name { get; set; } = default!;
	}
}
