using db_model.MapIcons;

namespace api_server.MapIcons
{
	/// <summary>One colour of an icon.</summary>
	public class MapIconFileDto
	{
		public MapIconFileDto() { }

		public MapIconFileDto(MapIconFile file, string colorKey, string fileUrl, string? previewUrl)
		{
			ColorId = file.ColorId;
			ColorKey = colorKey;
			FileUrl = fileUrl;
			PreviewUrl = previewUrl;
			FileVersion = file.Version;
			OriginalFileName = file.OriginalFileName;
			UploadDate = file.UploadDate;
			ReplacedFromLibrary = file.LibraryFileKey != null && file.LibraryFileKey != file.FileKey;
		}

		public short ColorId { get; set; }
		public string ColorKey { get; set; } = default!;
		/// <summary>Absolute URL of the cleaned SVG (media rule). It holds the content hash, so a replaced file has a new URL.</summary>
		public string FileUrl { get; set; } = default!;
		/// <summary>Absolute URL of a small PNG preview, or null when there is none (an uploaded or replaced file has none).</summary>
		public string? PreviewUrl { get; set; }
		/// <summary>Starts at 1 and goes up each time the file is replaced.</summary>
		public int FileVersion { get; set; }
		public string? OriginalFileName { get; set; }
		public DateTime UploadDate { get; set; }
		/// <summary>True when this colour is no longer the file the library brought in (it was replaced), so "Reset to library" would change it. False for a colour that was never replaced or whose original is not recorded.</summary>
		public bool ReplacedFromLibrary { get; set; }
	}

	/// <summary>An icon of the library with its colour files.</summary>
	public class MapIconDto
	{
		public MapIconDto() { }

		public MapIconDto(MapIcon icon, List<MapIconFileDto> files)
		{
			Id = icon.Id;
			Code = icon.Code;
			Name = icon.Name;
			CategoryId = icon.CategoryId;
			Tags = icon.Tags;
			StatusId = icon.StatusId;
			CreationDate = icon.CreationDate;
			EditedDate = icon.EditedDate;
			Files = files;
		}

		public int Id { get; set; }
		/// <summary>The stable id (the pack's <c>up-...</c>, <c>wx-...</c>, <c>cc-...</c>, or <c>up-slug</c> for an upload). Display names can repeat, the code never does.</summary>
		public string Code { get; set; } = default!;
		public string Name { get; set; } = default!;
		/// <summary>An id from the catalog's Categories: the group the icon is shown under in the library.</summary>
		public short CategoryId { get; set; }
		/// <summary>Space-separated search tags.</summary>
		public string Tags { get; set; } = "";
		/// <summary>1 = Active, 2 = Hidden (not offered for new assignments, existing ones keep working).</summary>
		public short StatusId { get; set; }
		public DateTime CreationDate { get; set; }
		/// <summary>Set when the icon was edited or a colour replaced after it was created or imported.</summary>
		public DateTime? EditedDate { get; set; }
		/// <summary>One per colour, in colour order.</summary>
		public List<MapIconFileDto> Files { get; set; } = [];
	}

	/// <summary>The library list: the icons and how many of all icons (hidden ones included) were edited or had a colour replaced.</summary>
	public class MapIconListDto
	{
		public List<MapIconDto> Icons { get; set; } = [];
		public int EditedCount { get; set; }
	}
}
