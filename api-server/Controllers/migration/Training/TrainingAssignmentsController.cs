using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Training
{
	/// <summary>
	/// Course assignments of the company of the session. All need a training admin except <c>my</c>. What belongs to another company does not exist.
	/// Errors: 400 <c>ValidationFailed</c>; 403 <c>TrainingAdminOnly</c>; 404 <c>AssignmentNotFound</c>; 409 <c>AssignmentChanged</c>, <c>NobodyToAssign</c>.
	/// </summary>
	public class TrainingAssignmentsController(ITrainingAssignmentService assignments) : AuthAPIController
	{
		[HttpGet("/api/training/assignments/summary")]
		[ProducesResponseType(typeof(AssignmentSummaryDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetAssignmentSummary(CancellationToken cancellationToken) => Respond(await assignments.SummaryAsync(UserId, CompanyId, cancellationToken));

		/// <summary>The courses that have an assignment.</summary>
		[HttpGet("/api/training/assignments/courses")]
		[ProducesResponseType(typeof(List<AssignmentCourseRowDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetAssignmentCourses(CancellationToken cancellationToken) => Respond(await assignments.CoursesAsync(UserId, CompanyId, cancellationToken));

		[HttpGet("/api/training/assignments/courses/{courseId}")]
		[ProducesResponseType(typeof(AssignmentCourseDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetAssignmentCourse([FromRoute] string courseId, CancellationToken cancellationToken) =>
			Respond(await assignments.CourseAsync(UserId, CompanyId, courseId, cancellationToken));

		/// <summary>Twenty people a page; the overdue ones first. Open: only those with a course not passed.</summary>
		[HttpGet("/api/training/assignments/people")]
		[ProducesResponseType(typeof(AssignmentPeoplePageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetAssignmentPeople([FromQuery] string? search, [FromQuery] bool overdue = false, [FromQuery] int page = 1, CancellationToken cancellationToken = default,
			[FromQuery] bool open = false) =>
			Respond(await assignments.PeopleAsync(UserId, CompanyId, search, overdue, Math.Clamp(page, 1, 10_000), cancellationToken, open));

		[HttpGet("/api/training/assignments/options")]
		[ProducesResponseType(typeof(AssignmentOptionsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetAssignmentOptions(CancellationToken cancellationToken) => Respond(await assignments.OptionsAsync(UserId, CompanyId, cancellationToken));

		[HttpGet("/api/training/assignments/members")]
		[ProducesResponseType(typeof(List<AssignmentMemberDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetAssignmentMembers([FromQuery] string? search, CancellationToken cancellationToken) =>
			Respond(await assignments.MembersAsync(UserId, CompanyId, search, cancellationToken));

		/// <summary>Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost("/api/training/assignments")]
		[ProducesResponseType(typeof(CreateAssignmentResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateAssignment([FromBody] CreateAssignmentDto body, CancellationToken cancellationToken) =>
			Respond(await assignments.CreateAsync(UserId, CompanyId, body, cancellationToken));

		[HttpPut("/api/training/assignments/{id:int}/due-date")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ChangeAssignmentDueDate([FromRoute] int id, [FromBody] ChangeAssignmentDueDateDto body, CancellationToken cancellationToken) =>
			Changed(await assignments.ChangeDueDateAsync(UserId, CompanyId, id, body, cancellationToken));

		[HttpPost("/api/training/assignments/{id:int}/cancel")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CancelAssignment([FromRoute] int id, [FromBody] CancelAssignmentDto body, CancellationToken cancellationToken) =>
			Changed(await assignments.CancelAsync(UserId, CompanyId, id, body, cancellationToken));

		/// <summary>The caller's own assignments that are not passed.</summary>
		[HttpGet("/api/training/assignments/my")]
		[ProducesResponseType(typeof(List<MyAssignmentDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMyAssignments(CancellationToken cancellationToken) => Ok(await assignments.MyAsync(UserId, CompanyId, cancellationToken));

		private IActionResult Respond<T>(AssignmentResult<T> result) => result.Outcome == AssignmentOutcome.Done ? Ok(result.Value) : Failure(result);

		private IActionResult Changed(AssignmentResult<bool> result) => result.Outcome == AssignmentOutcome.Done ? NoContent() : Failure(result);

		private ObjectResult Failure<T>(AssignmentResult<T> result)
		{
			var code = result.Outcome.ToString();
			return result.Outcome switch
			{
				AssignmentOutcome.TrainingAdminOnly => Fail(StatusCodes.Status403Forbidden, code, "Only training admins can open this."),
				AssignmentOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the highlighted fields.", result.Errors!),
				AssignmentOutcome.AssignmentNotFound => Fail(StatusCodes.Status404NotFound, code, "That assignment was not found."),
				AssignmentOutcome.AssignmentChanged => Fail(StatusCodes.Status409Conflict, code, "Someone else changed this assignment. Reload it and try again."),
				AssignmentOutcome.NobodyToAssign => Fail(StatusCodes.Status409Conflict, code, "There is nobody to assign: everyone has passed or already has this course open."),
				_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
			};
		}
	}
}
