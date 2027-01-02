namespace api_server.OrgAccess
{
	/// <summary>What one person may see of one company: everything, or their organization units and all below them.</summary>
	public sealed class OrgReach
	{
		private OrgReach(int companyId, int userId, List<int>? unitIds)
		{
			CompanyId = companyId;
			UserId = userId;
			UnitIds = unitIds;
		}

		public static OrgReach All(int companyId, int userId) => new(companyId, userId, null);
		public static OrgReach Units(int companyId, int userId, IEnumerable<int> unitIds) => new(companyId, userId, unitIds.Distinct().ToList());

		public int CompanyId { get; }
		public int UserId { get; }

		/// <summary>Null when the person is not limited.</summary>
		public List<int>? UnitIds { get; }

		public bool IsAll => UnitIds == null;

		/// <summary>Whether a record of this unit is visible. A record without a unit is visible only to people who are not limited.</summary>
		public bool SeesUnit(int? unitId) => UnitIds == null || (unitId is { } id && UnitIds.Contains(id));
	}
}
