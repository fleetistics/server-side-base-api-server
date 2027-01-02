using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.FleetManagement
{
	/// <summary>
	/// Fleet ▸ Fuel Cards: the fuel card transactions of the caller's company, imported from the provider's file. Any member of the company may read, import and
	/// set a disposition; every query is scoped to the CompanyId of the token. Nothing is edited or deleted. Errors: 400 <c>ValidationFailed</c>, <c>AssetNotFound</c>,
	/// <c>AssetFixed</c> (on the field); 404 <c>FuelTransactionNotFound</c>; 409 <c>FuelTransactionChanged</c>.
	/// </summary>
	public class FuelTransactionsController : AuthAPIController
	{
		/// <summary>Room for 5000 rows of long cells.</summary>
		private const long MaxImportBytes = 20 * 1024 * 1024;

		public FuelTransactionsController(IFuelTransactionsService transactions, IFuelImportService import)
		{
			mTransactions = transactions;
			mImport = import;
		}

		/// <summary>One page with the totals of all matching rows. Sort: date (default, newest first), disposition, time, driver, asset, fuel, def, nonfuel, start, end, over.</summary>
		[HttpGet("/api/fleet/fuel-transactions")]
		[ProducesResponseType(typeof(FuelTransactionPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetFuelTransactions([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] short? dispositionId, [FromQuery] string? search,
			[FromQuery] string? sort, [FromQuery] bool descending, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken cancellationToken = default)
		{
			var size = Math.Clamp(pageSize, 1, db_model.FleetManagement.FuelTransactionLimits.PageSize);
			var query = new FuelTransactionQuery(from, to, dispositionId, search, sort, descending);
			return Ok(await mTransactions.ListAsync(CompanyId, UserId, query, Math.Max(page, 1), size, cancellationToken));
		}

		/// <summary>All transactions matching the same filters and sort.</summary>
		[HttpGet("/api/fleet/fuel-transactions/export")]
		[ProducesResponseType(typeof(FuelTransactionExportDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> ExportFuelTransactions([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] short? dispositionId, [FromQuery] string? search,
			[FromQuery] string? sort, [FromQuery] bool descending, CancellationToken cancellationToken)
		{
			return Ok(await mTransactions.ExportAsync(CompanyId, UserId, new FuelTransactionQuery(from, to, dispositionId, search, sort, descending), cancellationToken));
		}

		/// <summary>The card spending of the days from and to (both required, at most 366), optionally of one branch ("none" = assets without one).</summary>
		[HttpGet("/api/fleet/fuel-transactions/summary")]
		[ProducesResponseType(typeof(FuelSpendSummaryDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetFuelSpendSummary([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? branch, CancellationToken cancellationToken)
		{
			IActionResult Invalid(string field, string message) => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", new Dictionary<string, string[]> { [field] = [message] });
			// Far enough for any record, and no date arithmetic overflows.
			DateOnly first = new(2000, 1, 1), last = new(2100, 12, 31);
			if (from is not { } start || start < first || start > last) return Invalid("From", "Enter a date from 2000 to 2100.");
			if (to is not { } end || end < start || end > last) return Invalid("To", "Enter a date from the first day to 2100.");
			if (end.DayNumber - start.DayNumber >= 366) return Invalid("To", "Choose at most 366 days.");
			if (!FleetFuelService.TryParseBranch(branch, out var onlyNoBranch, out var branchId)) return Invalid("Branch", "The branch is not valid.");
			return Ok(await mTransactions.SummaryAsync(CompanyId, UserId, start, end, onlyNoBranch, branchId, cancellationToken));
		}

		[HttpGet("/api/fleet/fuel-transactions/{id:int}")]
		[ProducesResponseType(typeof(FuelTransactionDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetFuelTransaction([FromRoute] int id, CancellationToken cancellationToken) =>
			Answer(await mTransactions.GetAsync(CompanyId, UserId, id, cancellationToken));

		[HttpPatch("/api/fleet/fuel-transactions/{id:int}")]
		[ProducesResponseType(typeof(FuelTransactionDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PatchFuelTransaction([FromRoute] int id, [FromBody] FuelTransactionPatchDto body, CancellationToken cancellationToken) =>
			Answer(await mTransactions.PatchAsync(CompanyId, UserId, id, body, cancellationToken));

		/// <summary>What an import of these rows would do. Writes nothing.</summary>
		[HttpPost("/api/fleet/fuel-transactions/import/check")]
		[RequestSizeLimit(MaxImportBytes)]
		[ProducesResponseType(typeof(FuelImportResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CheckFuelImport([FromBody] FuelImportDto body, CancellationToken cancellationToken) =>
			Ok(await mImport.CheckAsync(CompanyId, UserId, body, cancellationToken));

		/// <summary>Adds the good rows. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/fleet/fuel-transactions/import")]
		[Idempotent]
		[RequestSizeLimit(MaxImportBytes)]
		[ProducesResponseType(typeof(FuelImportResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> ImportFuelTransactions([FromBody] FuelImportDto body, CancellationToken cancellationToken) =>
			Ok(await mImport.ImportAsync(CompanyId, UserId, body, cancellationToken));

		private IActionResult Answer(FuelTransactionResult result) => result.Outcome switch
		{
			FuelTransactionOutcome.Done => Ok(result.Value),
			FuelTransactionOutcome.FuelTransactionNotFound => Fail(StatusCodes.Status404NotFound, nameof(FuelTransactionOutcome.FuelTransactionNotFound), "There is no such transaction."),
			FuelTransactionOutcome.AssetNotFound => Field(nameof(FuelTransactionOutcome.AssetNotFound), "AssetId", "That asset is not available."),
			FuelTransactionOutcome.AssetFixed => Field(nameof(FuelTransactionOutcome.AssetFixed), "AssetId", "The import found this asset; it cannot be changed."),
			FuelTransactionOutcome.FuelTransactionChanged => Fail(StatusCodes.Status409Conflict, nameof(FuelTransactionOutcome.FuelTransactionChanged), "Someone else changed this transaction."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};

		private ObjectResult Field(string code, string field, string text) =>
			FailFields(StatusCodes.Status400BadRequest, code, text, new Dictionary<string, string[]> { [field] = [text] });

		private readonly IFuelTransactionsService mTransactions;
		private readonly IFuelImportService mImport;
	}
}
