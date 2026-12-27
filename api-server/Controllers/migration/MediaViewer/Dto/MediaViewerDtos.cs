namespace api_server.MediaViewer
{
	public static class MediaViewerSource
	{
		public const string Order = "order";
		public const string Incident = "incident";
	}

	public static class MediaViewerLimits
	{
		public const int PageSize = 48;
		public const int DownloadItems = 50;
		public const long DownloadBytes = 300L * 1024 * 1024;
	}

	public class MediaViewerRowDto
	{
		/// <summary>order or incident.</summary>
		public string Source { get; set; } = default!;
		/// <summary>The photo's id of an order, the file's id of an incident.</summary>
		public int Id { get; set; }
		/// <summary>The order's or incident's id.</summary>
		public int ParentId { get; set; }
		/// <summary>photo or video.</summary>
		public string Kind { get; set; } = default!;
		public string Title { get; set; } = default!;
		public string Name { get; set; } = default!;
		public string PersonName { get; set; } = default!;
		public string? AssetCode { get; set; }
		public DateTime CreationDate { get; set; }
		public long SizeBytes { get; set; }
		public bool IsFlagged { get; set; }
		public bool IsLocked { get; set; }
		public bool IsArchived { get; set; }
	}

	public class MediaViewerPageDto
	{
		public List<MediaViewerRowDto> Items { get; set; } = [];
		public int TotalMatching { get; set; }
		/// <summary>All photos and videos of the company, archived ones included, whatever the filters.</summary>
		public int All { get; set; }
		public int Page { get; set; }
		public int PageSize { get; set; }
	}

	public class MediaViewerPersonDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = default!;
	}

	public class MediaViewerRefDto
	{
		public string Source { get; set; } = default!;
		public int Id { get; set; }
	}

	/// <summary>Exactly one of the three marks, with the value to set.</summary>
	public class MediaViewerMarksDto
	{
		public List<MediaViewerRefDto> Items { get; set; } = [];
		public bool? Flagged { get; set; }
		public bool? Locked { get; set; }
		public bool? Archived { get; set; }
	}

	public class MediaViewerMarksResultDto
	{
		/// <summary>The items that now have the value asked for.</summary>
		public List<MediaViewerRefDto> Changed { get; set; } = [];
		/// <summary>Left as they are: a locked item is not archived and an archived one is not locked.</summary>
		public List<MediaViewerRefDto> Refused { get; set; } = [];
		public List<MediaViewerRefDto> NotFound { get; set; } = [];
	}

	public class MediaViewerDownloadDto
	{
		public List<MediaViewerRefDto> Items { get; set; } = [];
	}

	/// <summary>The filters of the gallery as the address gives them.</summary>
	public sealed record MediaViewerQuery(string? Period, DateOnly? From, DateOnly? To, string? Source, string[] Flags, int[] People, bool Archived, int Page);
}
