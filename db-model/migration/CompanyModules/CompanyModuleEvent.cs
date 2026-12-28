namespace db_model.CompanyModules
{
	public static class CompanyModuleLimits
	{
		public const int Key = 40;
	}

	/// <summary>
	/// A company switching a portal module on or off. The row with the highest id of a module is its state, and a module without a row is on. The table is
	/// also the history: rows are never changed or deleted.
	/// </summary>
	public class CompanyModuleEvent
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public string ModuleKey { get; set; } = default!;
		public bool IsOn { get; set; }
		public int ChangedByUserId { get; set; }
		public DateTime ChangedDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
