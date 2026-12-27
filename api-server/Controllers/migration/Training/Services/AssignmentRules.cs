using db_model.Training;

namespace api_server.Training
{
	public static class AssignmentState
	{
		public const short NotStarted = 1;
		public const short InProgress = 2;
		public const short Overdue = 3;
		public const short Passed = 4;
	}

	public sealed record AssignmentStanding(short StateId, DateTime? PassedAt, int? BestScore, int? ActiveAttemptId);

	/// <summary>Where a person stands with an assigned course. Every endpoint uses this one function.</summary>
	public static class AssignmentRules
	{
		/// <summary>
		/// From the person's attempts of the course, first match wins: passed (a pass not older than <see cref="TrainingAssignmentLimits.PassValidMonths"/>
		/// months before the assignment), overdue (today is after the due date), in progress (an open attempt at the current version, or one finished without
		/// passing since the assignment), not started. <paramref name="currentVersion"/> is null for a course that left the catalog: it is never overdue.
		/// </summary>
		public static AssignmentStanding StandingOf(IReadOnlyCollection<TrainingAttempt> attempts, int? currentVersion, DateTime assigned, DateOnly due, DateOnly today)
		{
			var from = assigned.AddMonths(-TrainingAssignmentLimits.PassValidMonths);
			var passedAt = attempts.Where(a => a.Passed && a.FinishedAt >= from).Max(a => a.FinishedAt);
			var open = attempts.Where(a => a.FinishedAt == null && a.CourseVersion == currentVersion).OrderByDescending(a => a.StartedAt).ThenByDescending(a => a.Id).FirstOrDefault();
			var failed = attempts.Where(a => !a.Passed && a.FinishedAt >= assigned).ToList();
			var state = passedAt != null ? AssignmentState.Passed
				: currentVersion != null && today > due ? AssignmentState.Overdue
				: open != null || failed.Count > 0 ? AssignmentState.InProgress
				: AssignmentState.NotStarted;
			int? best = state == AssignmentState.InProgress && open == null ? failed.Max(a => a.ScorePercent ?? 0) : null;
			return new AssignmentStanding(state, passedAt, best, open?.Id);
		}
	}
}
