using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace api_server.core
{
	/// <summary>
	/// The <c>code</c> extension every error response carries: a stable reason key the clients branch on
	/// (never on the message text). Endpoints set their own codes with BaseAPIController.Fail/FailFields;
	/// any ProblemDetails that reaches the client without one gets the generic code of its status from
	/// <see cref="EnsureCode"/> (wired in Program.cs AddProblemDetails and in GlobalExceptionHandler).
	/// </summary>
	public static class ProblemCodes
	{
		public const string Key = "code";

		public const string ValidationFailed = "ValidationFailed";
		public const string BadRequest = "BadRequest";
		public const string Unauthorized = "Unauthorized";
		public const string Forbidden = "Forbidden";
		public const string NotFound = "NotFound";
		public const string MethodNotAllowed = "MethodNotAllowed";
		public const string Conflict = "Conflict";
		public const string Gone = "Gone";
		public const string Unprocessable = "Unprocessable";
		public const string TooManyRequests = "TooManyRequests";
		public const string ServerError = "ServerError";
		// GlobalExceptionHandler: TUserMessageException / TNotAuthorizedException thrown below a controller.
		public const string UserMessage = "UserMessage";
		public const string NotAuthorized = "NotAuthorized";

		/// <summary>The generic code of an HTTP status, used when the endpoint gave no code of its own.</summary>
		public static string ForStatus(int status, bool hasFieldErrors = false) => status switch
		{
			StatusCodes.Status400BadRequest => hasFieldErrors ? ValidationFailed : BadRequest,
			StatusCodes.Status401Unauthorized => Unauthorized,
			StatusCodes.Status403Forbidden => Forbidden,
			StatusCodes.Status404NotFound => NotFound,
			StatusCodes.Status405MethodNotAllowed => MethodNotAllowed,
			StatusCodes.Status409Conflict => hasFieldErrors ? ValidationFailed : Conflict,
			StatusCodes.Status410Gone => Gone,
			StatusCodes.Status422UnprocessableEntity => Unprocessable,
			StatusCodes.Status429TooManyRequests => TooManyRequests,
			>= 500 => ServerError,
			_ => "Status" + status,
		};

		/// <summary>Adds the generic code of the problem's status when it carries none.</summary>
		public static void EnsureCode(ProblemDetails problem)
		{
			if (problem.Extensions.TryGetValue(Key, out var existing) && existing is string { Length: > 0 }) return;
			var hasFieldErrors = problem is HttpValidationProblemDetails { Errors.Count: > 0 };
			problem.Extensions[Key] = ForStatus(problem.Status ?? StatusCodes.Status500InternalServerError, hasFieldErrors);
		}
	}
}
