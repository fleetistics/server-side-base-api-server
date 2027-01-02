namespace db_model.OrgStructure
{
	/// <summary>The organization settings of a company, one row per company. A missing row means every setting is off.</summary>
	public class OrgSettings
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }

		/// <summary>People see the vehicles, people and records of their organization level and below.</summary>
		public bool LimitToLevel { get; set; }

		/// <summary>Who changed the switch last, and when (UTC).</summary>
		public int ChangedByUserId { get; set; }
		public DateTime ChangedAt { get; set; }

		public DateTime LatestUpdate { get; set; }
	}
}
