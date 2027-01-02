using api_server.Controllers.Base;
using api_server.Idempotency;
using db_model.FleetManagement;
using Microsoft.AspNetCore.Mvc;

namespace api_server.FleetManagement
{
	/// <summary>
	/// Fleet ▸ Maintenance Order: the maintenance orders of the caller's company. Any member of the company may read and write; every query is scoped to the CompanyId
	/// of the token. There is no delete. Errors: 400 <c>ValidationFailed</c>, <c>AssetNotFound</c>, <c>AssetSold</c>, <c>AssigneeNotMember</c> (on the field);
	/// 404 <c>WorkOrderNotFound</c>; 409 <c>WorkOrderChanged</c>. For orders that cover service schedules: 400 <c>ServiceScheduleNotFound</c>,
	/// <c>ServicesOfDifferentAssets</c>, <c>ServiceInactive</c>, <c>OrderCannotBeArchived</c>, <c>ServiceOnOtherOrder</c>, <c>WorkOrderHasServices</c>; 409 <c>ServiceAlreadyOrdered</c>.
	/// </summary>
	public class WorkOrdersController : AuthAPIController
	{
		public WorkOrdersController(IWorkOrdersService orders)
		{
			mOrders = orders;
		}

		/// <summary>One page of orders. Due: risk (not completed or archived, due today or earlier). AssetId: the orders of one asset; the answer then also counts the open ones. Sort: number (default, newest first), open (open first), asset, title, priority, assignee, source, due, status, completed.</summary>
		[HttpGet("/api/fleet/work-orders")]
		[ProducesResponseType(typeof(WorkOrderPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetWorkOrders([FromQuery] string? search, [FromQuery] short? statusId, [FromQuery] string? sort, [FromQuery] bool descending,
			[FromQuery] short? priorityId, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken cancellationToken = default, [FromQuery] string? due = null, [FromQuery] int? assetId = null)
		{
			if (due is not (null or WorkOrderRules.DueRisk)) return UnknownDue();
			var size = Math.Clamp(pageSize, 1, WorkOrderLimits.PageSize);
			return Ok(await mOrders.ListAsync(CompanyId, UserId, new WorkOrderQuery(search, statusId, sort, descending, priorityId, due, assetId), Math.Max(page, 1), size, cancellationToken));
		}

		/// <summary>The count of every status.</summary>
		[HttpGet("/api/fleet/work-orders/summary")]
		[ProducesResponseType(typeof(WorkOrderSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetWorkOrderSummary(CancellationToken cancellationToken)
		{
			return Ok(await mOrders.SummaryAsync(CompanyId, UserId, cancellationToken));
		}

		/// <summary>All orders matching the same filters and sort.</summary>
		[HttpGet("/api/fleet/work-orders/export")]
		[ProducesResponseType(typeof(WorkOrderExportDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> ExportWorkOrders([FromQuery] string? search, [FromQuery] short? statusId, [FromQuery] string? sort, [FromQuery] bool descending, [FromQuery] short? priorityId,
			CancellationToken cancellationToken, [FromQuery] string? due = null)
		{
			if (due is not (null or WorkOrderRules.DueRisk)) return UnknownDue();
			return Ok(await mOrders.ExportAsync(CompanyId, UserId, new WorkOrderQuery(search, statusId, sort, descending, priorityId, due), cancellationToken));
		}

		private IActionResult UnknownDue() =>
			FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the entries.", new Dictionary<string, string[]> { ["Due"] = ["There is no such filter."] });

		[HttpGet("/api/fleet/work-orders/{id:int}")]
		[ProducesResponseType(typeof(WorkOrderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetWorkOrder([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mOrders.GetAsync(CompanyId, UserId, id, cancellationToken);
			return result.Outcome == WorkOrderOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
		}

		/// <summary>An asset's facts and its orders, for the order window.</summary>
		[HttpGet("/api/fleet/work-orders/assets/{assetId:int}")]
		[ProducesResponseType(typeof(WorkOrderAssetDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetWorkOrderAsset([FromRoute] int assetId, CancellationToken cancellationToken)
		{
			var asset = await mOrders.AssetAsync(CompanyId, UserId, assetId, cancellationToken);
			return asset != null ? Ok(asset) : Fail(StatusCodes.Status404NotFound, nameof(WorkOrderOutcome.AssetNotFound), "There is no such asset.");
		}

		/// <summary>Adds an order. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/fleet/work-orders")]
		[Idempotent]
		[ProducesResponseType(typeof(WorkOrderDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateWorkOrder([FromBody] WorkOrderCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mOrders.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == WorkOrderOutcome.Done ? Created($"/api/fleet/work-orders/{result.Value!.Id}", result.Value) : Failure(result.Outcome);
		}

		/// <summary>One order for service schedules of an asset; the listed orders are archived with it. All of it happens or nothing. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/fleet/work-orders/from-services")]
		[Idempotent]
		[ProducesResponseType(typeof(WorkOrderDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateWorkOrderFromServices([FromBody] WorkOrderFromServicesDto body, CancellationToken cancellationToken)
		{
			var result = await mOrders.CreateFromServicesAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == WorkOrderOutcome.Done ? Created($"/api/fleet/work-orders/{result.Value!.Id}", result.Value) : Failure(result.Outcome, result.Detail);
		}

		/// <summary>Changes the fields that are sent and applies the action.</summary>
		[HttpPatch("/api/fleet/work-orders/{id:int}")]
		[ProducesResponseType(typeof(WorkOrderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PatchWorkOrder([FromRoute] int id, [FromBody] WorkOrderPatchDto body, CancellationToken cancellationToken)
		{
			var result = await mOrders.PatchAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == WorkOrderOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Detail);
		}

		/// <summary>Adds the good rows of a CSV file and names the others. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/fleet/work-orders/import")]
		[Idempotent]
		[ProducesResponseType(typeof(WorkOrderImportResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> ImportWorkOrders([FromBody] WorkOrderImportDto body, CancellationToken cancellationToken)
		{
			return Ok(await mOrders.ImportAsync(CompanyId, UserId, body, cancellationToken));
		}

		private ObjectResult Failure(WorkOrderOutcome outcome, string? detail = null)
		{
			ObjectResult Field(string code, string field, string text) =>
				FailFields(StatusCodes.Status400BadRequest, code, text, new Dictionary<string, string[]> { [field] = [text] });
			return outcome switch
			{
				WorkOrderOutcome.WorkOrderNotFound => Fail(StatusCodes.Status404NotFound, nameof(WorkOrderOutcome.WorkOrderNotFound), "There is no such maintenance order."),
				WorkOrderOutcome.AssetNotFound => Field(nameof(WorkOrderOutcome.AssetNotFound), "AssetId", "That asset is not available."),
				WorkOrderOutcome.AssetSold => Field(nameof(WorkOrderOutcome.AssetSold), "AssetId", "That asset is sold."),
				WorkOrderOutcome.AssetLosesView => Field(nameof(WorkOrderOutcome.AssetLosesView), "AssetId", "Choose a vehicle or person of your level, or leave this as it is."),
				WorkOrderOutcome.AssigneeLosesView => Field(nameof(WorkOrderOutcome.AssigneeLosesView), "AssigneeUserId", "Choose a vehicle or person of your level, or leave this as it is."),
				WorkOrderOutcome.AssigneeNotMember => Field(nameof(WorkOrderOutcome.AssigneeNotMember), "AssigneeUserId", "Choose an active member of your company."),
				WorkOrderOutcome.NoScheduledDate => Field("ValidationFailed", "ScheduledDate", "Pick a scheduled date first."),
				WorkOrderOutcome.NoAssignee => Field("ValidationFailed", "AssigneeUserId", "Assign a technician first."),
				WorkOrderOutcome.TimeWithoutDate => Field("ValidationFailed", "ScheduledTime", "A scheduled time needs a scheduled date."),
				WorkOrderOutcome.WorkOrderChanged => Fail(StatusCodes.Status409Conflict, nameof(WorkOrderOutcome.WorkOrderChanged), "Someone else changed this maintenance order."),
				WorkOrderOutcome.ServiceScheduleNotFound => Field(nameof(WorkOrderOutcome.ServiceScheduleNotFound), "ScheduleIds", "A chosen service is not available."),
				WorkOrderOutcome.ServicesOfDifferentAssets => Field(nameof(WorkOrderOutcome.ServicesOfDifferentAssets), "ScheduleIds", "The services of one order belong to one asset."),
				WorkOrderOutcome.ServiceInactive => Field(nameof(WorkOrderOutcome.ServiceInactive), "ScheduleIds", detail!),
				WorkOrderOutcome.ServiceAlreadyOrdered => Fail(StatusCodes.Status409Conflict, nameof(WorkOrderOutcome.ServiceAlreadyOrdered), detail!),
				WorkOrderOutcome.OrderCannotBeArchived => Field(nameof(WorkOrderOutcome.OrderCannotBeArchived), "Archive", "Only Draft and Approved orders of the same asset can be archived with the new one."),
				// 400 and not 409: the window and the board read 409 as "someone else changed the order".
				WorkOrderOutcome.ServiceOnOtherOrder => Field(nameof(WorkOrderOutcome.ServiceOnOtherOrder), "StatusId", detail!),
				WorkOrderOutcome.WorkOrderHasServices => Field(nameof(WorkOrderOutcome.WorkOrderHasServices), "AssetId", "This order covers services of its asset, so the asset cannot change."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
		}

		private readonly IWorkOrdersService mOrders;
	}
}
