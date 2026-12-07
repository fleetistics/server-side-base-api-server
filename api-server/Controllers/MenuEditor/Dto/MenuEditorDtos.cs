namespace api_server.Controllers.MenuEditor.Dto
{
	/// <summary>One item of a menu as the editor shows and saves it. The list is flat; the tree is ParentId, and the order of the list is the order among siblings.</summary>
	public class MenuEditItemDto
	{
		/// <summary>The item's id. A new item (save only) has a negative id of the client's choosing, so its children can name it as their parent.</summary>
		public int Id { get; set; }

		public int? ParentId { get; set; }

		public required string Title { get; set; }

		public string? Description { get; set; }

		/// <summary>The icon's name in the portal's icon set, for example "Clipboard".</summary>
		public string? Icon { get; set; }

		public bool DividerBefore { get; set; }

		public bool DividerAfter { get; set; }

		/// <summary>False hides the item and everything below it from every user of the menu.</summary>
		public bool IsVisible { get; set; } = true;

		/// <summary>The page (application_page) the item opens. When set it decides the item's route and <see cref="Path"/> is ignored.</summary>
		public int? PageId { get; set; }

		/// <summary>A route or address for an item without a page. Null for a group that only expands.</summary>
		public string? Path { get; set; }
	}

	/// <summary>A page the editor can offer for an item.</summary>
	public class MenuEditPageDto
	{
		public required int Id { get; set; }
		public required string Path { get; set; }
		public string? Title { get; set; }
		/// <summary>True when the page file is gone from the application.</summary>
		public required bool IsMissing { get; set; }
		public required bool IsNotForMenu { get; set; }
		/// <summary>The lowest company permission level that may use the page (1 site owner, 2 dealer, 3 account); null for every company.</summary>
		public short? CompanyPermissionLevelId { get; set; }
	}

	/// <summary>A menu to edit: the standard menu, or a company's menu (its own copy when it has customised it, otherwise the standard one).</summary>
	public class MenuEditorDto
	{
		/// <summary>Company screen only: true when the company has its own copy of the menu, false while it uses the standard menu.</summary>
		public required bool IsCustomized { get; set; }

		/// <summary>Opaque; send it back with the save. A save with an older version is refused, so nobody overwrites a change they have not seen.</summary>
		public required string Version { get; set; }

		public List<MenuEditItemDto> Items { get; set; } = [];

		public List<MenuEditPageDto> Pages { get; set; } = [];
	}

	public class SaveMenuDto
	{
		/// <summary>The <see cref="MenuEditorDto.Version"/> the edit started from.</summary>
		public string? Version { get; set; }

		/// <summary>The whole menu as it should be: items left out are deleted, items with a negative id are created.</summary>
		public List<MenuEditItemDto> Items { get; set; } = [];
	}
}
