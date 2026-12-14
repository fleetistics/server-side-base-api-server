namespace db_model.OrgStructure
{
	/// <summary>
	/// A role a user holds at an organization unit (one row per user, unit and role). The rows are history, so every FK is Restrict (not the Cascade of
	/// db-structure.md 13.1): a unit with assignments cannot be deleted (step 5 Q1), and users and companies are soft-deleted, never physically.
	/// Main row: each user has at most one main row per company (filtered unique index). Their first row becomes main; removing the main row makes
	/// the oldest remaining row (CreationDate, then Id) main. Every writer takes the company's org advisory lock (OrgWriteLock).
	/// </summary>
	public class User2OrgUnit
	{
		public int Id { get; set; }

		/// <summary>The company of the unit (the service sets it from the unit, under the lock).</summary>
		public int CompanyId { get; set; }

		public int UserId { get; set; }
		public int OrgUnitId { get; set; }
		public short OrgRoleId { get; set; }

		/// <summary>Whether the role covers the levels below the unit. Always false on a Branch. No database default: the service always sets it.</summary>
		public bool IsAppliedBelow { get; set; }

		/// <summary>The user's main row in the company: shown in the header and counted in the Users column.</summary>
		public bool IsMain { get; set; }

		/// <summary>UTC, set once on insert. Decides which remaining row becomes main.</summary>
		public DateTime CreationDate { get; set; }

		public DateTime LatestUpdate { get; set; }
	}
}
