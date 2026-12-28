using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The catalog a company sells from: its products with sections, cost and delivery details. Any member of the company may read and write; every query is scoped to the CompanyId
	/// of the token. These are the only endpoints that return a product's cost.
	/// Errors: 400 <c>ValidationFailed</c>, 404 <c>ProductNotFound</c>, 409 <c>ProductChanged</c>, <c>SkuTaken</c>, <c>SectionsChanged</c>, <c>SectionInUse</c>.
	/// </summary>
	public class CatalogController : AuthAPIController
	{
		public CatalogController(ICatalogService catalog)
		{
			mCatalog = catalog;
		}

		[HttpGet("/api/billing/catalog")]
		[ProducesResponseType(typeof(CatalogDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCatalog(CancellationToken cancellationToken) => Ok(await mCatalog.GetAsync(CompanyId, cancellationToken));

		/// <summary>One item's price changes, the latest first.</summary>
		[HttpGet("/api/billing/catalog/items/{id:int}/history")]
		[ProducesResponseType(typeof(CatalogPriceHistoryDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetCatalogPriceHistory([FromRoute] int id, CancellationToken cancellationToken) =>
			await mCatalog.HistoryAsync(CompanyId, id, cancellationToken) is { } history ? Ok(history) : Failure(CatalogOutcome.ItemNotFound, null, null, null);

		[HttpPost("/api/billing/catalog/items")]
		[Idempotent]
		[ProducesResponseType(typeof(CatalogItemDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateCatalogItem([FromBody] CatalogItemWriteDto body, CancellationToken cancellationToken)
		{
			var result = await mCatalog.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == CatalogOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result.Outcome, result.Errors, result.Section, result.Code);
		}

		[HttpPut("/api/billing/catalog/items/{id:int}")]
		[ProducesResponseType(typeof(CatalogItemDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateCatalogItem([FromRoute] int id, [FromBody] CatalogItemWriteDto body, CancellationToken cancellationToken)
		{
			var result = await mCatalog.UpdateAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == CatalogOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Errors, result.Section, result.Code);
		}

		/// <summary>Archive or restore.</summary>
		[HttpPut("/api/billing/catalog/items/{id:int}/active")]
		[ProducesResponseType(typeof(CatalogItemDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SetCatalogItemActive([FromRoute] int id, [FromBody] CatalogActiveDto body, CancellationToken cancellationToken)
		{
			var result = await mCatalog.SetActiveAsync(CompanyId, id, body, cancellationToken);
			return result.Outcome == CatalogOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Errors, result.Section, result.Code);
		}

		[HttpPut("/api/billing/catalog/sections")]
		[ProducesResponseType(typeof(List<CatalogSectionDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveCatalogSections([FromBody] CatalogSectionsSaveDto body, CancellationToken cancellationToken)
		{
			var result = await mCatalog.SaveSectionsAsync(CompanyId, body, cancellationToken);
			return result.Outcome == CatalogOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Errors, result.Section, result.Code);
		}

		private ObjectResult Failure(CatalogOutcome outcome, Dictionary<string, string[]>? errors, string? section, string? code) => outcome switch
		{
			CatalogOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", errors!),
			CatalogOutcome.ItemNotFound => Fail(StatusCodes.Status404NotFound, "ProductNotFound", "There is no such product."),
			CatalogOutcome.ItemChanged => Fail(StatusCodes.Status409Conflict, "ProductChanged", "Someone else changed this item."),
			CatalogOutcome.SkuTaken => Fail(StatusCodes.Status409Conflict, nameof(CatalogOutcome.SkuTaken), "Another product took that SKU just now. Save again."),
			CatalogOutcome.SectionsChanged => Fail(StatusCodes.Status409Conflict, nameof(CatalogOutcome.SectionsChanged), "Someone else changed the sections."),
			CatalogOutcome.SectionInUse => Fail(StatusCodes.Status409Conflict, nameof(CatalogOutcome.SectionInUse),
				code == null ? $"\"{section}\" has items, archived ones included, so it cannot be removed." : $"\"{section}\" is named by promotion code {code}, so it cannot be removed."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private readonly ICatalogService mCatalog;
	}
}
