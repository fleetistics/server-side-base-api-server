using api_server.Auth;
using api_server.core;
using db_model.Companies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace api_server.Controllers.Base
{
	[Produces("application/json")]
	[ApiController]
	[Route("api/[controller]/[action]")]
	[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
	public class BaseAPIController : ControllerBase
	{
		protected BaseAPIController() { }



		// Every error response is an RFC 7807 ProblemDetails (ai-rules/controllers-business-logic.md §7):
		// status, title, detail (the sentence the user reads), code (a stable reason key the clients branch on),
		// errors (per field, only from FailFields) and traceId (added by AddProblemDetails() in Program.cs).

		/// <summary>An error answer. <paramref name="code"/> is a PascalCase reason key ("UserNotFound"), <paramref name="detail"/> is shown to the user as is.</summary>
		protected ObjectResult Fail(int status, string code, string detail, string? title = null)
		{
			var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status, title, detail: detail);
			problem.Extensions[ProblemCodes.Key] = code;
			return new ObjectResult(problem) { StatusCode = status };
		}

		/// <summary>An error answer whose messages belong to form fields, keyed by the request DTO property name (PascalCase).</summary>
		protected ObjectResult FailFields(int status, string code, string detail, IDictionary<string, string[]> errors, string? title = null)
		{
			var modelState = new ModelStateDictionary();
			foreach (var (field, messages) in errors)
			{
				foreach (var message in messages) modelState.AddModelError(field, message);
			}
			var problem = ProblemDetailsFactory.CreateValidationProblemDetails(HttpContext, modelState, status, title, detail: detail);
			problem.Extensions[ProblemCodes.Key] = code;
			return new ObjectResult(problem) { StatusCode = status };
		}
	}
}
