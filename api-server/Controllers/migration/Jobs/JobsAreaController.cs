using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Jobs
{
	/// <summary>The errors of the Jobs area. A missing, foreign or deleted record gives the same 404.</summary>
	public abstract class JobsAreaController : AuthAPIController
	{
		protected IActionResult Respond<T>(JobResult<T> result)
		{
			if (result.Outcome == JobOutcome.Done) return Ok(result.Value);
			var (status, text) = result.Outcome switch
			{
				JobOutcome.Invalid => (StatusCodes.Status400BadRequest, "Check the highlighted fields."),
				JobOutcome.RequestNotFound => (StatusCodes.Status404NotFound, "That request does not exist."),
				JobOutcome.RequestConverted => (StatusCodes.Status409Conflict, "This request was converted and cannot be changed."),
				JobOutcome.RequestArchived => (StatusCodes.Status409Conflict, "This request is archived. Unarchive it first."),
				JobOutcome.RequestStatus => (StatusCodes.Status409Conflict, "The request's status does not allow this."),
				JobOutcome.RequestChanged => (StatusCodes.Status409Conflict, "Someone else changed this request. Load it again."),
				JobOutcome.JobNotFound => (StatusCodes.Status404NotFound, "That job does not exist."),
				JobOutcome.JobStep => (StatusCodes.Status409Conflict, "The job's step does not allow this."),
				JobOutcome.JobChanged => (StatusCodes.Status409Conflict, "Someone else changed this job. Load it again."),
				JobOutcome.QuoteNotFound => (StatusCodes.Status404NotFound, "That quote does not exist."),
				JobOutcome.QuoteStatus => (StatusCodes.Status409Conflict, "The quote's status does not allow this."),
				JobOutcome.QuoteChanged => (StatusCodes.Status409Conflict, "Someone else changed this quote. Load it again."),
				JobOutcome.QuoteExpired => (StatusCodes.Status409Conflict, "This quote has expired. Give it a new expiry date first."),
				JobOutcome.TaskNotFound => (StatusCodes.Status404NotFound, "That task does not exist."),
				JobOutcome.TaskChanged => (StatusCodes.Status409Conflict, "Someone else changed this task. Load it again."),
				_ => (StatusCodes.Status500InternalServerError, "Unexpected result."),
			};
			var code = result.Outcome == JobOutcome.Invalid ? "ValidationFailed" : result.Outcome.ToString();
			return result.Errors is { } errors ? FailFields(status, code, result.Message ?? text, errors) : Fail(status, code, result.Message ?? text);
		}
	}
}
