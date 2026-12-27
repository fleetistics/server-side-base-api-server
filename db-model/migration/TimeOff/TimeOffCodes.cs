namespace db_model.TimeOff
{
	/// <summary>The kinds of time off, in the order of the design.</summary>
	public static class TimeOffType
	{
		public const short Paid = 1;
		/// <summary>Needs a description.</summary>
		public const short Other = 8;
		public const short Max = 8;

		/// <summary>By code, from 1. The portal shows the same names; the search uses these.</summary>
		public static readonly string[] Names = ["Paid time off", "Unpaid time off", "Sick leave", "Bereavement", "Comp Time", "Parental leave", "Disability", "Other"];
	}

	public static class TimeOffStatus
	{
		public const short Pending = 1;
		public const short Approved = 2;
		public const short Denied = 3;
		public const short Cancelled = 4;
		public const short Max = 4;
	}

	public static class TimeOffLimits
	{
		public const int OtherType = 100;
		public const int Reason = 1000;
		public const int Note = 1000;
		public const int FirstNumber = 1001;
		public const int PageSize = 25;
		public const int FirstYear = 1990;
		public const int YearsAhead = 5;
	}
}
