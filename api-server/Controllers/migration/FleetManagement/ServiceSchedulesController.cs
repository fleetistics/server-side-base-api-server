using api_server.Controllers.Base;
using api_server.Idempotency;
using db_model.FleetManagement;
using Microsoft.AspNetCore.Mvc;

namespace api_server.FleetManagement
{
	/// <summary>
	/// Fleet ▸ Maintenance: the service schedules of the caller's company. Any member of the company may read and write; every query is scoped to the CompanyId
	/// of the token. There is no delete. Errors: 400 <c>ValidationFailed</c>, <c>AssetNotFound</c>, <c>AssetSold</c> (on the field);
	/// 404 <c>ServiceScheduleNotFound</c>; 409 <c>ServiceScheduleChanged</c>.
	/// </summary>
	public class ServiceSchedulesController : AuthAPIController
	{
		public ServiceSchedulesController(IServiceSchedulesService schedules)
		{
			mSchedules = schedules;
		}

		/// <summary>
		/// One page of schedules of assets that are not Sold. View: pending (default), ordered, inactive. Due: overdue or week (pending only).
		/// Sort: due (default, most urgent first), number, asset, task, trigger, priority.
		/// </summary>
		[HttpGet("/api/fleet/service-schedules")]
		[ProducesResponseType(typeof(ServiceSchedulePageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetServiceSchedules([FromQuery] string? view, [FromQuery] string? due, [FromQuery] string? search, [FromQuery] string? sort,
			[FromQuery] bool descending, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken cancellationToken = default)
		{
			var size = Math.Clamp(pageSize, 1, ServiceScheduleLimits.PageSize);
			return Ok(await mSchedules.ListAsync(CompanyId, UserId, new ServiceScheduleQuery(view, due, search, sort, descending), Math.Max(page, 1), size, cancellationToken));
		}

		/// <summary>All schedules matching the same filters and sort.</summary>
		[HttpGet("/api/fleet/service-schedules/export")]
		[ProducesResponseType(typeof(ServiceScheduleExportDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> ExportServiceSchedules([FromQuery] string? view, [FromQuery] string? due, [FromQuery] string? search, [FromQuery] string? sort,
			[FromQuery] bool descending, CancellationToken cancellationToken)
		{
			return Ok(await mSchedules.ExportAsync(CompanyId, UserId, new ServiceScheduleQuery(view, due, search, sort, descending), cancellationToken));
		}

		[HttpGet("/api/fleet/service-schedules/{id:int}")]
		[ProducesResponseType(typeof(ServiceScheduleDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetServiceSchedule([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mSchedules.GetAsync(CompanyId, UserId, id, cancellationToken);
			return result.Outcome == ServiceScheduleOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>What Generate Order offers for a pending service: the asset's other pending services and the orders that can be archived.</summary>
		[HttpGet("/api/fleet/service-schedules/{id:int}/order-options")]
		[ProducesResponseType(typeof(ServiceOrderOptionsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> GetServiceOrderOptions([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mSchedules.OrderOptionsAsync(CompanyId, UserId, id, cancellationToken);
			return result.Outcome == ServiceScheduleOutcome.Done ? Ok(result.Value) : Failure(new ServiceScheduleResult(result.Outcome), result.Detail);
		}

		/// <summary>Adds a schedule. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/fleet/service-schedules")]
		[Idempotent]
		[ProducesResponseType(typeof(ServiceScheduleDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateServiceSchedule([FromBody] ServiceScheduleCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mSchedules.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == ServiceScheduleOutcome.Done ? Created($"/api/fleet/service-schedules/{result.Value!.Id}", result.Value) : Failure(result);
		}

		/// <summary>Changes the fields that are sent.</summary>
		[HttpPatch("/api/fleet/service-schedules/{id:int}")]
		[ProducesResponseType(typeof(ServiceScheduleDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PatchServiceSchedule([FromRoute] int id, [FromBody] ServiceSchedulePatchDto body, CancellationToken cancellationToken)
		{
			var result = await mSchedules.PatchAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == ServiceScheduleOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		private ObjectResult Failure(ServiceScheduleResult result, string? detail = null)
		{
			ObjectResult Field(string code, string field, string text) =>
				FailFields(StatusCodes.Status400BadRequest, code, text, new Dictionary<string, string[]> { [field] = [text] });
			return result.Outcome switch
			{
				ServiceScheduleOutcome.ServiceScheduleNotFound => Fail(StatusCodes.Status404NotFound, nameof(ServiceScheduleOutcome.ServiceScheduleNotFound), "There is no such service schedule."),
				ServiceScheduleOutcome.AssetNotFound => Field(nameof(ServiceScheduleOutcome.AssetNotFound), "AssetId", "That asset is not available."),
				ServiceScheduleOutcome.AssetSold => Field(nameof(ServiceScheduleOutcome.AssetSold), "AssetId", "That asset is sold."),
				ServiceScheduleOutcome.ValidationFailed => FailFields(StatusCodes.Status400BadRequest, nameof(ServiceScheduleOutcome.ValidationFailed), "Check the marked fields.", result.Errors!),
				ServiceScheduleOutcome.ServiceScheduleChanged => Fail(StatusCodes.Status409Conflict, nameof(ServiceScheduleOutcome.ServiceScheduleChanged), "Someone else changed this service schedule."),
				ServiceScheduleOutcome.ServiceInactive => Fail(StatusCodes.Status409Conflict, nameof(ServiceScheduleOutcome.ServiceInactive), "This service is not active."),
				ServiceScheduleOutcome.ServiceAlreadyOrdered => Fail(StatusCodes.Status409Conflict, nameof(ServiceScheduleOutcome.ServiceAlreadyOrdered), detail!),
				_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
			};
		}

		private readonly IServiceSchedulesService mSchedules;
	}
}
