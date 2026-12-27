namespace db_model.Kiosk
{
	/// <summary>What a person does at the time clock.</summary>
	public static class KioskAction
	{
		public const short ClockIn = 1;
		public const short ClockOut = 2;
		public const short Break = 3;
		public const short Personal = 4;
		/// <summary>A request for time off; it is not part of the order of the other actions.</summary>
		public const short Pto = 5;
		public const short Max = 5;
	}

	public static class KioskStatus
	{
		public const short Submitted = 1;
		public const short Approved = 2;
		public const short Declined = 3;
		public const short Pending = 4;
		public const short Max = 4;
		/// <summary>Never stored: shown for an entry whose time off was cancelled.</summary>
		public const short Cancelled = 5;
	}

	public static class KioskNoPhoto
	{
		public const short NoCamera = 1;
		public const short AccessRefused = 2;
		/// <summary>Set by the server when the picture could not be written.</summary>
		public const short NotStored = 3;
		public const short Max = 3;
	}

	public static class KioskLimits
	{
		public const int Name = 200;
		public const int Note = 1000;
		public const int PhotoBytes = 1024 * 1024;
		public const int PageSize = 20;
		public const int SearchMin = 2;
		public const int SearchResults = 8;
	}
}
