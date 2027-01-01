namespace api_server.Controllers.Menu.Dto
{
	/// <summary>What the signed-in user may use of the portal (GET /api/menu/my): the menu to show and the pages to open.</summary>
	public class MyMenuDto
	{
		/// <summary>The menu as a tree, in display order.</summary>
		public required List<MenuItemDto> Items { get; set; }

		/// <summary>Every page the user may open, in the menu or not. The portal has a route for these and for no other page.</summary>
		public required List<AllowedPageDto> Pages { get; set; }
	}

	/// <summary>A page the user may open.</summary>
	public class AllowedPageDto
	{
		public required int Id { get; set; }

		/// <summary>The page's path as registered: "sales/pipeline" is served at /sales/pipeline, "sales/index" at /sales.</summary>
		public required string Path { get; set; }

		/// <summary>The page file, e.g. "../pages/sales/index.tsx". Null for an alias.</summary>
		public string? CodeComponentPath { get; set; }

		/// <summary>For an alias: the file of the page it opens at its own path. Null for an ordinary page.</summary>
		public string? AliasComponentPath { get; set; }

		/// <summary>For an alias: the parameters (JSON) it gives that page.</summary>
		public string? AliasJsonParameters { get; set; }
	}

	/// <summary>
	/// One entry of the caller's menu (GET /api/menu/my): a page link, or a group that holds <see cref="Children"/>.
	/// The list is already limited to what the caller's role may view and sorted as it should be shown.
	/// </summary>
	public class MenuItemDto
	{
		public required int Id { get; set; }

		public required string Title { get; set; }

		public string? Description { get; set; }

		/// <summary>The icon's name in the portal's icon set, for example "Clipboard".</summary>
		public string? Icon { get; set; }

		/// <summary>
		/// The portal route (for example "/jobs/schedule"). Null for a group that is not a page of its own: clicking it only
		/// expands it. A group with a path is also a page: clicking it navigates as well as expands. Also null when the item is only here
		/// because of an item below it: the role may not use the page, so it is just a group.
		/// </summary>
		public string? Path { get; set; }

		public required bool DividerBefore { get; set; }

		public required bool DividerAfter { get; set; }

		/// <summary>What the caller's role may do on this item. The item is only in the list when the role may view it, or when a child is.</summary>
		public required bool CanEdit { get; set; }

		public required bool CanCreate { get; set; }

		public required bool CanDelete { get; set; }

		/// <summary>The items below this one, in the order to show them; empty for a leaf.</summary>
		public List<MenuItemDto> Children { get; set; } = [];
	}
}
