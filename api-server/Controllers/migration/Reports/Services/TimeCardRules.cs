using db_model.Kiosk;

namespace api_server.Reports
{
	public sealed record ClockEntry(short ActionId, DateTime At);

	/// <summary>One person's day. Times are UTC instants; the durations count only stretches that have an end.</summary>
	public sealed class ClockDay
	{
		public DateOnly Day { get; init; }
		public DateTime? FirstIn { get; set; }
		public DateTime? LastOut { get; set; }
		public TimeSpan Worked { get; set; }
		public TimeSpan Break { get; set; }
		public TimeSpan Personal { get; set; }
		public int Entries { get; set; }
		public string? Remark { get; set; }
	}

	/// <summary>The one place with the rules of the time card. Pure: no database and no clock.</summary>
	public static class TimeCardRules
	{
		public const string NoClockOut = "No clock-out";
		public const string ClockedIn = "Clocked in";

		/// <summary>
		/// <paramref name="all"/> is one person's entries, oldest first; <paramref name="counts"/> says which of them give time (PTO and declined ones give none, but are counted).
		/// Worked time runs from a clock-in to the next break, personal or clock-out, break and personal time to the next entry, and belongs to the company's day it starts on.
		/// An end is never invented.
		/// </summary>
		public static List<ClockDay> Days(IReadOnlyList<(ClockEntry Entry, bool Counts)> all, TimeZoneInfo zone, DateOnly today)
		{
			var days = new SortedDictionary<DateOnly, ClockDay>();
			DateOnly DayOf(DateTime at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(at, DateTimeKind.Utc), zone));
			ClockDay Of(DateOnly day) => days.TryGetValue(day, out var found) ? found : days[day] = new ClockDay { Day = day };

			ClockEntry? open = null;
			foreach (var (entry, counts) in all)
			{
				Of(DayOf(entry.At)).Entries++;
				if (!counts) continue;
				if (open != null)
				{
					var day = Of(DayOf(open.At));
					var span = entry.At - open.At;
					if (open.ActionId == KioskAction.Break) day.Break += span;
					else if (open.ActionId == KioskAction.Personal) day.Personal += span;
					else if (entry.ActionId == KioskAction.ClockIn) day.Remark = NoClockOut;
					else
					{
						day.Worked += span;
						if (entry.ActionId == KioskAction.ClockOut) day.LastOut = entry.At;
					}
				}
				else if (entry.ActionId == KioskAction.ClockOut) Of(DayOf(entry.At)).LastOut ??= entry.At;
				if (entry.ActionId == KioskAction.ClockIn) Of(DayOf(entry.At)).FirstIn ??= entry.At;
				open = entry.ActionId == KioskAction.ClockOut ? null : entry;
			}
			if (open != null)
			{
				var start = DayOf(open.At);
				Of(start).Remark = start >= today ? ClockedIn : NoClockOut;
			}
			return [.. days.Values];
		}
	}
}
