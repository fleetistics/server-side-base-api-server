namespace api_server.Controllers.Roles.Dto
{
	/// <summary>A role as the Roles screen lists it, with what it may do in the menu.</summary>
	public class RoleSummaryDto
	{
		public required int Id { get; set; }

		public required string Name { get; set; }

		public string? Description { get; set; }

		/// <summary>True for a role every company can use; false for one that belongs to the caller's company.</summary>
		public required bool IsSystem { get; set; }

		/// <summary>
		/// Company screen only: true when the company has access rights of its own for the role (an override of a system role, or
		/// its own role), false when it uses the defaults. Always false on the portal-admin screen.
		/// </summary>
		public required bool IsOverridden { get; set; }

		/// <summary>Users who hold the role in the caller's company.</summary>
		public required int MemberCount { get; set; }

		/// <summary>The menu items there are to give.</summary>
		public required int TotalMenus { get; set; }

		/// <summary>How many menu items the role may view, create in, edit and delete in.</summary>
		public required int ViewCount { get; set; }

		public required int CreateCount { get; set; }

		public required int EditCount { get; set; }

		public required int DeleteCount { get; set; }

		/// <summary>Set only by the answer to a create as a copy: on how many menus rights were left out because the caller does not have them.</summary>
		public int? RightsLeftOut { get; set; }
	}

	/// <summary>The whole menu as a tree, each item with the flags this role has on it (all false for an item it has no row for).</summary>
	public class RoleMenuPermissionsDto
	{
		public required int RoleId { get; set; }

		public required string RoleName { get; set; }

		/// <summary>True for a role every company can use.</summary>
		public required bool IsSystem { get; set; }

		/// <summary>See <see cref="RoleSummaryDto.IsOverridden"/>.</summary>
		public required bool IsOverridden { get; set; }

		public List<RoleMenuItemPermissionDto> Items { get; set; } = [];

		/// <summary>Default roles only: how many Portal Admin menus are set for the role. They are not listed and stay as they are.</summary>
		public int? PortalAdminSetCount { get; set; }

		/// <summary>
		/// Company screen only: the caller's own rights per menu item. A save may add only these to the role. Null when nothing limits the caller
		/// (the default roles, and a super user).
		/// </summary>
		public List<RoleMenuItemGrantDto>? OwnRights { get; set; }
	}

	public class RoleMenuItemPermissionDto
	{
		public required int Id { get; set; }

		public required string Title { get; set; }

		public string? Icon { get; set; }

		/// <summary>The portal route; null for a group that only expands.</summary>
		public string? Path { get; set; }

		/// <summary>The page the item opens. Items with the same page share its rights: the flags are the same on all of them, and a flag set on one is set on all.</summary>
		public int? ApplicationPageId { get; set; }

		public required bool CanView { get; set; }

		public required bool CanCreate { get; set; }

		public required bool CanEdit { get; set; }

		public required bool CanDelete { get; set; }

		public List<RoleMenuItemPermissionDto> Children { get; set; } = [];
	}

	/// <summary>Body of PUT .../roles/{roleId}/menu-permissions: the role's flags, replacing what it had.</summary>
	public class SetRoleMenuPermissionsDto
	{
		/// <summary>One entry per menu item the role may do anything with. An item that is left out is not allowed at all.</summary>
		public List<RoleMenuItemGrantDto> Items { get; set; } = [];
	}

	public class RoleMenuItemGrantDto
	{
		public int ApplicationMenuItemId { get; set; }

		/// <summary>Create, edit and delete include view: whatever is ticked, the item is viewable.</summary>
		public bool CanView { get; set; }

		public bool CanCreate { get; set; }

		public bool CanEdit { get; set; }

		public bool CanDelete { get; set; }
	}
}
