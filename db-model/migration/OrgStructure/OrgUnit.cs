namespace db_model.OrgStructure
{
	/// <summary>
	/// One node of a company's organization tree (Corporate > Division > Region > Branch). Every company has at most one root.
	/// Deleting: a unit is deleted for real (not soft-deleted), but only when it has no children. This is safe with
	/// db-structure.md 11.1 because every table that will point at a unit (members, transfers, assets: steps 6 to 8) does so with a
	/// Restrict FK, so a unit that anything refers to can never be deleted, only deactivated (<see cref="IsActive"/>). Only a unit
	/// with no history can be deleted.
	/// </summary>
	public class OrgUnit
	{
		public int Id { get; set; }

		/// <summary>The owning company. Every query filters by it.</summary>
		public int CompanyId { get; set; }

		/// <summary>The parent unit of the same company. Null only for the company's root (level Corporate).</summary>
		public int? ParentId { get; set; }

		public short OrgUnitLevelId { get; set; }

		/// <summary>Trimmed. Unique among the units with the same parent, case-insensitive.</summary>
		public string Name { get; set; } = default!;

		/// <summary>Trimmed and upper-cased; null when empty. Unique in the company.</summary>
		public string? Code { get; set; }

		/// <summary>Free text such as "City, ST".</summary>
		public string? Location { get; set; }

		/// <summary>The level's own street address. With a <see cref="City"/> saved, <see cref="Location"/> holds "City, ST".</summary>
		public string? Street { get; set; }
		public string? City { get; set; }
		/// <summary>Two letters, upper-case.</summary>
		public string? State { get; set; }
		public string? Zip { get; set; }

		/// <summary>An inactive unit stays in the tree and its children are not changed. No database default: the service always sets it.</summary>
		public bool IsActive { get; set; } = true;

		public DateTime LatestUpdate { get; set; }
	}
}
