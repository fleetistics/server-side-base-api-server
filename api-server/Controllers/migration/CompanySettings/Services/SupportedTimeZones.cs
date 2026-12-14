namespace api_server.CompanySettings
{
	/// <summary>
	/// The time zones the company default (and the portal's Preferences) offer. The portal holds the same ids with their labels in
	/// client-side.Commons/migration/common/time-zones/time-zones.ts: change both together (a test pins this list).
	/// </summary>
	public static class SupportedTimeZones
	{
		/// <summary>The time zone of a company that has not set one. The same value as the portal's DEFAULT_TIME_ZONE (client-side.Commons/migration/common/time-zones/time-zones.ts): change both together.</summary>
		public const string DefaultId = "America/New_York";

		public static readonly IReadOnlyList<string> Ids =
		[
			"America/New_York",
			"America/Chicago",
			"America/Denver",
			"America/Phoenix",
			"America/Los_Angeles",
			"America/Anchorage",
			"Pacific/Honolulu",
			"UTC",
		];
	}
}
