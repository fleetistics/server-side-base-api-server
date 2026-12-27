namespace db_model.Dashboard
{
	/// <summary>How one person of a company arranged one dashboard: the order of the widgets and the hidden ones. No row means the default.</summary>
	public class UserDashboardLayout
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public int UserId { get; set; }
		public string DashboardKey { get; set; } = default!;
		public string[] WidgetOrder { get; set; } = [];
		public string[] HiddenWidgets { get; set; } = [];
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public static class DashboardLimits
	{
		public const int Key = 40;
		public const int Widgets = 40;

		/// <summary>The dashboards a layout can be saved for.</summary>
		public static readonly IReadOnlyList<string> Keys = ["operations", "fleet-status", "financial", "jobs", "job-progress", "inventory", "asset-lifecycle", "revenue-growth"];
	}
}
