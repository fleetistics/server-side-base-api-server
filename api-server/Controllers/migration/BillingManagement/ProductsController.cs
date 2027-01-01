using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The product catalog (Products &amp; Services) of the caller's company. Any member of the company may read and write; every query is scoped to the CompanyId of the token.
	/// A caller in the public company reads an empty list and every write answers 400 <c>NoCompany</c>. There is no delete: a product is made inactive.
	/// Errors: 400 <c>ValidationFailed</c> (field keys as the body; tiers as <c>Tiers[i].Field</c>), 400 <c>NoCompany</c>, 400 <c>VendorNotFound</c> (field VendorCompanyId),
	/// 404 <c>ProductNotFound</c>, 409 <c>SkuTaken</c> (field Sku), 409 <c>ProductChanged</c>.
	/// </summary>
	public class ProductsController : AuthAPIController
	{
		public ProductsController(IProductsService products)
		{
			mProducts = products;
		}

		/// <summary>The reference lists of the product dialog.</summary>
		[HttpGet("/api/billing/products/lookups")]
		[ProducesResponseType(typeof(ProductLookupsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetLookups(CancellationToken cancellationToken)
		{
			return Ok(await mProducts.GetLookupsAsync(cancellationToken));
		}

		/// <summary>The company's products with their tiers, sorted by SKU. Search and filters are done in the page.</summary>
		[HttpGet("/api/billing/products")]
		[ProducesResponseType(typeof(List<ProductDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetProducts(CancellationToken cancellationToken)
		{
			return Ok(await mProducts.ListAsync(CompanyId, cancellationToken));
		}

		/// <summary>Adds a product with its tiers. 201 with the full product (no Location: there is no GET by id). A repeated request answers 409 SkuTaken.</summary>
		[HttpPost("/api/billing/products")]
		[ProducesResponseType(typeof(ProductDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateProduct([FromBody] ProductCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mProducts.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == BillingManagementOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result.Outcome);
		}

		/// <summary>Replaces the product and its tiers. The body carries the Version the client loaded (required, 400 under key Version if missing); 200 with the full product and its new Version.</summary>
		[HttpPut("/api/billing/products/{id:int}")]
		[ProducesResponseType(typeof(ProductDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateProduct([FromRoute] int id, [FromBody] ProductPutDto body, CancellationToken cancellationToken)
		{
			var result = await mProducts.UpdateAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == BillingManagementOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
		}

		/// <summary>Adds the good rows of a CSV file and names the others. Needs an Idempotency-Key. 409 SkuTaken: someone took a SKU meanwhile, nothing was saved.</summary>
		[HttpPost("/api/billing/products/import")]
		[Idempotent]
		[RequestSizeLimit(2 * 1024 * 1024)]
		[ProducesResponseType(typeof(ProductImportResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ImportProducts([FromBody] ProductImportDto body, CancellationToken cancellationToken)
		{
			var result = await mProducts.ImportAsync(CompanyId, UserId, body, cancellationToken);
			if (result.Outcome == BillingManagementOutcome.Done) return Ok(result.Value);
			return result.Outcome == BillingManagementOutcome.SkuTaken
				? Fail(StatusCodes.Status409Conflict, nameof(BillingManagementOutcome.SkuTaken), "Someone added one of these SKUs while the file was being imported. Nothing was saved; try again.")
				: Failure(result.Outcome);
		}

		private ObjectResult Failure(BillingManagementOutcome outcome) => outcome switch
		{
			BillingManagementOutcome.NoCompany => Fail(StatusCodes.Status400BadRequest, nameof(BillingManagementOutcome.NoCompany), "You are not in a company."),
			BillingManagementOutcome.ProductNotFound => Fail(StatusCodes.Status404NotFound, nameof(BillingManagementOutcome.ProductNotFound), "There is no such product."),
			BillingManagementOutcome.VendorNotFound => FailFields(StatusCodes.Status400BadRequest, nameof(BillingManagementOutcome.VendorNotFound), "That vendor is not available.",
				new Dictionary<string, string[]> { ["VendorCompanyId"] = ["Choose a vendor from your Contacts, or leave it empty."] }),
			BillingManagementOutcome.SkuTaken => FailFields(StatusCodes.Status409Conflict, nameof(BillingManagementOutcome.SkuTaken), "That SKU is already used.",
				new Dictionary<string, string[]> { ["Sku"] = ["Another product of your company already has that SKU."] }),
			BillingManagementOutcome.SkuPermanent => FailFields(StatusCodes.Status400BadRequest, nameof(BillingManagementOutcome.SkuPermanent), "The SKU cannot be changed.",
				new Dictionary<string, string[]> { ["Sku"] = ["A SKU is permanent. To retire it, archive this product and create a new one."] }),
			BillingManagementOutcome.ProductChanged => Fail(StatusCodes.Status409Conflict, nameof(BillingManagementOutcome.ProductChanged), "Someone else changed this product. Reload it and try again."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private readonly IProductsService mProducts;
	}
}
