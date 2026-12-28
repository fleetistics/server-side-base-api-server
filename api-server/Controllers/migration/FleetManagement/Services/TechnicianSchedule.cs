using db_model.FleetManagement;

namespace api_server.FleetManagement
{
	/// <summary>An open scheduled order of a person, in the company's clock time.</summary>
	public sealed record ScheduledOrder(DateOnly Date, TimeOnly? Time, decimal? EstimatedHours);

	/// <summary>The free times of one technician. Pure: no database and no clock; every time is the company's clock time.</summary>
	public static class TechnicianSchedule
	{
		public const int Days = 7;
		public const int PerPerson = 6;
		private const double DefaultHours = 2;
		private static readonly TimeSpan DayStart = TimeSpan.FromHours(8);
		private static readonly (TimeSpan From, TimeSpan To)[] WorkingHours = [(TimeSpan.FromHours(8), TimeSpan.FromHours(12)), (TimeSpan.FromHours(13), TimeSpan.FromHours(17))];
		private static readonly int[] Blocks = [8, 10, 13, 15];
		private const int BlockHours = 2;

		/// <summary>The qualification an order's category asks for; null lists every technician. "All Systems" qualifies for everything.</summary>
		public static short? QualificationFor(short? categoryId) => categoryId switch
		{
			null => null,
			1 or 6 or 7 => TechnicianQualification.WheelsAndBrakes,   // Brakes, Tires, Suspension
			2 or 3 or 9 => TechnicianQualification.Engine,            // Engine, Transmission, Fluids
			4 or 5 or 11 => TechnicianQualification.SafetyAndDiagnostics, // Electrical, HVAC, Safety Equipment
			_ => TechnicianQualification.AllSystems,                  // Body, Hydraulics, Other
		};

		public static bool IsQualified(short[] qualifications, short? categoryId) =>
			QualificationFor(categoryId) is not { } needed || qualifications.Contains(needed) || qualifications.Contains(TechnicianQualification.AllSystems);

		/// <summary>The first free blocks of today and the next six days. Clocked Out gets none; a status that is not recorded blocks nothing.</summary>
		public static List<DateTime> FreeTimes(string status, DateOnly? timeOffFrom, DateOnly? timeOffTo, IReadOnlyCollection<ScheduledOrder> orders, DateTime now)
		{
			var free = new List<DateTime>();
			if (status == TechnicianState.ClockedOut) return free;
			var today = DateOnly.FromDateTime(now);
			var last = today.AddDays(Days - 1);
			var busy = orders.SelectMany(o => Busy(o, today, last)).ToList();
			for (var day = today; day <= last; day = day.AddDays(1))
			{
				if (IsWeekend(day) || (day >= timeOffFrom && day <= timeOffTo)) continue;
				foreach (var hour in Blocks)
				{
					var start = day.ToDateTime(new TimeOnly(hour, 0));
					var end = start.AddHours(BlockHours);
					if (start <= now || busy.Any(b => b.From < end && b.To > start)) continue;
					free.Add(start);
					if (free.Count == PerPerson) return free;
				}
			}
			return free;
		}

		/// <summary>
		/// The time an order takes: its estimated hours, two without. From a start inside the working hours it goes on in the next working hours (lunch and weekends
		/// skipped); from a start outside them it is plain clock time. Only what reaches into the asked days matters.
		/// </summary>
		public static IEnumerable<(DateTime From, DateTime To)> Busy(ScheduledOrder order, DateOnly first, DateOnly last)
		{
			var hours = order.EstimatedHours is { } estimated and > 0 ? (double)estimated : DefaultHours;
			var start = order.Date.ToDateTime(order.Time ?? TimeOnly.FromTimeSpan(DayStart));
			var left = TimeSpan.FromHours(hours);
			if (IsWeekend(order.Date) || !WorkingHours.Any(w => start.TimeOfDay >= w.From && start.TimeOfDay < w.To))
			{
				yield return (start, start + left);
				yield break;
			}
			for (var day = order.Date; left > TimeSpan.Zero && day <= last; day = day.AddDays(1))
			{
				if (IsWeekend(day)) continue;
				foreach (var (from, to) in WorkingHours)
				{
					var begin = day.ToDateTime(TimeOnly.FromTimeSpan(from));
					var end = day.ToDateTime(TimeOnly.FromTimeSpan(to));
					if (start > begin) begin = start;
					if (begin >= end) continue;
					var taken = end - begin < left ? end - begin : left;
					left -= taken;
					if (day >= first) yield return (begin, begin + taken);
					if (left <= TimeSpan.Zero) yield break;
				}
			}
		}

		private static bool IsWeekend(DateOnly day) => day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
	}
}
