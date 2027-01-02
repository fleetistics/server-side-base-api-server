using api_server.Notifications;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Inventory
{
	/// <summary>
	/// Who has which item, for the company of the session; any signed-in user. What belongs to another company does not exist.
	/// Errors: 400 <c>ValidationFailed</c>; 404 <c>CheckoutNotFound</c>, <c>StockItemNotFound</c>, <c>AssemblyNotFound</c>;
	/// 409 <c>NotEnoughStock</c>, <c>ItemNotAdjustable</c>, <c>AssemblyChanged</c>, <c>AssemblyArchived</c>, <c>AlreadyReturned</c>, <c>PersonLeft</c>.
	/// </summary>
	public class CheckoutsController(ICheckoutService checkouts, IStockService stock, ICheckoutReminderService reminders) : InventoryController
	{
		[HttpGet("/api/inventory/checkouts")]
		[ProducesResponseType(typeof(CheckoutPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCheckouts([FromQuery] string? status, [FromQuery] int? person, [FromQuery] string? branch, [FromQuery] string? search,
			[FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await checkouts.ListAsync(CompanyId, UserId, new CheckoutQuery(status, person, branch, search), Math.Clamp(page, 1, 1_000_000), cancellationToken));

		[HttpGet("/api/inventory/checkouts/summary")]
		[ProducesResponseType(typeof(CheckoutSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCheckoutSummary(CancellationToken cancellationToken) => Ok(await checkouts.SummaryAsync(CompanyId, UserId, cancellationToken));

		[HttpGet("/api/inventory/checkouts/people")]
		[ProducesResponseType(typeof(List<CheckoutPersonDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCheckoutPeople(CancellationToken cancellationToken) => Ok(await checkouts.PeopleAsync(CompanyId, UserId, cancellationToken));

		[HttpGet("/api/inventory/checkouts/items")]
		[ProducesResponseType(typeof(List<CheckoutItemOptionDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCheckoutItems([FromQuery] string? search, CancellationToken cancellationToken) =>
			Ok(await stock.CheckoutItemsAsync(CompanyId, UserId, search, cancellationToken));

		[HttpGet("/api/inventory/checkouts/{id:int}")]
		[ProducesResponseType(typeof(CheckoutDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetCheckout([FromRoute] int id, CancellationToken cancellationToken) => Respond(await checkouts.GetAsync(CompanyId, UserId, id, cancellationToken));

		/// <summary>Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost("/api/inventory/checkouts")]
		[ProducesResponseType(typeof(CreateCheckoutResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateCheckout([FromBody] CreateCheckoutDto body, CancellationToken cancellationToken) =>
			Respond(await checkouts.CreateAsync(CompanyId, UserId, body, cancellationToken, PortalAddress.Of(HttpContext)));

		/// <summary>Reminds everyone with a due reminder that was not reminded today. Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost("/api/inventory/checkouts/remind-due")]
		[ProducesResponseType(typeof(CheckoutRemindResultDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> RemindDueCheckouts(CancellationToken cancellationToken) =>
			Ok(await reminders.RemindDueAsync(CompanyId, UserId, PortalAddress.Of(HttpContext), cancellationToken));

		/// <summary>Reminds the person of this check-out now. Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost("/api/inventory/checkouts/{id:int}/remind")]
		[ProducesResponseType(typeof(CheckoutDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> RemindCheckout([FromRoute] int id, CancellationToken cancellationToken) =>
			await CheckoutAsync(await reminders.RemindAsync(CompanyId, UserId, id, PortalAddress.Of(HttpContext), cancellationToken), id, cancellationToken);

		/// <summary>Switches the reminder of a check-out on or off.</summary>
		[HttpPut("/api/inventory/checkouts/{id:int}/reminder")]
		[ProducesResponseType(typeof(CheckoutDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SetCheckoutReminder([FromRoute] int id, [FromBody] CheckoutReminderDto body, CancellationToken cancellationToken) =>
			await CheckoutAsync(await reminders.SetAsync(CompanyId, UserId, id, body, PortalAddress.Of(HttpContext), cancellationToken), id, cancellationToken);

		private async Task<IActionResult> CheckoutAsync(StockResult<bool> result, int id, CancellationToken cancellationToken) =>
			result.Outcome == StockOutcome.Done
				? Respond(await checkouts.GetAsync(CompanyId, UserId, id, cancellationToken))
				: Failure(result.Outcome, result.Errors, result.Message);

		[HttpPost("/api/inventory/checkouts/{id:int}/return")]
		[ProducesResponseType(typeof(CheckoutDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ReturnCheckout([FromRoute] int id, [FromBody] ReturnCheckoutDto body, CancellationToken cancellationToken) =>
			Respond(await checkouts.ReturnAsync(CompanyId, UserId, id, body, cancellationToken));
	}
}
