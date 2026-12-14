namespace db_model.OrgStructure
{
	/// <summary>
	/// The role a user holds at an <see cref="OrgUnit"/>. A fixed ref: it sets only the user's reach in the organization tree; page and menu rights stay with PermissionRole.
	/// An admin role sits at its matching level (<see cref="AdminLevelOf"/>); a standard role can sit at any level.
	/// </summary>
	public class OrgRole
	{
		/// <summary>Admin role of the Corporate level (the root). The company's last System Admin row cannot be removed.</summary>
		public const short SystemAdmin = 1;
		/// <summary>Admin role of a Division.</summary>
		public const short DivisionAdmin = 2;
		/// <summary>Admin role of a Region.</summary>
		public const short RegionAdmin = 3;
		/// <summary>Admin role of a Branch.</summary>
		public const short BranchAdmin = 4;
		public const short Dispatcher = 5;
		public const short FleetManager = 6;
		public const short Technician = 7;
		public const short Driver = 8;
		public const short Billing = 9;
		public const short Viewer = 10;

		public const short MinId = 1;
		public const short MaxId = 10;

		/// <summary>The level an admin role must sit at; null for a standard role.</summary>
		public static short? AdminLevelOf(short roleId) => roleId switch
		{
			SystemAdmin => OrgUnitLevel.Corporate,
			DivisionAdmin => OrgUnitLevel.Division,
			RegionAdmin => OrgUnitLevel.Region,
			BranchAdmin => OrgUnitLevel.Branch,
			_ => null,
		};

		public static bool IsAdmin(short roleId) => AdminLevelOf(roleId) != null;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
