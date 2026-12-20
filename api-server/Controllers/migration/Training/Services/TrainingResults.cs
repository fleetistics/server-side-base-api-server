namespace api_server.Training
{
	/// <summary>Why a training call did not finish. The name is the error <c>code</c> sent to the client.</summary>
	public enum TrainingOutcome
	{
		Done,
		/// <summary>The caller's company is not a SiteOwner.</summary>
		SiteOwnerOnly,
		/// <summary>The caller is not a training admin (SiteOwner, or a menu without the training dashboard).</summary>
		TrainingAdminOnly,
		CourseNotFound,
		/// <summary>A non-admin asked for a course of the admins track.</summary>
		AdminTrackOnly,
		AttemptNotFound,
		/// <summary>An attempt of someone else in the caller's company.</summary>
		NotAttemptOwner,
		/// <summary>The attempt is finished, or its course was updated since it started.</summary>
		AttemptFinished,
		/// <summary>A question of the slide already has an answer.</summary>
		AnswerLocked,
		ValidationFailed,
		PersonNotFound,
		FeedbackNotFound,
		ConcurrencyConflict,
	}

	/// <summary>The result of a training call. <c>Errors</c> is set for <see cref="TrainingOutcome.ValidationFailed"/>.</summary>
	public sealed record TrainingResult<T>(TrainingOutcome Outcome, T? Value = default, IDictionary<string, string[]>? Errors = null)
	{
		public static TrainingResult<T> Ok(T value) => new(TrainingOutcome.Done, value);
		public static TrainingResult<T> Fail(TrainingOutcome outcome, IDictionary<string, string[]>? errors = null) => new(outcome, default, errors);
		public static TrainingResult<T> Invalid(string field, string message) => new(TrainingOutcome.ValidationFailed, default, new Dictionary<string, string[]> { [field] = [message] });
	}
}
