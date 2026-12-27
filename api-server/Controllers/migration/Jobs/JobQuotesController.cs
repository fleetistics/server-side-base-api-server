using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Jobs
{
	/// <summary>
	/// The job quotes of the company of the session; any signed-in user. A quote of another company, of another type or of Billing does not exist here.
	/// Errors: 400 <c>ValidationFailed</c>; 404 <c>QuoteNotFound</c>; 409 <c>QuoteStatus</c>, <c>QuoteChanged</c>, <c>QuoteExpired</c>, <c>JobStep</c>.
	/// </summary>
	public class JobQuotesController(IJobQuoteService quotes) : JobsAreaController
	{
		private const string Route = "/api/jobs/quotes";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(JobQuotePageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobQuotes([FromQuery] string? status, [FromQuery] string? search, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await quotes.ListAsync(CompanyId, status, search, Math.Clamp(page, 1, 1_000_000), cancellationToken));

		[HttpGet(Route + "/summary")]
		[ProducesResponseType(typeof(JobQuoteSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobQuoteSummary(CancellationToken cancellationToken) => Ok(await quotes.SummaryAsync(CompanyId, cancellationToken));

		[HttpGet(Route + "/settings")]
		[ProducesResponseType(typeof(JobQuoteSettingsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobQuoteSettings([FromQuery] int? contactUserId, CancellationToken cancellationToken) =>
			Ok(await quotes.SettingsAsync(CompanyId, UserId, contactUserId, cancellationToken));

		[HttpGet(Route + "/jobs")]
		[ProducesResponseType(typeof(List<JobQuoteJobDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobQuoteJobs([FromQuery] int contactUserId, CancellationToken cancellationToken) =>
			Ok(await quotes.JobsAsync(CompanyId, UserId, contactUserId, cancellationToken));

		[HttpGet(Route + "/products")]
		[ProducesResponseType(typeof(List<JobQuoteProductDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobQuoteProducts([FromQuery] string? search, CancellationToken cancellationToken) =>
			Ok(await quotes.ProductsAsync(CompanyId, search, cancellationToken));

		[HttpGet(Route + "/{id:int}")]
		[ProducesResponseType(typeof(JobQuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetJobQuote([FromRoute] int id, CancellationToken cancellationToken) => Respond(await quotes.GetAsync(CompanyId, UserId, id, cancellationToken));

		/// <summary>Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost(Route)]
		[ProducesResponseType(typeof(CreatedJobQuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateJobQuote([FromBody] SaveJobQuoteDto body, CancellationToken cancellationToken) =>
			Respond(await quotes.CreateAsync(CompanyId, UserId, body, cancellationToken));

		/// <summary>Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost(Route + "/{id:int}/similar")]
		[ProducesResponseType(typeof(CreatedJobQuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> CreateSimilarJobQuote([FromRoute] int id, CancellationToken cancellationToken) =>
			Respond(await quotes.SimilarAsync(CompanyId, UserId, id, cancellationToken));

		/// <summary>Convert to Quote. Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost("/api/jobs/requests/{id:int}/quote")]
		[ProducesResponseType(typeof(CreatedJobQuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ConvertJobRequestToQuote([FromRoute] int id, [FromBody] JobRequestStepDto body, CancellationToken cancellationToken) =>
			Respond(await quotes.FromRequestAsync(CompanyId, UserId, id, body.Version, cancellationToken));

		[HttpPut(Route + "/{id:int}")]
		[ProducesResponseType(typeof(JobQuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateJobQuote([FromRoute] int id, [FromBody] UpdateJobQuoteDto body, CancellationToken cancellationToken) =>
			Respond(await quotes.UpdateAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/send")]
		[ProducesResponseType(typeof(JobQuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SendJobQuote([FromRoute] int id, [FromBody] JobQuoteStepDto body, CancellationToken cancellationToken) =>
			Respond(await quotes.SendAsync(CompanyId, UserId, id, body.Version, cancellationToken));

		[HttpPost(Route + "/{id:int}/expiry")]
		[ProducesResponseType(typeof(JobQuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SetJobQuoteExpiry([FromRoute] int id, [FromBody] JobQuoteExpiryDto body, CancellationToken cancellationToken) =>
			Respond(await quotes.ExpiryAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/accept")]
		[ProducesResponseType(typeof(JobQuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> AcceptJobQuote([FromRoute] int id, [FromBody] JobQuoteStepDto body, CancellationToken cancellationToken) =>
			Respond(await quotes.AcceptAsync(CompanyId, UserId, id, body.Version, cancellationToken));

		[HttpPost(Route + "/{id:int}/decline")]
		[ProducesResponseType(typeof(JobQuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> DeclineJobQuote([FromRoute] int id, [FromBody] DeclineJobQuoteDto body, CancellationToken cancellationToken) =>
			Respond(await quotes.DeclineAsync(CompanyId, UserId, id, body, cancellationToken));
	}
}
