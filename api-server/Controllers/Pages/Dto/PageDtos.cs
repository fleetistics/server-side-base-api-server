namespace api_server.Controllers.Pages.Dto
{
	/// <summary>A page of a client application, as the Portal Admin pages list shows it.</summary>
	public class ApplicationPageDto
	{
		public required int Id { get; set; }

		/// <summary>The page file inside the application pages folder without the extension: "sales/pipeline" is served at /sales/pipeline, "sales/index" is "sales".</summary>
		public required string Path { get; set; }

		public required short ClientApplicationId { get; set; }

		/// <summary>The name of the page component, derived from the path ("sales/pipeline" is SalesPipeline).</summary>
		public string? CodeClassName { get; set; }

		/// <summary>The page file as the client application imports it, e.g. "../pages/migration/sales/pipeline.tsx". Null for an alias.</summary>
		public string? CodeComponentPath { get; set; }

		/// <summary>For an alias: the page it opens at its own path.</summary>
		public int? AliasPageId { get; set; }

		/// <summary>1 = the file exists, 2 = it was removed from the application (the row stays while menu items use it).</summary>
		public required short SyncState { get; set; }

		public string? Title { get; set; }

		public string? Description { get; set; }

		/// <summary>True for a page that is only reached from another page (a detail or a form), so no menu item is expected for it and the route guard lets it open.</summary>
		public required bool IsNotForMenu { get; set; }

		/// <summary>How many menu items, in all menus, show this page.</summary>
		public required int UsedByMenuItems { get; set; }

		/// <summary>The lowest company permission level that may use the page: 1 site owner only, 2 dealers and site owners, 3 or null every company.</summary>
		public short? CompanyPermissionLevelId { get; set; }
	}

	/// <summary>The pages one build of a client application contains.</summary>
	public class SyncPagesDto
	{
		public short ClientApplicationId { get; set; }

		/// <summary>Every page file in the build.</summary>
		public List<SyncPageDto> Pages { get; set; } = [];
	}

	public class SyncPageDto
	{
		/// <summary>See <see cref="ApplicationPageDto.Path"/>.</summary>
		public required string Path { get; set; }

		/// <summary>See <see cref="ApplicationPageDto.CodeComponentPath"/>.</summary>
		public required string CodeComponentPath { get; set; }
	}

	public class SyncPagesResultDto
	{
		/// <summary>Pages that were not known before.</summary>
		public required int Added { get; set; }

		/// <summary>Pages that were marked missing and are back.</summary>
		public required int Restored { get; set; }

		/// <summary>Pages whose file moved: they keep their id, menu items and rights, and get the new path.</summary>
		public required int Moved { get; set; }

		/// <summary>Pages that are no longer in the application (marked missing, not deleted).</summary>
		public required int NewlyMissing { get; set; }

		/// <summary>Pages of the application after the synchronisation, missing ones included.</summary>
		public required int Total { get; set; }
	}

	/// <summary>The editable fields of a page; a save replaces all of them (an empty title or description clears it).</summary>
	public class UpdatePageDto
	{
		public string? Title { get; set; }
		public string? Description { get; set; }
		public bool IsNotForMenu { get; set; }

		/// <summary>1 site owner only, 2 dealers and site owners, 3 or null every company.</summary>
		public short? CompanyPermissionLevelId { get; set; }
	}
}
