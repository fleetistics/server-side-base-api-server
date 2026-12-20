namespace db_model.Training
{
	/// <summary>Length, count and value limits of the training area. Shared by the database configuration, the request checks and the course checks.</summary>
	public static class TrainingLimits
	{
		/// <summary>Longest feedback message.</summary>
		public const int MessageMax = 2000;

		/// <summary>Longest admin note on a feedback report.</summary>
		public const int AdminNoteMax = 2000;

		/// <summary>Longest client request id (idempotency key).</summary>
		public const int RequestIdMax = 64;

		/// <summary>Longest course, slide or question id.</summary>
		public const int IdMax = 64;

		/// <summary>Longest people search text.</summary>
		public const int SearchMax = 100;

		/// <summary>Longest <c>Version</c> text (a tick count is at most 19 digits).</summary>
		public const int VersionMax = 32;

		/// <summary>Length of the track text ("users" or "admins").</summary>
		public const int TrackMax = 16;

		/// <summary>Allowed people page sizes.</summary>
		public static readonly int[] PageSizes = [25, 50, 100];

		/// <summary>A course passes at this score percent or more.</summary>
		public const int PassPercent = 80;
	}

	/// <summary>The track a course belongs to.</summary>
	public static class TrainingTrack
	{
		public const string Users = "users";
		public const string Admins = "admins";
	}

	/// <summary>The kind of a feedback report.</summary>
	public static class TrainingFeedbackKind
	{
		public const string Error = "error";
		public const string Suggestion = "suggestion";
		public const string Auto = "auto";
		public static readonly string[] All = [Error, Suggestion, Auto];
	}

	/// <summary>The status of a feedback report.</summary>
	public static class TrainingFeedbackStatus
	{
		public const string New = "new";
		public const string InProgress = "in_progress";
		public const string Fixed = "fixed";
		public const string WontFix = "wont_fix";
		public static readonly string[] All = [New, InProgress, Fixed, WontFix];

		/// <summary>Still needs someone's attention.</summary>
		public static bool IsOpen(string status) => status == New || status == InProgress;
	}
}
