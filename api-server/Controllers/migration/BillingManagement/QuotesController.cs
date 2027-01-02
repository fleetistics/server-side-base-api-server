using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The quotes of the caller's company (the seller). Any member may read and write; every query is scoped to the CompanyId of the token. A caller in the public company reads an empty list,
	/// gets 404 for any quote, and every write answers 400 <c>NoCompany</c>. There is no delete.
	/// Errors: 400 <c>ValidationFailed</c> (field keys as the body; lines as <c>Lines[i].Field</c>), 400 <c>NoCompany</c>, 400 <c>InvalidBuyer</c> (field BuyerContactUserId),
	/// 400 <c>InvalidProduct</c> (fields Lines[i].ProductId), 404 <c>QuoteNotFound</c>, 409 <c>QuoteStatusChanged</c>, 409 <c>QuoteChanged</c>.
	/// </summary>
	public class QuotesController : AuthAPIController
	{
		public QuotesController(IQuotesService quotes, IOrdersService orders)
		{
			mQuotes = quotes;
			mOrders = orders;
		}

		/// <summary>The tax rate about to be copied onto a new quote, today in the company's time zone, and the zone.</summary>
		[HttpGet("/api/billing/quotes/settings")]
		[ProducesResponseType(typeof(QuoteSettingsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSettings(CancellationToken cancellationToken)
		{
			return Ok(await mQuotes.GetSettingsAsync(CompanyId, cancellationToken));
		}

		/// <summary>The company's quotes without lines, newest first (issue date, then id). Search, filters and counts are done in the page.</summary>
		[HttpGet("/api/billing/quotes")]
		[ProducesResponseType(typeof(List<QuoteListItemDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetQuotes(CancellationToken cancellationToken)
		{
			return Ok(await mQuotes.ListAsync(CompanyId, cancellationToken));
		}

		/// <summary>One quote with its lines (View, Edit and print).</summary>
		[HttpGet("/api/billing/quotes/{id:int}")]
		[ProducesResponseType(typeof(QuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetQuote([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mQuotes.GetAsync(CompanyId, id, cancellationToken);
			return result.Outcome == QuoteOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>
		/// Creates a quote as a draft (<c>Send</c> false) or as sent (true), with the next number of the company. Needs an <c>Idempotency-Key</c> header (a GUID): the same key answers the first result again.
		/// Order of the errors: 400 <c>ValidationFailed</c>, 400 <c>IdempotencyKeyMissing</c> / <c>IdempotencyKeyInvalid</c>, then the rest. 201 with the full quote (no Location).
		/// </summary>
		[Idempotent]
		[HttpPost("/api/billing/quotes")]
		[ProducesResponseType(typeof(QuoteDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateQuote([FromBody] QuoteCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mQuotes.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == QuoteOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result);
		}

		/// <summary>Replaces a draft (whole form; the number and the copied tax rate stay). The body carries the Version the client loaded (400 under key Version if missing). <c>Send</c> true = Save and Mark Sent.</summary>
		[HttpPut("/api/billing/quotes/{id:int}")]
		[ProducesResponseType(typeof(QuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateQuote([FromRoute] int id, [FromBody] QuotePutDto body, CancellationToken cancellationToken)
		{
			var result = await mQuotes.UpdateAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == QuoteOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>Draft to Sent. The body carries the Version the user saw.</summary>
		[HttpPost("/api/billing/quotes/{id:int}/send")]
		[ProducesResponseType(typeof(QuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SendQuote([FromRoute] int id, [FromBody] QuoteVersionDto body, CancellationToken cancellationToken)
		{
			var result = await mQuotes.SendAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == QuoteOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>Sent to Declined (no body). A sent quote past its expiry may be declined.</summary>
		[HttpPost("/api/billing/quotes/{id:int}/decline")]
		[ProducesResponseType(typeof(QuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> DeclineQuote([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mQuotes.DeclineAsync(CompanyId, id, cancellationToken);
			return result.Outcome == QuoteOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>
		/// Converts a Sent, unexpired quote into one Open order (no body): the quote becomes Accepted and the order takes the next SO number, a copy of the lines, the buyer account's discount and payment terms. Needs an
		/// <c>Idempotency-Key</c> header (a GUID): the same key answers the first result again. 201 with the order. A quote that is not Sent, is expired or already has an order answers 409 <c>QuoteStatusChanged</c>.
		/// </summary>
		[Idempotent]
		[HttpPost("/api/billing/quotes/{id:int}/convert")]
		[ProducesResponseType(typeof(OrderDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ConvertQuote([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mOrders.ConvertAsync(CompanyId, UserId, id, cancellationToken);
			return result.Outcome == QuoteOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result);
		}

		private ObjectResult Failure<T>(QuoteResult<T> result) => result.Outcome switch
		{
			QuoteOutcome.NoCompany => Fail(StatusCodes.Status400BadRequest, nameof(QuoteOutcome.NoCompany), "You are not in a company."),
			QuoteOutcome.QuoteNotFound => Fail(StatusCodes.Status404NotFound, nameof(QuoteOutcome.QuoteNotFound), "There is no such quote."),
			QuoteOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Some fields are not valid.", Fields(result)),
			QuoteOutcome.InvalidBuyer => FailFields(StatusCodes.Status400BadRequest, nameof(QuoteOutcome.InvalidBuyer), "That buyer is not available.",
				new Dictionary<string, string[]> { ["BuyerContactUserId"] = ["Choose a contact person of one of your accounts or customers."] }),
			QuoteOutcome.InvalidProduct => FailFields(StatusCodes.Status400BadRequest, nameof(QuoteOutcome.InvalidProduct), "A product is not available.", Fields(result)),
			QuoteOutcome.QuoteStatusChanged => Fail(StatusCodes.Status409Conflict, nameof(QuoteOutcome.QuoteStatusChanged), "The status of this quote has changed. Reload it and try again."),
			QuoteOutcome.ManagedInQuotesOrders => Fail(StatusCodes.Status409Conflict, nameof(QuoteOutcome.ManagedInQuotesOrders), "This quote is managed on Quotes & Orders."),
			QuoteOutcome.QuoteChanged => Fail(StatusCodes.Status409Conflict, nameof(QuoteOutcome.QuoteChanged), "Someone else changed this quote. Reload it and try again."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};

		private static Dictionary<string, string[]> Fields<T>(QuoteResult<T> result) => result.Errors?.ToDictionary(e => e.Key, e => e.Value) ?? [];

		private readonly IQuotesService mQuotes;
		private readonly IOrdersService mOrders;
	}
}
