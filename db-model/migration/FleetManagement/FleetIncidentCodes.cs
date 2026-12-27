namespace db_model.FleetManagement
{
	/// <summary>Incident types, 1 to 9, in the order of the design.</summary>
	public static class IncidentType
	{
		public static readonly string[] Names =
		[
			"Vehicle collision / accident", "Property damage", "Bodily injury", "Near miss", "Traffic violation",
			"Unwanted behavior / conduct", "Theft or vandalism", "Unsafe condition / hazard", "Other",
		];
		public const short Max = 9;
	}

	public static class IncidentSeverity
	{
		public static readonly string[] Names = ["Low", "Medium", "High", "Critical"];
		public const short Medium = 2;
		public const short Critical = 4;
		public const short Max = 4;
	}

	public static class IncidentStatus
	{
		/// <summary>1 New, 2 Under Review, 3 Investigating, 4 Escalated, 5 Resolved, 6 Closed. Open is every status before Resolved.</summary>
		public const short New = 1;
		public const short Resolved = 5;
		public const short Max = 6;
	}

	/// <summary>The departments an incident can be shared with, 1 to 7, in the order of the design.</summary>
	public static class IncidentDepartment
	{
		public static readonly string[] Names = ["Safety & Compliance", "Risk & Claims", "Insurance", "Legal", "Human Resources", "Operations", "Fleet Maintenance"];
		public const short Max = 7;
	}

	public static class IncidentChangeKind
	{
		public const short Created = 1;
		public const short Status = 2;
		public const short Severity = 3;
		public const short Max = 3;
	}

	public static class IncidentFileKind
	{
		public const short Photo = 1;
		public const short Video = 2;
		public const short Pdf = 3;
		public const short Max = 3;
	}

	public static class IncidentShareStatus
	{
		/// <summary>The email waits for the email service.</summary>
		public const short Sending = 1;
		/// <summary>The email service has it; its result is not back.</summary>
		public const short Accepted = 2;
		public const short Sent = 3;
		public const short Failed = 4;
		public const short Max = 4;
	}

	public static class IncidentLimits
	{
		public const int Code = 20;
		public const int Summary = 200;
		public const int Location = 300;
		public const int Description = 5000;
		public const int Witnesses = 1000;
		public const int InjuryDetails = 2000;
		public const int Text = 200;
		public const int Note = 1000;
		public const int Problem = 200;
		public const int FileName = 50;
		public const int ContentType = 50;
		public const int Files = 20;
		public const int PictureOrPdfBytes = 10 * 1024 * 1024;
		public const int VideoBytes = 100 * 1024 * 1024;
		public const int MinYear = 1990;
		public const int PageSize = 100;
	}
}
