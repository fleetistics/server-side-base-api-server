namespace db_model.Roadside
{
	public static class RoadsideStatus
	{
		public const short Active = 1;
		public const short Acknowledged = 2;
		public const short Dispatched = 3;
		public const short Resolved = 4;
		public const short Cancelled = 5;

		/// <summary>An event in one of these states is open; an asset has at most one.</summary>
		public static bool IsOpen(short status) => status is Active or Acknowledged or Dispatched;
	}

	/// <summary>Ids from 1 in the design's order: the incident types, then the service types.</summary>
	public static class RoadsideType
	{
		public static readonly IReadOnlyList<string> Names =
		[
			"Accident", "HazMat", "Motorist Aid", "Object in Road", "Traffic Control", "Wildlife",
			"Flat tire", "Battery / jump start", "Fuel delivery", "Lockout", "Tow", "Mechanical breakdown", "Winch / recovery", "Accident scene",
		];

		public static bool IsKnown(short id) => id >= 1 && id <= Names.Count;
	}

	public static class RoadsideLimits
	{
		public const int FirstNumber = 1001;
		public const int Phone = 40;
		public const int Location = 500;
		public const int MileMarker = 50;
		public const int CustomerJob = 200;
		public const int Notes = 2000;
		public const int Provider = 200;
		public const int Outcome = 2000;
		public const int Reason = 500;
		public const decimal MaxCost = 9999999.99m;
		/// <summary>One year.</summary>
		public const int MaxDowntimeMinutes = 525600;
	}
}
