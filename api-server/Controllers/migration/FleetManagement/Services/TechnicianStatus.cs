using db_model.FleetManagement;

namespace api_server.FleetManagement
{
	/// <summary>A technician's status today. <paramref name="Since"/> is the instant of the clock status (UTC), <paramref name="Until"/> the last day of the time off.</summary>
	public sealed record TechnicianState(string Code, DateTime? Since = null, DateOnly? Until = null)
	{
		public const string ClockedIn = "ClockedIn";
		public const string ClockedOut = "ClockedOut";
		public const string OnPto = "OnPto";
		public const string NotRecorded = "NotRecorded";
	}

	/// <summary>The one reading of a technician's status (roster, window, scheduler), so that a time clock can feed it later. Pure: no database and no clock.</summary>
	public static class TechnicianStatus
	{
		/// <param name="dayOf">The company's calendar day of a UTC instant.</param>
		public static TechnicianState Read(short? clockStatusId, DateTime? clockStatusDate, DateOnly? timeOffFrom, DateOnly? timeOffTo, DateOnly today, Func<DateTime, DateOnly> dayOf)
		{
			if (timeOffFrom is { } from && timeOffTo is { } to)
			{
				if (today >= from && today <= to) return new TechnicianState(TechnicianState.OnPto, Until: to);
				// A status from before a time off that is over says nothing about today.
				if (today > to && clockStatusDate is { } set && dayOf(set) < from) return new TechnicianState(TechnicianState.NotRecorded);
			}
			return clockStatusId switch
			{
				TechnicianClockStatus.In => new TechnicianState(TechnicianState.ClockedIn, clockStatusDate),
				TechnicianClockStatus.Out => new TechnicianState(TechnicianState.ClockedOut, clockStatusDate),
				_ => new TechnicianState(TechnicianState.NotRecorded),
			};
		}
	}
}
