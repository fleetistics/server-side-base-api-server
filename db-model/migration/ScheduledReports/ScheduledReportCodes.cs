namespace db_model.ScheduledReports
{
	public static class ScheduledReportKind
	{
		public const short MaintenanceOrders = 1;
		public const short ServiceSchedules = 2;
		public const short Expenses = 3;
		public const short FuelTransactions = 4;
		public const short Max = 4;

		/// <summary>Names by id, from 1.</summary>
		public static readonly IReadOnlyList<string> Names = ["Maintenance orders", "Service schedules (pending)", "Expenses", "Fuel transactions"];

		/// <summary>The data of the others is the state at the time of the run.</summary>
		public static bool HasPeriod(short reportId) => reportId is Expenses or FuelTransactions;
	}

	public static class ReportCadence
	{
		public const short Once = 1;
		public const short Daily = 2;
		public const short Weekly = 3;
		public const short Monthly = 4;
		public const short Max = 4;
	}

	public static class ReportPeriod
	{
		public const short Yesterday = 1;
		public const short Last7Days = 2;
		public const short Last30Days = 3;
		public const short PreviousMonth = 4;
		public const short Max = 4;

		/// <summary>Names by id, from 1.</summary>
		public static readonly IReadOnlyList<string> Names = ["Yesterday", "Last 7 days", "Last 30 days", "Previous month"];
	}

	public static class ReportScheduleStatus
	{
		public const short Active = 1;
		public const short Paused = 2;
		/// <summary>A one-time schedule after its run.</summary>
		public const short Completed = 3;
		public const short Max = 3;
	}

	public static class ReportPauseReason
	{
		public const short ByUser = 1;
		public const short ResponsibleLeft = 2;
		public const short CompanyArchived = 3;
		public const short Max = 3;
	}

	public static class ReportRunStatus
	{
		/// <summary>The file is still to be made.</summary>
		public const short Waiting = 1;
		/// <summary>The file is there; emails are still open.</summary>
		public const short Delivering = 2;
		public const short Done = 3;
		/// <summary>No file.</summary>
		public const short Failed = 4;
		public const short Canceled = 5;
		public const short Max = 5;
	}

	public static class ReportEmailStatus
	{
		public const short Waiting = 1;
		/// <summary>In the outbox.</summary>
		public const short Sending = 2;
		/// <summary>Taken by the email service; the result is not there yet.</summary>
		public const short Accepted = 3;
		public const short Sent = 4;
		public const short Failed = 5;
		/// <summary>Not sent: the run was cancelled or the person is no longer a member.</summary>
		public const short Canceled = 6;
		public const short Max = 6;
	}

	public static class ScheduledReportLimits
	{
		public const int Schedules = 100;
		public const int Recipients = 50;
		public const int PageSize = 20;
		public const int Url = 500;
		public const int Zone = 100;
		public const int Name = 200;
		public const int Frequency = 100;
		public const int FileName = 100;
		public const int EmailRef = 50;
		public const int Problem = 200;
		public const long FileBytes = 50 * 1024 * 1024;
		/// <summary>After the first failure.</summary>
		public const int Retries = 3;
		public const int MinYear = 2000;
		public const int MaxYear = 2100;
	}
}
