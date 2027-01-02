using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Inventory
{
	/// <summary>
	/// The purchase orders of the company of the session to its vendors; any signed-in user. What belongs to another company does not exist.
	/// Errors: 400 <c>ValidationFailed</c>; 404 <c>OrderNotFound</c>; 409 <c>OrderStatus</c>, <c>OrderChanged</c>, <c>PricesChanged</c>, <c>ItemArchived</c>,
	/// <c>ItemNotAdjustable</c>.
	/// </summary>
	public class VendorOrdersController(IVendorOrderService orders, IStockService stock) : InventoryController
	{
		private const string Route = "/api/inventory/vendor-orders";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(VendorOrderPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetVendorOrders([FromQuery] string? search, [FromQuery] short? status, [FromQuery] string? branch, [FromQuery] int page = 1,
			CancellationToken cancellationToken = default, [FromQuery] string? show = null) =>
			show is not (null or "open" or "active") ? UnknownShow()
				: Ok(await orders.ListAsync(CompanyId, UserId, new VendorOrderQuery(search, status, branch, show), Math.Clamp(page, 1, 1_000_000), cancellationToken));

		[HttpGet(Route + "/summary")]
		[ProducesResponseType(typeof(VendorOrderSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetVendorOrderSummary(CancellationToken cancellationToken) => Ok(await orders.SummaryAsync(CompanyId, UserId, cancellationToken));

		[HttpGet(Route + "/export")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "text/csv")]
		public async Task<IActionResult> ExportVendorOrders([FromQuery] string? search, [FromQuery] short? status, [FromQuery] string? branch, CancellationToken cancellationToken,
			[FromQuery] string? show = null) =>
			show is not (null or "open" or "active") ? UnknownShow()
				: File(await orders.ExportAsync(CompanyId, UserId, new VendorOrderQuery(search, status, branch, show), cancellationToken), "text/csv; charset=utf-8", "purchase-orders.csv");

		/// <summary>The items that can be ordered; with <c>ids</c> those items as they are now.</summary>
		[HttpGet(Route + "/items")]
		[ProducesResponseType(typeof(List<VendorOrderItemDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetVendorOrderItems([FromQuery] string? search, [FromQuery] int[]? ids, CancellationToken cancellationToken) =>
			Ok(await stock.OrderItemsAsync(CompanyId, UserId, ids?.Take(100).ToList(), search, cancellationToken));

		[HttpGet(Route + "/ship-to")]
		[ProducesResponseType(typeof(List<string>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetVendorOrderShipTo(CancellationToken cancellationToken) => Ok(await orders.ShipToAsync(CompanyId, cancellationToken));

		[HttpGet(Route + "/{id:int}")]
		[ProducesResponseType(typeof(VendorOrderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetVendorOrder([FromRoute] int id, CancellationToken cancellationToken) => Respond(await orders.GetAsync(CompanyId, UserId, id, cancellationToken));

		/// <summary>Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost(Route)]
		[ProducesResponseType(typeof(CreateVendorOrderResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateVendorOrder([FromBody] CreateVendorOrderDto body, CancellationToken cancellationToken) =>
			Respond(await orders.CreateAsync(CompanyId, UserId, body, cancellationToken));

		[HttpPut(Route + "/{id:int}")]
		[ProducesResponseType(typeof(VendorOrderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateVendorOrder([FromRoute] int id, [FromBody] UpdateVendorOrderDto body, CancellationToken cancellationToken) =>
			Respond(await orders.UpdateAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/issue")]
		[ProducesResponseType(typeof(VendorOrderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> IssueVendorOrder([FromRoute] int id, [FromBody] VendorOrderStepDto body, CancellationToken cancellationToken) =>
			Respond(await orders.IssueAsync(CompanyId, UserId, id, body, cancellationToken));

		/// <summary>Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost(Route + "/{id:int}/receipts")]
		[ProducesResponseType(typeof(VendorOrderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ReceiveVendorOrder([FromRoute] int id, [FromBody] ReceiveVendorOrderDto body, CancellationToken cancellationToken) =>
			Respond(await orders.ReceiveAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/close-short")]
		[ProducesResponseType(typeof(VendorOrderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CloseVendorOrderShort([FromRoute] int id, [FromBody] VendorOrderStepDto body, CancellationToken cancellationToken) =>
			Respond(await orders.CloseShortAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/cancel")]
		[ProducesResponseType(typeof(VendorOrderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CancelVendorOrder([FromRoute] int id, [FromBody] VendorOrderStepDto body, CancellationToken cancellationToken) =>
			Respond(await orders.CancelAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/archive")]
		[ProducesResponseType(typeof(VendorOrderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ArchiveVendorOrder([FromRoute] int id, [FromBody] VendorOrderStepDto body, CancellationToken cancellationToken) =>
			Respond(await orders.ArchiveAsync(CompanyId, UserId, id, body, cancellationToken));
	}
}
