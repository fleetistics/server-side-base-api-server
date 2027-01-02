using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Rideshare
{
	/// <summary>
	/// Key boxes and breakdown help, scoped to the token's company. Errors: 400 ValidationFailed, 403 SupervisorRequired, 404 KeyBoxNotFound or
	/// AssetNotFound, 409 Changed or SerialTaken.
	/// </summary>
	public class RideshareKeysController(IRideshareKeyBoxService service) : AuthAPIController
	{
		private const string Boxes = "/api/rideshare/key-boxes";
		private const string Breakdown = "/api/rideshare/breakdown-help";

		[HttpGet(Boxes)]
		[ProducesResponseType(typeof(RideshareKeyBoxListDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetRideshareKeyBoxes(CancellationToken cancellationToken) =>
			Answer(await service.ListAsync(CompanyId, UserId, cancellationToken));

		[HttpGet(Boxes + "/{id:int}/code")]
		[ProducesResponseType(typeof(RideshareKeyBoxCodeDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetRideshareKeyBoxCode([FromRoute] int id, CancellationToken cancellationToken)
		{
			Response.Headers.CacheControl = "no-store";
			return Answer(await service.CodeAsync(CompanyId, UserId, id, cancellationToken));
		}

		[HttpPost(Boxes)]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateRideshareKeyBox([FromBody] RideshareKeyBoxSaveDto body, CancellationToken cancellationToken) =>
			Done(await service.SaveAsync(CompanyId, UserId, null, body, cancellationToken));

		[HttpPut(Boxes + "/{id:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveRideshareKeyBox([FromRoute] int id, [FromBody] RideshareKeyBoxSaveDto body, CancellationToken cancellationToken) =>
			Done(await service.SaveAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpDelete(Boxes + "/{id:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> RemoveRideshareKeyBox([FromRoute] int id, [FromQuery] string? version, CancellationToken cancellationToken) =>
			Done(await service.RemoveAsync(CompanyId, UserId, id, version, cancellationToken));

		[HttpGet(Breakdown)]
		[ProducesResponseType(typeof(RideshareBreakdownDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetRideshareBreakdownHelp(CancellationToken cancellationToken) =>
			Ok(await service.BreakdownAsync(CompanyId, UserId, cancellationToken));

		[HttpPut(Breakdown)]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveRideshareBreakdownHelp([FromBody] RideshareBreakdownSaveDto body, CancellationToken cancellationToken) =>
			Done(await service.SaveBreakdownAsync(CompanyId, UserId, body, cancellationToken));

		private IActionResult Answer<T>(RideshareKeyResult<T> result) => result.Code == null ? Ok(result.Value) : Refusal(result.Status, result.Code, result.Detail!, result.Errors);

		private IActionResult Done(RideshareKeyResult<bool> result) => result.Code == null ? NoContent() : Refusal(result.Status, result.Code, result.Detail!, result.Errors);

		private ObjectResult Refusal(int status, string code, string detail, Dictionary<string, string[]>? errors) =>
			errors != null ? FailFields(status, code, detail, errors) : Fail(status, code, detail);
	}
}
