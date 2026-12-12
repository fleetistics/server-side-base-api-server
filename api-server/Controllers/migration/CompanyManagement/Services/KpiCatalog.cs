using db_model.CompanyManagement;

namespace api_server.CompanyManagement
{
	/// <summary>Whether a KPI's target is a number or a time of day.</summary>
	public enum KpiKind { Number, Time }

	public sealed record KpiDefinition(string Key, string Section, KpiKind Kind, IReadOnlyList<string> Units, short DefaultGoalId);

	/// <summary>
	/// The fixed KPI catalog: 22 KPIs in 4 sections, copied from KPI_CATALOG in the prototype's module-kpi.jsx. It is code, not a table: KpiKey and Unit are stored as text and
	/// validated against it. The first unit of a KPI is its default; the unit strings are exact and case-sensitive. The portal has the same data in kpi-catalog.ts.
	/// </summary>
	public static class KpiCatalog
	{
		public static readonly IReadOnlyList<KpiDefinition> All =
		[
			// Fleet
			new("mpg", "Fleet", KpiKind.Number, ["mpg", "km/L"], KpiGoal.AtLeast),
			new("cpm", "Fleet", KpiKind.Number, ["$/mi", "$/km"], KpiGoal.AtMost),
			new("servicelife", "Fleet", KpiKind.Number, ["days", "months", "years"], KpiGoal.AtLeast),
			new("monthlyuse", "Fleet", KpiKind.Number, ["days/mo", "hrs/mo"], KpiGoal.AtLeast),
			new("milesperday", "Fleet", KpiKind.Number, ["mi/day", "km/day"], KpiGoal.Target),
			new("tankvolume", "Fleet", KpiKind.Number, ["gallons", "liters"], KpiGoal.Target),
			new("payload", "Fleet", KpiKind.Number, ["pounds", "tons", "kg"], KpiGoal.Target),
			// Fuel
			new("fillupweek", "Fuel", KpiKind.Number, ["fill-ups/wk", "fill-ups/mo"], KpiGoal.AtMost),
			new("gallonsfill", "Fuel", KpiKind.Number, ["gallons", "liters"], KpiGoal.Target),
			new("dwellfill", "Fuel", KpiKind.Number, ["minutes", "hours"], KpiGoal.AtMost),
			new("fillcost", "Fuel", KpiKind.Number, ["dollars", "$/gal"], KpiGoal.AtMost),
			new("oos", "Fuel", KpiKind.Number, ["days", "hours", "%"], KpiGoal.AtMost),
			new("maintcost", "Fuel", KpiKind.Number, ["dollars", "$/mi"], KpiGoal.AtMost),
			// Productivity
			new("starttime", "Productivity", KpiKind.Time, ["time"], KpiGoal.AtMost),
			new("endtime", "Productivity", KpiKind.Time, ["time"], KpiGoal.Target),
			new("stopsday", "Productivity", KpiKind.Number, ["stops/day", "count"], KpiGoal.AtLeast),
			new("stopdur", "Productivity", KpiKind.Number, ["minutes", "hours"], KpiGoal.AtMost),
			new("milesstops", "Productivity", KpiKind.Number, ["miles", "km"], KpiGoal.Target),
			new("workhours", "Productivity", KpiKind.Number, ["hours", "minutes"], KpiGoal.Target),
			// Sales
			new("revenue", "Sales", KpiKind.Number, ["dollars", "$/mo", "$/day"], KpiGoal.AtLeast),
			new("numsales", "Sales", KpiKind.Number, ["count", "sales/day", "sales/mo"], KpiGoal.AtLeast),
			new("avgsale", "Sales", KpiKind.Number, ["dollars"], KpiGoal.AtLeast),
		];

		private static readonly Dictionary<string, KpiDefinition> mByKey = All.ToDictionary(k => k.Key, StringComparer.Ordinal);

		/// <summary>The KPI with this exact key, or null.</summary>
		public static KpiDefinition? Find(string? key) => key != null && mByKey.TryGetValue(key, out var k) ? k : null;

		public static bool IsGoal(short goalId) => goalId is KpiGoal.AtLeast or KpiGoal.AtMost or KpiGoal.Target;
	}
}
