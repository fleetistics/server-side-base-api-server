using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CompanyModules
{
	/// <summary>
	/// Admin &gt; Connections: which modules the caller's company uses and has. Any signed-in user. Errors: 400 ValidationFailed, 404 ModuleNotFound, 403 NotAnAccount;
	/// 409 ServiceNotAvailable, TrialNotAvailable, NoPriceSet, AlreadyIncluded, AlreadyRequested, QuickOrderLimit, NothingToStop, StopAlreadyAsked.
	/// </summary>
	public class CompanyModulesController(ICompanyModulesService modules, ICompanyServicesService services) : AuthAPIController
	{
		private const string Route = "/api/company-modules";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(CompanyModulesDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCompanyModules(CancellationToken cancellationToken) => Ok(await modules.GetAsync(CompanyId, UserId, cancellationToken));

		[HttpGet(Route + "/history")]
		[ProducesResponseType(typeof(CompanyModuleHistoryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCompanyModuleHistory([FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await modules.HistoryAsync(CompanyId, Math.Clamp(page, 1, 1_000_000), cancellationToken));

		[HttpPut(Route + "/{key}")]
		[ProducesResponseType(typeof(CompanyModuleDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SetCompanyModule([FromRoute] string key, [FromBody] CompanyModuleSaveDto body, CancellationToken cancellationToken)
		{
			if (body.IsOn is not { } isOn)
				return FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Say whether the module is on.", new Dictionary<string, string[]> { ["IsOn"] = ["Required."] });
			var (outcome, module) = await modules.SetAsync(CompanyId, UserId, key, isOn, cancellationToken);
			return outcome == ServiceOutcome.Done ? Ok(module) : Failed(outcome);
		}

		[HttpGet(Route + "/plan")]
		[ProducesResponseType(typeof(CompanyPlanDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCompanyPlan(CancellationToken cancellationToken) => Ok(await services.PlanAsync(CompanyId, cancellationToken));

		[HttpPost(Route + "/{key}/trial")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> StartServiceTrial([FromRoute] string key, CancellationToken cancellationToken) =>
			Answer(await services.StartTrialAsync(CompanyId, UserId, key, cancellationToken));

		[HttpPost(Route + "/{key}/request")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> RequestService([FromRoute] string key, [FromBody] ServiceRequestDto body, CancellationToken cancellationToken) =>
			Answer(await services.RequestAsync(CompanyId, UserId, key, body.Quantity ?? 0, cancellationToken));

		[HttpPost(Route + "/{key}/stop-request")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> AskToStopService([FromRoute] string key, CancellationToken cancellationToken) =>
			Answer(await services.AskStopAsync(CompanyId, UserId, key, cancellationToken));

		private IActionResult Answer(ServiceOutcome outcome) => outcome == ServiceOutcome.Done ? NoContent() : Failed(outcome);

		private IActionResult Failed(ServiceOutcome outcome) => outcome switch
		{
			ServiceOutcome.ModuleNotFound => Fail(StatusCodes.Status404NotFound, nameof(ServiceOutcome.ModuleNotFound), "There is no such module."),
			ServiceOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the highlighted fields.",
				new Dictionary<string, string[]> { ["Quantity"] = ["Enter a whole number from 1 to 1,000,000."] }),
			ServiceOutcome.NotAnAccount => Fail(StatusCodes.Status403Forbidden, nameof(ServiceOutcome.NotAnAccount), "Contact Fleetistics to order this service."),
			ServiceOutcome.ServiceNotAvailable => Fail(StatusCodes.Status409Conflict, nameof(ServiceOutcome.ServiceNotAvailable), "Your company does not have this service."),
			ServiceOutcome.TrialNotAvailable => Fail(StatusCodes.Status409Conflict, nameof(ServiceOutcome.TrialNotAvailable), "A free trial is not available for this service."),
			ServiceOutcome.NoPriceSet => Fail(StatusCodes.Status409Conflict, nameof(ServiceOutcome.NoPriceSet), "No price is set for this service."),
			ServiceOutcome.AlreadyIncluded => Fail(StatusCodes.Status409Conflict, nameof(ServiceOutcome.AlreadyIncluded), "Your company already has this service."),
			ServiceOutcome.AlreadyRequested => Fail(StatusCodes.Status409Conflict, nameof(ServiceOutcome.AlreadyRequested), "This service is already requested."),
			ServiceOutcome.QuickOrderLimit => Fail(StatusCodes.Status409Conflict, nameof(ServiceOutcome.QuickOrderLimit), "You already have the most open requests this seller accepts. Wait for them to be handled."),
			ServiceOutcome.NothingToStop => Fail(StatusCodes.Status409Conflict, nameof(ServiceOutcome.NothingToStop), "No monthly charge is found for this service."),
			ServiceOutcome.StopAlreadyAsked => Fail(StatusCodes.Status409Conflict, nameof(ServiceOutcome.StopAlreadyAsked), "You asked in the last 24 hours."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};
	}
}
