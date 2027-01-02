using api_server.Controllers.Base;
using api_server.Controllers.Join;
using api_server.Idempotency;
using db_model.ScheduledReports;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace api_server.BillingManagement
{
	/// <summary>
	/// Quotes &amp; Orders, the seller's side. Any member of the company may read and write; every query is scoped to the CompanyId of the token as the seller.
	/// Errors: 400 <c>ValidationFailed</c>; 404 <c>QuoteNotFound</c>, <c>LineNotFound</c>; 409 <c>QuoteStatusChanged</c>, <c>QuoteChanged</c>, <c>PricesChanged</c>, <c>QuantitiesDiffer</c>,
	/// <c>CannotSend</c>, <c>NoChange</c>, <c>OrderStatusChanged</c>, <c>OrderInvoiced</c>, <c>OrderShipped</c>, <c>ContentChanged</c>,
	/// <c>ShipmentDelivered</c>, <c>TooManyPhotos</c>; 404 <c>ShipmentNotFound</c>; 400 <c>FileRejected</c>; 503 <c>FileStorageUnavailable</c>.
	/// </summary>
	public class SalesOrdersController(ISalesQuotesService quotes, ISalesFulfilmentService fulfilment, IOrderSiteService sites, IShipmentPhotoService photos, IOptions<JoinOptions> portal, IConfiguration configuration) : AuthAPIController
	{
		private const string Route = "/api/billing/sales";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(SalesListDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesList(CancellationToken cancellationToken) => Ok(await quotes.ListAsync(CompanyId, cancellationToken));

		[HttpGet(Route + "/accounts")]
		[ProducesResponseType(typeof(SalesAccountListDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesAccounts([FromQuery] string? search, [FromQuery] int limit = 20, CancellationToken cancellationToken = default) =>
			Ok(await quotes.AccountsAsync(CompanyId, UserId, search, limit, cancellationToken));

		[HttpGet(Route + "/quotes/{id:int}")]
		[ProducesResponseType(typeof(SalesDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> GetSalesQuote([FromRoute] int id, CancellationToken cancellationToken) => Answer(await quotes.GetAsync(CompanyId, id, cancellationToken));

		/// <summary>Prices, totals and problems of a quote body. Stores nothing.</summary>
		[HttpPost(Route + "/preview")]
		[ProducesResponseType(typeof(SalesPreviewResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> PreviewSalesQuote([FromBody] SalesPreviewDto body, CancellationToken cancellationToken) => Answer(await quotes.PreviewAsync(CompanyId, UserId, body, cancellationToken));

		[HttpPost(Route + "/quotes")]
		[Idempotent]
		[ProducesResponseType(typeof(SalesDetailDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateSalesQuote([FromBody] SalesQuoteWriteDto body, CancellationToken cancellationToken)
		{
			var result = await quotes.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == SalesOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result.Outcome, result.Errors, result.Message);
		}

		[HttpPut(Route + "/quotes/{id:int}")]
		[ProducesResponseType(typeof(SalesDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateSalesQuote([FromRoute] int id, [FromBody] SalesQuotePutDto body, CancellationToken cancellationToken) =>
			Answer(await quotes.UpdateAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/quotes/{id:int}/send")]
		[Idempotent]
		[ProducesResponseType(typeof(SalesSentDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SendSalesQuote([FromRoute] int id, [FromBody] SalesSendDto body, CancellationToken cancellationToken) =>
			Answer(await quotes.SendAsync(CompanyId, UserId, id, body, PortalUrl(), cancellationToken));

		[HttpPost(Route + "/quotes/{id:int}/revise")]
		[Idempotent]
		[ProducesResponseType(typeof(SalesSentDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ReviseSalesQuote([FromRoute] int id, [FromBody] SalesReviseDto body, CancellationToken cancellationToken) =>
			Answer(await quotes.ReviseAsync(CompanyId, UserId, id, body, PortalUrl(), cancellationToken));

		[HttpPost(Route + "/quotes/{id:int}/withdraw")]
		[Idempotent]
		[ProducesResponseType(typeof(SalesDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> WithdrawSalesQuote([FromRoute] int id, [FromBody] SalesReasonDto body, CancellationToken cancellationToken) =>
			Answer(await quotes.WithdrawAsync(CompanyId, UserId, id, body, cancellationToken));

		/// <summary>Emails the contact of a sent quote once more; at most one a day.</summary>
		[HttpPost(Route + "/quotes/{id:int}/remind")]
		[Idempotent]
		[ProducesResponseType(typeof(SalesReminderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> RemindSalesQuote([FromRoute] int id, CancellationToken cancellationToken) =>
			Answer(await quotes.RemindAsync(CompanyId, UserId, id, PortalUrl(), cancellationToken));

		[HttpPut(Route + "/orders/{id:int}/lines/{lineId:int}/ship")]
		[ProducesResponseType(typeof(SalesDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ShipSalesOrderLine([FromRoute] int id, [FromRoute] int lineId, [FromBody] SalesShipDto body, CancellationToken cancellationToken) =>
			Answer(await fulfilment.ShipAsync(CompanyId, UserId, id, lineId, body, cancellationToken));

		[HttpPut(Route + "/orders/{id:int}/lines/{lineId:int}/deliver")]
		[ProducesResponseType(typeof(SalesDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> DeliverSalesOrderLine([FromRoute] int id, [FromRoute] int lineId, [FromBody] SalesDayDto body, CancellationToken cancellationToken) =>
			Answer(await fulfilment.DeliverAsync(CompanyId, UserId, id, lineId, body, cancellationToken));

		[HttpPut(Route + "/orders/{id:int}/lines/{lineId:int}/done")]
		[ProducesResponseType(typeof(SalesDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CompleteSalesOrderService([FromRoute] int id, [FromRoute] int lineId, [FromBody] SalesDayDto body, CancellationToken cancellationToken) =>
			Answer(await fulfilment.DoneAsync(CompanyId, UserId, id, lineId, body, cancellationToken));

		[HttpPut(Route + "/orders/{id:int}/lines/{lineId:int}/enable-billing")]
		[ProducesResponseType(typeof(SalesDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> EnableSalesLineBilling([FromRoute] int id, [FromRoute] int lineId, [FromBody] SalesStepDto body, CancellationToken cancellationToken) =>
			Answer(await fulfilment.EnableBillingAsync(CompanyId, UserId, id, lineId, body, cancellationToken));

		/// <summary>Where the order is delivered and who is met there. The signed copy keeps what was entered at signing.</summary>
		[HttpPut(Route + "/orders/{id:int}/site")]
		[ProducesResponseType(typeof(SalesDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveSalesOrderSite([FromRoute] int id, [FromBody] SalesSitePutDto body, CancellationToken cancellationToken) =>
			Answer(await sites.SaveAsync(CompanyId, UserId, id, body, cancellationToken));

		private const string Shipments = Route + "/orders/{id:int}/shipments";

		/// <summary>Ships some or all of the devices still open, each item with its own source, carrier and tracking.</summary>
		[HttpPost(Shipments)]
		[Idempotent]
		[ProducesResponseType(typeof(SalesDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateSalesShipment([FromRoute] int id, [FromBody] ShipmentCreateDto body, CancellationToken cancellationToken) =>
			Answer(await fulfilment.CreateShipmentAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPut(Shipments + "/{shipmentId:int}/items/{itemId:int}")]
		[ProducesResponseType(typeof(SalesDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateSalesShipmentItem([FromRoute] int id, [FromRoute] int shipmentId, [FromRoute] int itemId, [FromBody] ShipmentItemPutDto body, CancellationToken cancellationToken) =>
			Answer(await fulfilment.UpdateShipmentItemAsync(CompanyId, UserId, id, shipmentId, itemId, body, cancellationToken));

		[HttpPut(Shipments + "/{shipmentId:int}/items/{itemId:int}/deliver")]
		[ProducesResponseType(typeof(SalesDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> DeliverSalesShipmentItem([FromRoute] int id, [FromRoute] int shipmentId, [FromRoute] int itemId, [FromBody] SalesDayDto body, CancellationToken cancellationToken) =>
			Answer(await fulfilment.DeliverShipmentItemAsync(CompanyId, UserId, id, shipmentId, itemId, body, cancellationToken));

		[HttpPut(Shipments + "/{shipmentId:int}/cancel")]
		[ProducesResponseType(typeof(SalesDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CancelSalesShipment([FromRoute] int id, [FromRoute] int shipmentId, [FromBody] ShipmentCancelDto body, CancellationToken cancellationToken) =>
			Answer(await fulfilment.CancelShipmentAsync(CompanyId, UserId, id, shipmentId, body, cancellationToken));

		/// <summary>One photo of the packed box; the request body is the picture itself (application/octet-stream).</summary>
		[HttpPost(Shipments + "/{shipmentId:int}/photos")]
		[Idempotent]
		[Consumes("application/octet-stream")]
		[RequestSizeLimit(ShipmentPhotoService.FileBytes + 1024 * 1024)]
		[ProducesResponseType(typeof(SalesDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> AddSalesShipmentPhoto([FromRoute] int id, [FromRoute] int shipmentId, CancellationToken cancellationToken) =>
			Answer(await photos.AddAsync(CompanyId, UserId, id, shipmentId, Request.Body, Request.ContentLength, null, cancellationToken));

		[HttpGet(Shipments + "/{shipmentId:int}/photos/{photoId:int}")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "image/jpeg")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetSalesShipmentPhoto([FromRoute] int id, [FromRoute] int shipmentId, [FromRoute] int photoId, CancellationToken cancellationToken) =>
			Photo(await photos.OpenAsync(CompanyId, true, id, shipmentId, photoId, cancellationToken));

		/// <summary>The same photo for the customer company of the order.</summary>
		[HttpGet("/api/billing/purchases/orders/{id:int}/shipments/{shipmentId:int}/photos/{photoId:int}")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "image/jpeg")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetPurchaseShipmentPhoto([FromRoute] int id, [FromRoute] int shipmentId, [FromRoute] int photoId, CancellationToken cancellationToken) =>
			Photo(await photos.OpenAsync(CompanyId, false, id, shipmentId, photoId, cancellationToken));

		private IActionResult Photo(ShipmentPhotoFile file)
		{
			if (file.Outcome != SalesOutcome.Done) return Failure(file.Outcome, null, null);
			Response.Headers.CacheControl = "private, no-store";
			Response.Headers.XContentTypeOptions = "nosniff";
			return File(file.Content!, "image/jpeg");
		}

		[HttpPost(Route + "/orders/{id:int}/cancel")]
		[Idempotent]
		[ProducesResponseType(typeof(SalesDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CancelSalesOrder([FromRoute] int id, [FromBody] SalesReasonDto body, CancellationToken cancellationToken) =>
			Answer(await fulfilment.CancelAsync(CompanyId, UserId, id, body, cancellationToken));

		private IActionResult Answer<T>(SalesResult<T> result) => result.Outcome == SalesOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Errors, result.Message);

		private ObjectResult Failure(SalesOutcome outcome, IReadOnlyDictionary<string, string[]>? errors, string? message) => outcome switch
		{
			SalesOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", errors!.ToDictionary(e => e.Key, e => e.Value)),
			SalesOutcome.ShipmentNotFound => Fail(StatusCodes.Status404NotFound, "ShipmentNotFound", "That shipment does not exist."),
			SalesOutcome.ShipmentDelivered => Fail(StatusCodes.Status409Conflict, "ShipmentDelivered", "Something of this shipment was delivered, so it can't be cancelled."),
			SalesOutcome.TooManyPhotos => Fail(StatusCodes.Status409Conflict, "TooManyPhotos", "A shipment takes 6 photos."),
			SalesOutcome.FileRejected => Fail(StatusCodes.Status400BadRequest, "FileRejected", "Send a JPEG, PNG or WebP picture of at most 10 MB."),
			SalesOutcome.FileStorageUnavailable => Fail(StatusCodes.Status503ServiceUnavailable, "FileStorageUnavailable", "Files can't be stored right now."),
			SalesOutcome.QuoteNotFound => Fail(StatusCodes.Status404NotFound, "QuoteNotFound", "That quote does not exist."),
			SalesOutcome.LineNotFound => Fail(StatusCodes.Status404NotFound, "LineNotFound", "That line does not exist."),
			SalesOutcome.StatusChanged => Fail(StatusCodes.Status409Conflict, "QuoteStatusChanged", "The quote changed in the meantime. Reload it."),
			SalesOutcome.Changed => Fail(StatusCodes.Status409Conflict, "QuoteChanged", "Someone else changed it in the meantime. Reload it."),
			SalesOutcome.PricesChanged => Fail(StatusCodes.Status409Conflict, "PricesChanged", "The prices or totals changed in the meantime. Check them and send again."),
			SalesOutcome.QuantitiesDiffer => Fail(StatusCodes.Status409Conflict, "QuantitiesDiffer", message!),
			SalesOutcome.CannotSend => Fail(StatusCodes.Status409Conflict, "CannotSend", message!),
			SalesOutcome.NoChange => Fail(StatusCodes.Status409Conflict, "NoChange", "Nothing is changed, so there is nothing to send."),
			SalesOutcome.OrderStatusChanged => Fail(StatusCodes.Status409Conflict, "OrderStatusChanged", "The order changed in the meantime. Reload it."),
			SalesOutcome.OrderInvoiced => Fail(StatusCodes.Status409Conflict, "OrderInvoiced", "The order has an invoice. Void the invoice first."),
			SalesOutcome.OrderShipped => Fail(StatusCodes.Status409Conflict, "OrderShipped", "Part of the order is shipped, so it cannot be cancelled."),
			SalesOutcome.ContentChanged => Fail(StatusCodes.Status409Conflict, "ContentChanged", "The signed copy no longer matches its record."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		/// <summary>The configured address of the portal, or the caller's origin when the API's own CORS list allows it.</summary>
		private string? PortalUrl()
		{
			var url = portal.Value.PortalBaseUrl;
			if (string.IsNullOrWhiteSpace(url))
			{
				var origin = Request.Headers.Origin.FirstOrDefault()?.TrimEnd('/');
				var allowed = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
				url = origin != null && allowed.Any(o => o.Trim().TrimEnd('/') == origin) ? origin : null;
			}
			url = url?.Trim().TrimEnd('/');
			return url is { Length: > 0 and <= ScheduledReportLimits.Url } && Uri.TryCreate(url, UriKind.Absolute, out var uri)
				&& (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? url : null;
		}
	}
}
