using System.Globalization;
using db_model.ScheduledReports;

namespace api_server.ScheduledReports
{
	/// <summary>When a schedule runs: a clock time in the company's zone, calculated to UTC for each run.</summary>
	public static class ReportTimes
	{
		private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

		/// <summary>An unknown id counts as UTC, as CompanyToday does.</summary>
		public static TimeZoneInfo Zone(string? id)
		{
			try
			{
				return string.IsNullOrEmpty(id) ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(id);
			}
			catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
			{
				return TimeZoneInfo.Utc;
			}
		}

		/// <summary>
		/// The instant of a clock time on a day. A time that the clock change skips is the first valid moment after it; a time that happens twice is the first one.
		/// </summary>
		public static DateTime ToUtc(DateOnly day, TimeOnly time, TimeZoneInfo zone)
		{
			var local = day.ToDateTime(time, DateTimeKind.Unspecified);
			while (zone.IsInvalidTime(local)) local = local.AddMinutes(1);
			// The larger offset is the earlier instant.
			if (zone.IsAmbiguousTime(local)) return DateTime.SpecifyKind(local - zone.GetAmbiguousTimeOffsets(local).Max(), DateTimeKind.Utc);
			return TimeZoneInfo.ConvertTimeToUtc(local, zone);
		}

		public static DateTime LocalOf(DateTime utc, TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);

		/// <summary>The first run after an instant; null for a one-time schedule whose time is not after it.</summary>
		public static DateTime? Next(ReportSchedule s, TimeZoneInfo zone, DateTime afterUtc)
		{
			if (s.CadenceId == ReportCadence.Once)
			{
				if (s.StartDate is not { } only) return null;
				var at = ToUtc(only, s.LocalTime, zone);
				return at > afterUtc ? at : null;
			}
			// A day earlier, because the zone's date and the UTC date differ.
			var day = DateOnly.FromDateTime(LocalOf(afterUtc, zone)).AddDays(-1);
			if (s.CadenceId == ReportCadence.Daily && s.StartDate is { } start && start > day) day = start;
			// A month and a few days always holds the next one.
			for (var i = 0; i < 70; i++, day = day.AddDays(1))
			{
				var fits = s.CadenceId switch
				{
					ReportCadence.Weekly => (short)day.DayOfWeek == s.Weekday,
					ReportCadence.Monthly => day.Day == s.MonthDay,
					_ => true,
				};
				if (!fits) continue;
				var at = ToUtc(day, s.LocalTime, zone);
				if (at > afterUtc) return at;
			}
			return null;
		}

		/// <summary>After downtime only the latest planned time that has passed is made up for.</summary>
		public static DateTime LatestPassed(ReportSchedule s, TimeZoneInfo zone, DateTime planned, DateTime now)
		{
			// At most some years of daily runs.
			for (var i = 0; i < 5000; i++)
			{
				if (Next(s, zone, planned) is not { } later || later > now) break;
				planned = later;
			}
			return planned;
		}

		/// <summary>The days of the data, fixed by the planned time in the company's zone. "Last N days" includes that day.</summary>
		public static (DateOnly? From, DateOnly? To) Period(short? periodId, DateTime plannedUtc, TimeZoneInfo zone)
		{
			var today = DateOnly.FromDateTime(LocalOf(plannedUtc, zone));
			var month = new DateOnly(today.Year, today.Month, 1);
			return periodId switch
			{
				ReportPeriod.Yesterday => (today.AddDays(-1), today.AddDays(-1)),
				ReportPeriod.Last7Days => (today.AddDays(-6), today),
				ReportPeriod.Last30Days => (today.AddDays(-29), today),
				ReportPeriod.PreviousMonth => (month.AddMonths(-1), month.AddDays(-1)),
				_ => (null, null),
			};
		}

		public static string Frequency(ReportSchedule s)
		{
			var time = s.LocalTime.ToString("HH:mm", Invariant);
			return s.CadenceId switch
			{
				ReportCadence.Once => $"One-time, {s.StartDate?.ToString("MMM d, yyyy", Invariant)} at {time}",
				ReportCadence.Daily => $"Daily at {time}",
				ReportCadence.Weekly => $"Weekly · {(DayOfWeek)(s.Weekday ?? 0)} at {time}",
				_ => $"Monthly · day {s.MonthDay} at {time}",
			};
		}
	}
}
