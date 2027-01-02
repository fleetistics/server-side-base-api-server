using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.DemoAccounts
{
	/// <summary>
	/// The operator's staff prepare demo companies for prospects. Errors: 400 <c>ValidationFailed</c>; 403 <c>NotSiteOwner</c>; 404 <c>DemoNotFound</c>; 409
	/// <c>DemoChanged</c>, <c>DemoNotReady</c>, <c>DemoNotRunning</c>, <c>DemoNotCreated</c>.
	/// </summary>
	[TypeFilter(typeof(DemoSiteOwnerFilter))]
	public class DemoAccountsController(IDemoAccountService demos) : AuthAPIController
	{
		private const string Route = "/api/demo-accounts";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(DemoAccountListDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetDemos([FromQuery] DemoAccountQuery query, CancellationToken cancellationToken) => Ok(await demos.ListAsync(CompanyId, query, cancellationToken));

		[HttpGet(Route + "/profiles")]
		[ProducesResponseType(typeof(List<DemoProfileDto>), StatusCodes.Status200OK)]
		public IActionResult GetDemoProfiles() => Ok(demos.Profiles());

		[HttpGet(Route + "/industries")]
		[ProducesResponseType(typeof(List<DemoSectorDto>), StatusCodes.Status200OK)]
		public IActionResult GetDemoIndustries() => Ok(DemoSectors.All.Select(s => new DemoSectorDto { Code = s.Code, Label = s.Label, Profile = s.Profile }).ToList());

		[HttpGet(Route + "/settings")]
		[ProducesResponseType(typeof(DemoSettingsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetDemoSettings(CancellationToken cancellationToken) => Ok(await demos.GetSettingsAsync(CompanyId, cancellationToken));

		[HttpPut(Route + "/settings")]
		[ProducesResponseType(typeof(DemoSettingsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveDemoSettings([FromBody] DemoSettingsDto request, CancellationToken cancellationToken) =>
			Answer(await demos.SaveSettingsAsync(CompanyId, request, cancellationToken));

		[HttpGet(Route + "/{id:int}")]
		[ProducesResponseType(typeof(DemoAccountDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetDemo([FromRoute] int id, CancellationToken cancellationToken) => Answer(await demos.GetAsync(CompanyId, id, cancellationToken));

		[HttpPost(Route)]
		[ProducesResponseType(typeof(DemoAccountDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateDemo([FromBody] DemoAccountCreateDto request, CancellationToken cancellationToken) =>
			Answer(await demos.CreateAsync(CompanyId, UserId, request, cancellationToken));

		[HttpPost(Route + "/{id:int}/end")]
		[ProducesResponseType(typeof(DemoAccountDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> EndDemo([FromRoute] int id, [FromBody] DemoVersionDto request, CancellationToken cancellationToken) =>
			Answer(await demos.EndAsync(CompanyId, UserId, id, request.Version, cancellationToken));

		[HttpPost(Route + "/{id:int}/extend")]
		[ProducesResponseType(typeof(DemoAccountDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ExtendDemo([FromRoute] int id, [FromBody] DemoVersionDto request, CancellationToken cancellationToken) =>
			Answer(await demos.ExtendAsync(CompanyId, UserId, id, request.Version, cancellationToken));

		[HttpPost(Route + "/{id:int}/invitation")]
		[ProducesResponseType(typeof(DemoInviteResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> InviteToDemo([FromRoute] int id, [FromBody] DemoInviteDto request, CancellationToken cancellationToken) =>
			Answer(await demos.InviteAsync(CompanyId, UserId, id, request, Request.Headers.Origin.FirstOrDefault(), cancellationToken));

		private IActionResult Answer<T>(DemoResult<T> result) => result.Outcome switch
		{
			DemoOutcome.Done => Ok(result.Value),
			DemoOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", result.Errors!),
			DemoOutcome.DemoNotFound => Fail(StatusCodes.Status404NotFound, "DemoNotFound", "This demo was not found."),
			DemoOutcome.DemoChanged => Fail(StatusCodes.Status409Conflict, "DemoChanged", "Somebody changed this in the meantime. Load it again."),
			DemoOutcome.DemoNotReady => Fail(StatusCodes.Status409Conflict, "DemoNotReady", "An invitation can be sent only for a running demo."),
			DemoOutcome.DemoNotRunning => Fail(StatusCodes.Status409Conflict, "DemoNotRunning", "This is not possible in the state the demo is in."),
			DemoOutcome.DemoNotCreated => Fail(StatusCodes.Status409Conflict, "DemoNotCreated", "The demo could not be created."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};
	}

	/// <summary>For every signed-in user, about their own current company only: whether it is a demo and how long it lasts.</summary>
	public class MyDemoController(IDemoAccountService demos) : AuthAPIController
	{
		[HttpGet("/api/demo-accounts/mine")]
		[ProducesResponseType(typeof(MyDemoDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMyDemo(CancellationToken cancellationToken) => Ok(await demos.MineAsync(CompanyId, cancellationToken));
	}
}
