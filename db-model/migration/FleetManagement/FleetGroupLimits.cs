namespace db_model.FleetManagement
{
	public static class FleetGroupLimits
	{
		public const int Name = 100;
		public const int Description = 500;
		public const int Color = 10;

		/// <summary>How far an incoming text may exceed its limit before trimming, so surrounding spaces are not refused.</summary>
		public const int RawSlack = 100;
	}
}
