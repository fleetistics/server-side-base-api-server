using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace api_server.FleetManagement
{
	/// <summary>
	/// Fleet ▸ Fuel (telematics part): fuel, distance, idle fuel and economy of the caller's devices over a range. Read-only; every user of the
	/// company sees every device. Errors: 400 <c>FleetFuelPeriodInvalid</c> (the detail says which rule), 400 <c>FleetFuelBranchInvalid</c> (the branch parameter), 400 <c>ValidationFailed</c> (a parameter is missing or not a number).
	/// </summary>
	public class FleetFuelController : AuthAPIController
	{
		public FleetFuelController(IFleetFuelService fleetFuel)
		{
			mFleetFuel = fleetFuel;
		}

		/// <summary>The figures for [from, to) in buckets of 1 or 7 days. <paramref name="from"/> and <paramref name="to"/> are unix seconds, rounded down to the hour. <paramref name="branch"/> (optional) is a unit id or "none": the figures then cover only the devices of the assets on that branch, or the devices without a branch.</summary>
		[HttpGet("/api/fleet/fuel")]
		[ProducesResponseType(typeof(FleetFuelDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetFuel([FromQuery, BindRequired] long from, [FromQuery, BindRequired] long to, [FromQuery, BindRequired] int bucketDays, [FromQuery] string? branch, CancellationToken cancellationToken)
		{
			var result = await mFleetFuel.GetAsync(CompanyId, UserId, from, to, bucketDays, branch, cancellationToken);
			return result.Outcome == FleetFuelOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Message);
		}

		private ObjectResult Failure(FleetFuelOutcome outcome, string? message) => outcome switch
		{
			FleetFuelOutcome.PeriodInvalid => Fail(StatusCodes.Status400BadRequest, "FleetFuelPeriodInvalid", message ?? "The period is not valid."),
			FleetFuelOutcome.BranchInvalid => Fail(StatusCodes.Status400BadRequest, "FleetFuelBranchInvalid", message ?? "The branch is not valid."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private readonly IFleetFuelService mFleetFuel;
	}
}
