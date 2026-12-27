using db_model.FleetManagement;

namespace api_server.FleetManagement
{
	public enum ServiceDueState : short { Overdue = 1, Week = 2, Later = 3, NoReading = 4 }

	public enum ServiceTrigger : short { Recurring = 1, Meter = 2 }

	/// <summary>
	/// What is due for one schedule. Only the values of the deciding interval are set: DueDate and DaysLeft for time, else the remaining metres or seconds.
	/// Urgency puts time and meters on one scale: below 0 is overdue, up to 1 is due this week, above 1 is later; infinite without a reading.
	/// </summary>
	public sealed record ServiceDueResult(ServiceDueState State, ServiceTrigger Trigger, double Urgency, DateOnly? DueDate, int? DaysLeft,
		double? RemainingMeters, double? RemainingEngineSeconds, bool NoOdometer, bool NoEngine);

	/// <summary>The one due calculation of service schedules. Pure: no database and no clock.</summary>
	public static class ServiceDue
	{
		/// <summary>A time interval is due this week when at most this many days are left.</summary>
		public const int DueSoonDays = 7;
		/// <summary>A meter interval is due this week when at most this share of the interval is left.</summary>
		public const double DueSoonMeterShare = 0.10;

		/// <param name="odometerMeters">The asset's current odometer, null when there is no reading.</param>
		/// <param name="engineSeconds">The asset's current engine time, null when there is no reading.</param>
		/// <param name="today">The company's day.</param>
		public static ServiceDueResult Calculate(FleetServiceSchedule schedule, double? odometerMeters, double? engineSeconds, DateOnly today)
		{
			ServiceDueResult? best = null;
			var noOdometer = false;
			var noEngine = false;
			// The first of two equally urgent intervals stays: time, then distance, then engine time.
			void Take(double urgency, ServiceTrigger trigger, DateOnly? due = null, int? days = null, double? meters = null, double? seconds = null)
			{
				if (best == null || urgency < best.Urgency)
					best = new(urgency < 0 ? ServiceDueState.Overdue : urgency <= 1 ? ServiceDueState.Week : ServiceDueState.Later, trigger, urgency, due, days, meters, seconds, false, false);
			}

			if (schedule is { TimeValue: { } value, LastServiceDate: { } last })
			{
				// Always from the stored last date, so month ends do not drift.
				var due = schedule.TimeUnitId == ServiceTimeUnit.Months ? last.AddMonths(value) : last.AddDays(value);
				var days = due.DayNumber - today.DayNumber;
				Take((double)days / DueSoonDays, ServiceTrigger.Recurring, due: due, days: days);
			}
			if (schedule is { DistanceIntervalMeters: { } distance, LastServiceMeters: { } lastMeters })
			{
				if (odometerMeters is { } now)
				{
					var remaining = Whole(lastMeters + distance - now);
					Take(remaining / (distance * DueSoonMeterShare), ServiceTrigger.Meter, meters: remaining);
				}
				else noOdometer = true;
			}
			if (schedule is { EngineIntervalSeconds: { } hours, LastServiceEngineSeconds: { } lastSeconds })
			{
				if (engineSeconds is { } now)
				{
					var remaining = Whole(lastSeconds + hours - now);
					Take(remaining / (hours * DueSoonMeterShare), ServiceTrigger.Meter, seconds: remaining);
				}
				else noEngine = true;
			}

			best ??= new(ServiceDueState.NoReading, ServiceTrigger.Meter, double.PositiveInfinity, null, null, null, null, false, false);
			return best with { NoOdometer = noOdometer, NoEngine = noEngine };
		}

		/// <summary>The default order: most urgent first, then highest priority, then number.</summary>
		public static IOrderedEnumerable<T> InOrder<T>(IEnumerable<T> rows, Func<T, double> urgency, Func<T, short> priority, Func<T, int> number) =>
			rows.OrderBy(urgency).ThenByDescending(priority).ThenBy(number);

		// Whole metres or seconds before any comparison; adding 0 turns -0 into 0.
		private static double Whole(double value) => Math.Round(value, MidpointRounding.AwayFromZero) + 0.0;
	}
}
