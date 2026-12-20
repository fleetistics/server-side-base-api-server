using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Training
{
	/// <summary>
	/// In-app training (Support &amp; Training &gt; Training and Portal Admin &gt; Training). Everything is scoped to the token's company and user; no endpoint takes a company id.
	/// Three levels: any signed-in user (own courses, attempts and record, feedback), a company admin (dashboard, people, anyone's record in the company), the SiteOwner (all feedback, course checks).
	/// Thin HTTP layer: rules live in the training services. Errors are ProblemDetails; the <c>code</c> is one of SiteOwnerOnly (403), TrainingAdminOnly (403), AdminTrackOnly (403), NotAttemptOwner (403),
	/// CourseNotFound, AttemptNotFound, PersonNotFound, FeedbackNotFound (404), AttemptFinished, AnswerLocked, ConcurrencyConflict (409), ValidationFailed (400).
	/// </summary>
	public class TrainingController : AuthAPIController
	{
		public TrainingController(ITrainingLearnerService learner, ITrainingDashboardService dashboard, ITrainingAdminService admin)
		{
			mLearner = learner;
			mDashboard = dashboard;
			mAdmin = admin;
		}

		/// <summary>The caller's courses with their status and the progress chart series. The admins track is listed only for an admin.</summary>
		[HttpGet("/api/training/my")]
		[ProducesResponseType(typeof(MyTrainingDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMy(CancellationToken cancellationToken) => Respond(await mLearner.MyAsync(UserId, CompanyId, cancellationToken));

		/// <summary>Starts an attempt, or returns the same attempt for the same <c>RequestId</c>, or the open one at the current course version.</summary>
		[HttpPost("/api/training/attempts")]
		[ProducesResponseType(typeof(TrainingAttemptDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> StartAttempt([FromBody] StartTrainingAttemptDto body, CancellationToken cancellationToken) =>
			Respond(await mLearner.StartAttemptAsync(UserId, CompanyId, body, cancellationToken));

		/// <summary>An attempt with its slides. Questions not answered yet carry no answer key.</summary>
		[HttpGet("/api/training/attempts/{attemptId:int}")]
		[ProducesResponseType(typeof(TrainingAttemptDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetAttempt([FromRoute] int attemptId, CancellationToken cancellationToken) =>
			Respond(await mLearner.GetAttemptAsync(UserId, CompanyId, attemptId, cancellationToken));

		/// <summary>Grades and saves the answers of one slide. Answers are final. The last answer of the course finishes the attempt.</summary>
		[HttpPost("/api/training/attempts/{attemptId:int}/answers")]
		[ProducesResponseType(typeof(SubmitAnswersResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SubmitAnswers([FromRoute] int attemptId, [FromBody] SubmitAnswersDto body, CancellationToken cancellationToken) =>
			Respond(await mLearner.SubmitAnswersAsync(UserId, CompanyId, attemptId, body, cancellationToken));

		/// <summary>A person's training record: your own, or any member's of your company for an admin.</summary>
		[HttpGet("/api/training/people/{userId:int}")]
		[ProducesResponseType(typeof(TrainingPersonRecordDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetPerson([FromRoute] int userId, CancellationToken cancellationToken) =>
			Respond(await mLearner.GetPersonAsync(UserId, CompanyId, userId, cancellationToken));

		/// <summary>Files a report about a slide (error, suggestion, or automatic). The same <c>RequestId</c> returns the same report.</summary>
		[HttpPost("/api/training/feedback")]
		[ProducesResponseType(typeof(TrainingFeedbackReceiptDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> PostFeedback([FromBody] PostTrainingFeedbackDto body, CancellationToken cancellationToken) =>
			Respond(await mLearner.PostFeedbackAsync(UserId, CompanyId, body, cancellationToken));

		/// <summary>Company admin: KPIs, drill-down lists, timeline, scatter, per-course analytics and the hardest questions. Filters: period, track, courseId, userId.</summary>
		[HttpGet("/api/training/dashboard")]
		[ProducesResponseType(typeof(TrainingDashboardDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetDashboard([FromQuery] TrainingDashboardQuery query, CancellationToken cancellationToken) =>
			Respond(await mDashboard.DashboardAsync(UserId, CompanyId, query, cancellationToken));

		/// <summary>Company admin: the company's people with their training standing, filtered, sorted and paged on the server.</summary>
		[HttpGet("/api/training/people")]
		[ProducesResponseType(typeof(TrainingPeoplePageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetPeople([FromQuery] TrainingPeopleQuery query, CancellationToken cancellationToken) =>
			Respond(await mDashboard.PeopleAsync(UserId, CompanyId, query, cancellationToken));

		/// <summary>Company admin: the same people (all pages) as a CSV file (UTF-8 with a byte-order mark). Same query and the same 400 errors.</summary>
		[HttpGet("/api/training/people/export")]
		[ProducesResponseType(StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> ExportPeople([FromQuery] TrainingPeopleQuery query, CancellationToken cancellationToken)
		{
			var result = await mDashboard.ExportPeopleAsync(UserId, CompanyId, query, cancellationToken);
			return result.Outcome == TrainingOutcome.Done ? File(result.Value.Content, "text/csv; charset=utf-8", result.Value.FileName) : Failure(result);
		}

		/// <summary>SiteOwner: every feedback report of every company, open ones first.</summary>
		[HttpGet("/api/training/feedback")]
		[ProducesResponseType(typeof(TrainingFeedbackDto[]), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetFeedback(CancellationToken cancellationToken) => Respond(await mAdmin.ListFeedbackAsync(CompanyId, cancellationToken));

		/// <summary>SiteOwner: sets the status and/or admin note of a report. Needs the <c>Version</c> last read.</summary>
		[HttpPut("/api/training/feedback/{id:int}")]
		[ProducesResponseType(typeof(TrainingFeedbackDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PutFeedback([FromRoute] int id, [FromBody] UpdateTrainingFeedbackDto body, CancellationToken cancellationToken) =>
			Respond(await mAdmin.UpdateFeedbackAsync(CompanyId, UserId, id, body, cancellationToken));

		/// <summary>SiteOwner: runs the course checks (with the portal's hook manifest) and the in-memory self-tests. Writes nothing.</summary>
		[HttpPost("/api/training/checks/run")]
		[ProducesResponseType(typeof(TrainingChecksResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> RunChecks([FromBody] RunTrainingChecksDto? body, CancellationToken cancellationToken) =>
			Respond(await mAdmin.RunChecksAsync(CompanyId, body ?? new RunTrainingChecksDto(), cancellationToken));

		private IActionResult Respond<T>(TrainingResult<T> result) => result.Outcome == TrainingOutcome.Done ? Ok(result.Value) : Failure(result);

		private ObjectResult Failure<T>(TrainingResult<T> result) => result.Outcome switch
		{
			TrainingOutcome.SiteOwnerOnly => Fail(StatusCodes.Status403Forbidden, nameof(TrainingOutcome.SiteOwnerOnly), "Only the site owner can do this."),
			TrainingOutcome.TrainingAdminOnly => Fail(StatusCodes.Status403Forbidden, nameof(TrainingOutcome.TrainingAdminOnly), "Only training admins can open this."),
			TrainingOutcome.AdminTrackOnly => Fail(StatusCodes.Status403Forbidden, nameof(TrainingOutcome.AdminTrackOnly), "This course is for admins."),
			TrainingOutcome.NotAttemptOwner => Fail(StatusCodes.Status403Forbidden, nameof(TrainingOutcome.NotAttemptOwner), "That attempt belongs to someone else."),
			TrainingOutcome.CourseNotFound => Fail(StatusCodes.Status404NotFound, nameof(TrainingOutcome.CourseNotFound), "That course was not found."),
			TrainingOutcome.AttemptNotFound => Fail(StatusCodes.Status404NotFound, nameof(TrainingOutcome.AttemptNotFound), "That attempt was not found."),
			TrainingOutcome.PersonNotFound => Fail(StatusCodes.Status404NotFound, nameof(TrainingOutcome.PersonNotFound), "That person was not found."),
			TrainingOutcome.FeedbackNotFound => Fail(StatusCodes.Status404NotFound, nameof(TrainingOutcome.FeedbackNotFound), "That report was not found."),
			TrainingOutcome.AttemptFinished => Fail(StatusCodes.Status409Conflict, nameof(TrainingOutcome.AttemptFinished), "This attempt is finished or the course was updated. Start the course again."),
			TrainingOutcome.AnswerLocked => Fail(StatusCodes.Status409Conflict, nameof(TrainingOutcome.AnswerLocked), "Answers for this slide were already submitted and cannot be changed."),
			TrainingOutcome.ConcurrencyConflict => Fail(StatusCodes.Status409Conflict, nameof(TrainingOutcome.ConcurrencyConflict), "Someone else changed this report. Reload it and try again."),
			TrainingOutcome.ValidationFailed => FailFields(StatusCodes.Status400BadRequest, nameof(TrainingOutcome.ValidationFailed), "Some of the values are not valid.", result.Errors ?? new Dictionary<string, string[]>()),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};

		private readonly ITrainingLearnerService mLearner;
		private readonly ITrainingDashboardService mDashboard;
		private readonly ITrainingAdminService mAdmin;
	}
}
