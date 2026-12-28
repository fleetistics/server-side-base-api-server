using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Inventory
{
	/// <summary>
	/// Who has which item, for the company of the session; any signed-in user. What belongs to another company does not exist.
	/// Errors: 400 <c>ValidationFailed</c>; 404 <c>CheckoutNotFound</c>, <c>StockItemNotFound</c>, <c>AssemblyNotFound</c>;
	/// 409 <c>NotEnoughStock</c>, <c>ItemNotAdjustable</c>, <c>AssemblyChanged</c>, <c>AssemblyArchived</c>, <c>AlreadyReturned</c>.
	/// </summary>
	public class CheckoutsController(ICheckoutService checkouts, IStockService stock) : InventoryController
	{
		[HttpGet("/api/inventory/checkouts")]
		[ProducesResponseType(typeof(CheckoutPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCheckouts([FromQuery] string? status, [FromQuery] int? person, [FromQuery] string? branch, [FromQuery] string? search,
			[FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await checkouts.ListAsync(CompanyId, new CheckoutQuery(status, person, branch, search), Math.Clamp(page, 1, 1_000_000), cancellationToken));

		[HttpGet("/api/inventory/checkouts/summary")]
		[ProducesResponseType(typeof(CheckoutSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCheckoutSummary(CancellationToken cancellationToken) => Ok(await checkouts.SummaryAsync(CompanyId, cancellationToken));

		[HttpGet("/api/inventory/checkouts/people")]
		[ProducesResponseType(typeof(List<CheckoutPersonDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCheckoutPeople(CancellationToken cancellationToken) => Ok(await checkouts.PeopleAsync(CompanyId, cancellationToken));

		[HttpGet("/api/inventory/checkouts/items")]
		[ProducesResponseType(typeof(List<CheckoutItemOptionDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCheckoutItems([FromQuery] string? search, CancellationToken cancellationToken) =>
			Ok(await stock.CheckoutItemsAsync(CompanyId, search, cancellationToken));

		[HttpGet("/api/inventory/checkouts/{id:int}")]
		[ProducesResponseType(typeof(CheckoutDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetCheckout([FromRoute] int id, CancellationToken cancellationToken) => Respond(await checkouts.GetAsync(CompanyId, id, cancellationToken));

		/// <summary>Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost("/api/inventory/checkouts")]
		[ProducesResponseType(typeof(CreateCheckoutResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateCheckout([FromBody] CreateCheckoutDto body, CancellationToken cancellationToken) =>
			Respond(await checkouts.CreateAsync(CompanyId, UserId, body, cancellationToken));

		[HttpPost("/api/inventory/checkouts/{id:int}/return")]
		[ProducesResponseType(typeof(CheckoutDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ReturnCheckout([FromRoute] int id, [FromBody] ReturnCheckoutDto body, CancellationToken cancellationToken) =>
			Respond(await checkouts.ReturnAsync(CompanyId, UserId, id, body, cancellationToken));
	}
}
