using db_model.Jobs;

namespace api_server.Jobs
{
	public static class ProgressPhase
	{
		public const string Waiting = "waiting", Active = "active", Done = "done", None = "none";
	}

	public static class ProgressTone
	{
		public const string Green = "green", Amber = "amber", Red = "red", Slate = "slate";
	}

	/// <summary>A move of a job to another step, in the order it was made.</summary>
	public readonly record struct StepMove(short? From, short? To, DateTime At);

	/// <summary>Where a job stands against its plan. All times are UTC instants cut to the minute; the variance is in minutes.</summary>
	public sealed record ProgressResult(string Status, string Tone, string Phase, int? VarianceMinutes,
		DateTime? PlannedStart, DateTime? PlannedEnd, DateTime? ActualStart, DateTime? ActualEnd, DateTime? ExpectedEnd);

	/// <summary>The one place with the rules of Jobs &gt; Progress. Pure: no database and no clock.</summary>
	public static class JobProgress
	{
		/// <summary>Minutes a job may end after its planned end before it counts as late.</summary>
		public const int EndGraceMinutes = 10;
		/// <summary>Minutes a job may start after its planned start before it counts as late.</summary>
		public const int StartGraceMinutes = 15;
		/// <summary>The steps of phase "done".</summary>
		public static readonly short[] DoneSteps = [JobStep.Completed, JobStep.Invoiced, JobStep.Paid, JobStep.Closed];

		/// <summary>When the work started and ended, read from all moves: work can stop and go on, and a voided invoice moves to Completed again.</summary>
		public static (DateTime? Start, DateTime? End) Actual(IEnumerable<StepMove> moves)
		{
			DateTime? start = null, end = null;
			foreach (var move in moves)
			{
				switch (move.To)
				{
					case JobStep.OnSite when move.From == JobStep.Completed:
						end = null;
						break;
					case JobStep.OnSite:
						if (start == null || end != null) { start = move.At; end = null; }
						break;
					case JobStep.Completed:
						end ??= move.At;
						break;
					case JobStep.Request or JobStep.Quoted or JobStep.Approved or JobStep.Scheduled or JobStep.Dispatched or JobStep.EnRoute:
						start = end = null;
						break;
				}
			}
			return (start, end);
		}

		/// <summary>The job is not cancelled; a cancelled job has no progress.</summary>
		public static ProgressResult Evaluate(short step, DateTime? plannedStart, int durationMinutes, IEnumerable<StepMove> moves, DateTime now)
		{
			var (actualStart, actualEnd) = Actual(moves);
			actualStart = Minute(actualStart);
			actualEnd = Minute(actualEnd);
			now = Minute(now)!.Value;
			var start = Minute(plannedStart);
			var end = start?.AddMinutes(durationMinutes);

			ProgressResult Result(string status, string tone, string phase, int? variance = null, DateTime? expected = null) =>
				new(status, tone, phase, variance, start, end, actualStart, actualEnd, expected);

			switch (step)
			{
				case JobStep.OnHold:
				case JobStep.ReturnVisit:
					return Result(JobSteps.Name(step), ProgressTone.Slate, ProgressPhase.None);
				case var done when DoneSteps.Contains(done):
					{
						int? variance = end == null || actualEnd == null ? null : Minutes(actualEnd.Value - end.Value);
						return variance > EndGraceMinutes ? Result("Finished late", ProgressTone.Red, ProgressPhase.Done, variance)
							: Result("Completed", ProgressTone.Green, ProgressPhase.Done, variance);
					}
				case JobStep.OnSite:
					{
						if (start == null) return Result("On site", ProgressTone.Slate, ProgressPhase.Active);
						// Without a start the job counts from its planned start.
						var expected = (actualStart ?? start.Value).AddMinutes(durationMinutes);
						if (expected < now) expected = now;
						var over = Minutes(expected - end!.Value);
						var lateStart = actualStart != null && Minutes(actualStart.Value - start.Value) > StartGraceMinutes;
						var (status, tone) = over > EndGraceMinutes ? ("Behind schedule", ProgressTone.Red)
							: over > 0 || lateStart ? ("At risk", ProgressTone.Amber) : ("On schedule", ProgressTone.Green);
						return Result(status, tone, ProgressPhase.Active, over, expected);
					}
				default:
					{
						if (start == null) return Result("No time set", ProgressTone.Slate, ProgressPhase.None);
						var late = Minutes(now - start.Value);
						var (status, tone) = late > StartGraceMinutes ? ("Late start", ProgressTone.Red)
							: late > 0 ? ("Starting", ProgressTone.Amber) : ("Upcoming", ProgressTone.Slate);
						return Result(status, tone, ProgressPhase.Waiting, late);
					}
			}
		}

		private static DateTime? Minute(DateTime? at) => at == null ? null : new DateTime(at.Value.Ticks - at.Value.Ticks % TimeSpan.TicksPerMinute, DateTimeKind.Utc);

		private static int Minutes(TimeSpan span) => (int)span.TotalMinutes;
	}
}
