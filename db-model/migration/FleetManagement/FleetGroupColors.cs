namespace db_model.FleetManagement
{
	/// <summary>The keys stored in <see cref="FleetGroup.Color"/> (the 8 colours of the design). The database check constraint lists the same keys.</summary>
	public static class FleetGroupColors
	{
		public const string Blue = "blue";
		public const string Green = "green";
		public const string Purple = "purple";
		public const string Orange = "orange";
		public const string Red = "red";
		public const string Yellow = "yellow";
		public const string Pink = "pink";
		public const string Indigo = "indigo";

		public static readonly IReadOnlyList<string> All = [Blue, Green, Purple, Orange, Red, Yellow, Pink, Indigo];
	}
}
