namespace api_server.FieldApp
{
	public class FieldAppSettingsDto
	{
		public Dictionary<string, bool> Modules { get; set; } = [];
		public List<string> Required { get; set; } = [];
		public Dictionary<string, bool> More { get; set; } = [];
		/// <summary>Whole numbers; a decimal here so that a wrong one can be answered at its field.</summary>
		public Dictionary<string, decimal?> Limits { get; set; } = [];
	}

	public class FieldAppOverrideDto
	{
		public int UserId { get; set; }
		/// <summary>Tile id to shown or hidden; a tile that follows the company is not listed.</summary>
		public Dictionary<string, bool> Modules { get; set; } = [];
	}

	public class FieldAppTileDto
	{
		public string Id { get; set; } = default!;
		public string Label { get; set; } = default!;
		public string Group { get; set; } = default!;
	}

	public class FieldAppMoreItemDto
	{
		public string Id { get; set; } = default!;
		public string Label { get; set; } = default!;
	}

	public class FieldAppLimitDto
	{
		public string Id { get; set; } = default!;
		public string Label { get; set; } = default!;
		public int Default { get; set; }
		public int Min { get; set; }
		public int Max { get; set; }
		public string Unit { get; set; } = default!;
		public string About { get; set; } = default!;
	}

	public class FieldAppCatalogueDto
	{
		public List<FieldAppTileDto> Tiles { get; set; } = [];
		public List<FieldAppMoreItemDto> More { get; set; } = [];
		public List<FieldAppLimitDto> Limits { get; set; } = [];
	}

	public class FieldAppMemberDto
	{
		public int UserId { get; set; }
		public string Name { get; set; } = default!;
	}

	public class FieldAppSettingsPageDto
	{
		public FieldAppCatalogueDto Catalogue { get; set; } = default!;
		/// <summary>0: nothing has been saved yet, the defaults apply.</summary>
		public int Number { get; set; }
		public string? SavedByName { get; set; }
		public DateTime? SavedAt { get; set; }
		public FieldAppSettingsDto Settings { get; set; } = default!;
		public List<FieldAppOverrideDto> Overrides { get; set; } = [];
		public List<FieldAppMemberDto> Members { get; set; } = [];
	}

	public class FieldAppSaveSettingsDto
	{
		/// <summary>The number the change was made on.</summary>
		public int BaseNumber { get; set; }
		public FieldAppSettingsDto Settings { get; set; } = default!;
		public List<FieldAppOverrideDto> Overrides { get; set; } = [];
	}

	public class FieldAppRestoreSettingsDto
	{
		public int BaseNumber { get; set; }
	}

	public class FieldAppPreviewRequestDto
	{
		public FieldAppSettingsDto Settings { get; set; } = default!;
		public List<FieldAppOverrideDto> Overrides { get; set; } = [];
		/// <summary>A member; null is everyone.</summary>
		public int? UserId { get; set; }
	}

	/// <summary>What applies to one person's app.</summary>
	public class FieldAppEffectiveDto
	{
		/// <summary>0: the defaults.</summary>
		public int Number { get; set; }
		public Dictionary<string, bool> Modules { get; set; } = [];
		public List<string> Required { get; set; } = [];
		public Dictionary<string, bool> More { get; set; } = [];
		public Dictionary<string, int> Limits { get; set; } = [];
	}

	public class FieldAppPreviewDto
	{
		public FieldAppEffectiveDto Effective { get; set; } = default!;
		public int TilesForEveryone { get; set; }
	}
}
