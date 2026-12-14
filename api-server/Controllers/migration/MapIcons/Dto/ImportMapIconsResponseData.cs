namespace api_server.MapIcons
{
	/// <summary>What an import did, or with <c>DryRun</c> would do (POST /api/map-icons/import).</summary>
	public class ImportMapIconsResponseData
	{
		public ImportMapIconsResponseData() { }

		public ImportMapIconsResponseData(MapIconImportResult result)
		{
			DryRun = result.DryRun;
			IconsInPack = result.IconsInPack;
			Created = result.Created.ToList();
			Replaced = result.Replaced.ToList();
			Unchanged = result.Unchanged;
			Rejected = result.Rejected.Select(i => new MapIconImportIssueDto(i)).ToList();
			Warnings = result.Warnings.Select(i => new MapIconImportIssueDto(i)).ToList();
			Ignored = result.Ignored.ToList();
			IgnoredCount = result.IgnoredCount;
		}

		public bool DryRun { get; set; }
		/// <summary>Distinct icon ids in the manifest, whether or not they passed.</summary>
		public int IconsInPack { get; set; }
		/// <summary>Codes of icons that were (or would be) created.</summary>
		public List<string> Created { get; set; } = [];
		/// <summary>Codes of existing icons where at least one colour file was (or would be) replaced or added.</summary>
		public List<string> Replaced { get; set; } = [];
		/// <summary>Existing icons that already match the pack.</summary>
		public int Unchanged { get; set; }
		/// <summary>Icons that were left out, with the reason. An icon is never imported with fewer than its four colours.</summary>
		public List<MapIconImportIssueDto> Rejected { get; set; } = [];
		/// <summary>Things worth knowing about icons that were still imported.</summary>
		public List<MapIconImportIssueDto> Warnings { get; set; } = [];
		/// <summary>The first names of zip entries the manifest does not use.</summary>
		public List<string> Ignored { get; set; } = [];
		public int IgnoredCount { get; set; }
	}

	public class MapIconImportIssueDto
	{
		public MapIconImportIssueDto() { }
		public MapIconImportIssueDto(MapIconPackIssue issue) { Code = issue.Code; Message = issue.Message; }

		/// <summary>The icon's pack id; empty for a problem with the pack itself.</summary>
		public string Code { get; set; } = default!;
		public string Message { get; set; } = default!;
	}
}
