namespace db_model.FleetManagement
{
	// Short ids with check constraints and no ref tables, as the fleet group colors.

	public static class FleetGeofenceType
	{
		public const short Depot = 1, Yard = 2, CustomerSite = 3, Restricted = 4, Service = 5;
	}

	public static class FleetGeofenceShape
	{
		public const short Circle = 1, Polygon = 2;
	}

	/// <summary>Which crossings make an event. EnterAlert: enter only, flagged as an alert.</summary>
	public static class FleetGeofenceAlertOn
	{
		public const short EnterAndExit = 1, Enter = 2, Exit = 3, EnterAlert = 4;
	}

	public static class FleetGeofenceAppliesTo
	{
		public const short All = 1, Group = 2, Assets = 3;
	}

	public static class FleetGeofenceDirection
	{
		public const short Enter = 1, Exit = 2;
	}

	public static class FleetGeofenceLimits
	{
		public const int Name = 100;
		public const int RawSlack = 100;
		public const double MinRadiusMeters = 10, MaxRadiusMeters = 100_000;
		public const int MinPoints = 3, MaxPoints = 500;
		public const double MaxLongitude = 180, MaxLatitude = 85;
		public const int MaxAssets = 1000;
	}
}
