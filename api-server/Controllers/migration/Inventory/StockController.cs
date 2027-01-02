using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Inventory
{
	/// <summary>
	/// The stock of the company of the session; any signed-in user. What belongs to another company does not exist.
	/// Errors: 400 <c>ValidationFailed</c>, <c>FileRejected</c>; 404 <c>StockItemNotFound</c>, <c>StockLocationNotFound</c>, <c>FileNotFound</c>, <c>FileMissing</c>;
	/// 409 <c>ItemChanged</c>, <c>NotEnoughStock</c>, <c>ItemNotAdjustable</c>, <c>StockLeft</c>, <c>PartNumberTaken</c>, <c>ProductAlreadyInStock</c>,
	/// <c>LocationNameTaken</c>, <c>UnitsOut</c>, <c>UnitsOnOrder</c>; 503 <c>FileStorageUnavailable</c>.
	/// </summary>
	public class StockController(IStockService stock, IStockFilesService files) : InventoryController
	{
		private const int MaxFileRequestBytes = 11 * 1024 * 1024;

		[HttpGet("/api/inventory/stock")]
		[ProducesResponseType(typeof(StockPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetStockItems([FromQuery] string? search, [FromQuery] short? typeId, [FromQuery] short? statusId, [FromQuery] short? stateId,
			[FromQuery] int? locationId, [FromQuery] string? branch, [FromQuery] bool attention = false, [FromQuery] bool archived = false, [FromQuery] int page = 1,
			CancellationToken cancellationToken = default, [FromQuery] string? show = null) =>
			show is not (null or "on-hand" or "valued") ? UnknownShow()
				: Ok(await stock.ListAsync(CompanyId, UserId, new StockQuery(search, typeId, statusId, stateId, locationId, branch, attention, archived, show), Math.Clamp(page, 1, 1_000_000), cancellationToken));

		[HttpGet("/api/inventory/stock/summary")]
		[ProducesResponseType(typeof(StockSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetStockSummary(CancellationToken cancellationToken) => Ok(await stock.SummaryAsync(CompanyId, UserId, cancellationToken));

		[HttpGet("/api/inventory/stock/export")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "text/csv")]
		public async Task<IActionResult> ExportStock([FromQuery] string? search, [FromQuery] short? typeId, [FromQuery] short? statusId, [FromQuery] short? stateId,
			[FromQuery] int? locationId, [FromQuery] string? branch, [FromQuery] bool attention = false, [FromQuery] bool archived = false, CancellationToken cancellationToken = default, [FromQuery] string? show = null) =>
			show is not (null or "on-hand" or "valued") ? UnknownShow()
				: File(await stock.ExportAsync(CompanyId, UserId, new StockQuery(search, typeId, statusId, stateId, locationId, branch, attention, archived, show), cancellationToken),
					"text/csv; charset=utf-8", "stock.csv");

		[HttpGet("/api/inventory/stock/{id:int}")]
		[ProducesResponseType(typeof(StockItemDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetStockItem([FromRoute] int id, CancellationToken cancellationToken) => Respond(await stock.GetAsync(CompanyId, UserId, id, cancellationToken));

		[HttpGet("/api/inventory/stock/{id:int}/movements")]
		[ProducesResponseType(typeof(StockMovementPageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetStockItemMovements([FromRoute] int id, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Respond(await stock.MovementsAsync(CompanyId, UserId, id, Math.Clamp(page, 1, 1_000_000), cancellationToken));

		/// <summary>The adjustments log.</summary>
		[HttpGet("/api/inventory/movements")]
		[ProducesResponseType(typeof(StockMovementPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetStockAdjustments([FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Respond(await stock.MovementsAsync(CompanyId, UserId, null, Math.Clamp(page, 1, 1_000_000), cancellationToken));

		/// <summary>Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost("/api/inventory/stock")]
		[ProducesResponseType(typeof(CreateStockItemResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateStockItem([FromBody] CreateStockItemDto body, CancellationToken cancellationToken) =>
			Respond(await stock.CreateAsync(CompanyId, UserId, body, cancellationToken));

		[HttpPut("/api/inventory/stock/{id:int}")]
		[ProducesResponseType(typeof(StockItemDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateStockItem([FromRoute] int id, [FromBody] UpdateStockItemDto body, CancellationToken cancellationToken) =>
			Respond(await stock.UpdateAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost("/api/inventory/stock/{id:int}/archive")]
		[ProducesResponseType(typeof(StockItemDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ArchiveStockItem([FromRoute] int id, [FromBody] StockVersionDto body, CancellationToken cancellationToken) =>
			Respond(await stock.ArchiveAsync(CompanyId, UserId, id, body.Version, true, cancellationToken));

		[HttpPost("/api/inventory/stock/{id:int}/restore")]
		[ProducesResponseType(typeof(StockItemDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> RestoreStockItem([FromRoute] int id, [FromBody] StockVersionDto body, CancellationToken cancellationToken) =>
			Respond(await stock.ArchiveAsync(CompanyId, UserId, id, body.Version, false, cancellationToken));

		/// <summary>Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost("/api/inventory/stock/{id:int}/adjust")]
		[ProducesResponseType(typeof(AdjustStockResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> AdjustStockItem([FromRoute] int id, [FromBody] AdjustStockDto body, CancellationToken cancellationToken) =>
			Respond(await stock.AdjustAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpGet("/api/inventory/products")]
		[ProducesResponseType(typeof(List<StockProductOptionDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetStockProducts([FromQuery] string? search, CancellationToken cancellationToken) => Ok(await stock.ProductsAsync(CompanyId, search, cancellationToken));

		[HttpGet("/api/inventory/vendors")]
		[ProducesResponseType(typeof(List<StockVendorOptionDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetStockVendors([FromQuery] string? search, CancellationToken cancellationToken) => Ok(await stock.VendorsAsync(CompanyId, UserId, search, cancellationToken));

		[HttpGet("/api/inventory/locations")]
		[ProducesResponseType(typeof(List<StockLocationDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetStockLocations(CancellationToken cancellationToken) => Ok(await stock.LocationsAsync(CompanyId, cancellationToken));

		[HttpPost("/api/inventory/locations")]
		[ProducesResponseType(typeof(StockLocationDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateStockLocation([FromBody] SaveStockLocationDto body, CancellationToken cancellationToken) =>
			Respond(await stock.SaveLocationAsync(CompanyId, null, body, cancellationToken));

		[HttpPut("/api/inventory/locations/{id:int}")]
		[ProducesResponseType(typeof(StockLocationDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> RenameStockLocation([FromRoute] int id, [FromBody] SaveStockLocationDto body, CancellationToken cancellationToken) =>
			Respond(await stock.SaveLocationAsync(CompanyId, id, body, cancellationToken));

		[HttpPut("/api/inventory/stock/{id:int}/files/{kind:int}")]
		[Consumes("application/octet-stream")]
		[RequestSizeLimit(MaxFileRequestBytes)]
		[ProducesResponseType(typeof(StockFileDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> SaveStockFile([FromRoute] int id, [FromRoute] int kind, [FromHeader(Name = "X-File-Name")] string? fileName, CancellationToken cancellationToken)
		{
			var name = fileName == null ? null : Uri.UnescapeDataString(fileName);
			return Respond(await files.SaveAsync(CompanyId, UserId, id, (short)Math.Clamp(kind, 0, 100), Request.Body, Request.ContentLength, name, cancellationToken));
		}

		[HttpGet("/api/inventory/stock/{id:int}/files/{kind:int}")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "application/octet-stream")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetStockFile([FromRoute] int id, [FromRoute] int kind, CancellationToken cancellationToken)
		{
			var result = await files.OpenAsync(CompanyId, UserId, id, (short)Math.Clamp(kind, 0, 100), cancellationToken);
			if (result.Outcome != StockOutcome.Done) return Failure(result.Outcome, null, null);
			Response.Headers.XContentTypeOptions = "nosniff";
			Response.Headers.CacheControl = "private, no-store";
			var file = result.Value!;
			// A PDF is always a download.
			return file.ContentType == "application/pdf" ? File(file.Content, file.ContentType, file.Name) : File(file.Content, file.ContentType);
		}

		[HttpDelete("/api/inventory/stock/{id:int}/files/{kind:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> DeleteStockFile([FromRoute] int id, [FromRoute] int kind, CancellationToken cancellationToken)
		{
			var result = await files.DeleteAsync(CompanyId, UserId, id, (short)Math.Clamp(kind, 0, 100), cancellationToken);
			return result.Outcome == StockOutcome.Done ? NoContent() : Failure(result.Outcome, null, null);
		}

		[HttpGet("/api/inventory/fleet-assets")]
		[ProducesResponseType(typeof(StockFleetAssetPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetStockFleetAssets([FromQuery] string? search, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await stock.FleetAssetsAsync(CompanyId, UserId, search, Math.Clamp(page, 1, 1_000_000), cancellationToken));
	}
}
