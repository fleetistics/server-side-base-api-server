using db_model.OrgStructure;

namespace api_server.OrgStructure
{
	/// <summary>The pure rules of the role assignments (no database).</summary>
	public static class OrgAssignmentRules
	{
		/// <summary>The ids of the admin roles (for queries: <see cref="OrgRole.IsAdmin"/> does not translate to SQL).</summary>
		public static readonly short[] AdminRoleIds = [OrgRole.SystemAdmin, OrgRole.DivisionAdmin, OrgRole.RegionAdmin, OrgRole.BranchAdmin];

		/// <summary>An admin role fits only a unit of its level; a standard role fits any unit.</summary>
		public static bool RoleFitsUnit(short roleId, short unitLevelId) => OrgRole.AdminLevelOf(roleId) is not { } level || level == unitLevelId;

		/// <summary>The row that becomes main when the main row is removed: the oldest by CreationDate, then by Id. Null when no row is left.</summary>
		public static T? NextMain<T>(IEnumerable<T> remaining, Func<T, DateTime> creationDate, Func<T, int> id) where T : class =>
			remaining.OrderBy(creationDate).ThenBy(id).FirstOrDefault();

		/// <summary>The units from the root down to <paramref name="unitId"/> (root first). Stops where a parent is missing; bounded so bad data cannot loop.</summary>
		public static List<OrgPathItemDto> ToPath(IReadOnlyCollection<OrgPathNode> units, int unitId)
		{
			var byId = units.ToDictionary(u => u.Id);
			var path = new List<OrgPathItemDto>();
			int? current = unitId;
			while (current != null && path.Count <= units.Count && byId.TryGetValue(current.Value, out var node))
			{
				path.Add(new OrgPathItemDto { Id = node.Id, Name = node.Name, LevelId = node.LevelId });
				current = node.ParentId;
			}
			path.Reverse();
			return path;
		}
	}

	/// <summary>The part of a unit the path needs.</summary>
	public sealed record OrgPathNode(int Id, int? ParentId, string Name, short LevelId);
}
