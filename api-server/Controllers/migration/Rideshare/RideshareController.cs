using api_server.Controllers.Base;
using api_server.Controllers.Join;
using api_server.FleetManagement;
using api_server.Idempotency;
using db_model.FleetManagement;
using db_model.Rideshare;
using db_model.ScheduledReports;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace api_server.Rideshare
{
	/// <summary>
	/// Rideshare: employees reserve, check out and check in company vehicles. Any signed-in user, everything scoped to the token's company. Errors: 400
	/// ValidationFailed with field errors, 404 ReservationNotFound or AssetNotFound, 409 with the reason as code.
	/// </summary>
	public class RideshareController(IRideshareService service, IRideshareReads reads, IRideshareFilesService files, IRideshareSettingsService settings,
		IOptions<JoinOptions> portal, IConfiguration configuration) : AuthAPIController
	{
		private const string Base = "/api/rideshare";
		private const string Reservations = Base + "/reservations";
		private const long MaxRequestBytes = IncidentLimits.PictureOrPdfBytes + 1024 * 1024;

		[HttpGet(Base + "/figures")]
		[ProducesResponseType(typeof(RideshareFiguresDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetRideshareFigures(CancellationToken cancellationToken) => Ok(await reads.FiguresAsync(CompanyId, UserId, cancellationToken));

		[HttpGet(Base + "/dashboard")]
		[ProducesResponseType(typeof(RideshareDashboardDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetRideshareDashboard(CancellationToken cancellationToken) => Ok(await reads.DashboardAsync(CompanyId, UserId, cancellationToken));

		[HttpGet(Base + "/board")]
		[ProducesResponseType(typeof(RideshareBoardDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetRideshareBoard([FromQuery] DateOnly? from, [FromQuery] bool showExcluded, CancellationToken cancellationToken) =>
			Ok(await reads.BoardAsync(CompanyId, UserId, from, showExcluded, cancellationToken));

		[HttpGet(Base + "/options")]
		[ProducesResponseType(typeof(RideshareOptionsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetRideshareOptions(CancellationToken cancellationToken) => Ok(await reads.OptionsAsync(CompanyId, UserId, cancellationToken));

		[HttpGet(Base + "/assets")]
		[ProducesResponseType(typeof(RideshareAssetListDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetRideshareAssets(CancellationToken cancellationToken) => Ok(await reads.AssetsAsync(CompanyId, UserId, null, cancellationToken));

		[HttpPut(Base + "/assets/{assetId:int}")]
		[ProducesResponseType(typeof(RideshareAssetDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(RideshareAssetConflictDto), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveRideshareAsset([FromRoute] int assetId, [FromBody] RideshareAssetSaveDto body, CancellationToken cancellationToken)
		{
			var result = await service.SaveAssetAsync(CompanyId, UserId, assetId, body, cancellationToken);
			if (result.Code == null) return Ok(result.Asset);
			if (result.Errors != null) return FailFields(result.Status, result.Code, result.Detail!, result.Errors);
			if (result.Coming == null) return Fail(result.Status, result.Code, result.Detail!);
			return Conflict(new RideshareAssetConflictDto
			{
				Status = result.Status, Title = result.Code, Detail = result.Detail, Reservations = result.Coming, TimeZoneId = result.TimeZoneId!,
			});
		}

		[HttpGet(Reservations)]
		[ProducesResponseType(typeof(RideshareReservationPageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetRideshareReservations([FromQuery] RideshareReservationQuery query, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			if (query.Filter is < 1 or > 7) errors["Filter"] = ["There is no such filter."];
			if (query.Page < 1) errors["Page"] = ["The first page is 1."];
			return errors.Count > 0
				? FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the entries.", errors)
				: Ok(await reads.ListAsync(CompanyId, UserId, query, cancellationToken));
		}

		[HttpGet(Reservations + "/{id:int}")]
		[ProducesResponseType(typeof(RideshareReservationDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetRideshareReservation([FromRoute] int id, CancellationToken cancellationToken) =>
			Answer(await service.GetAsync(CompanyId, UserId, id, cancellationToken));

		[HttpPost(Reservations)]
		[Idempotent]
		[ProducesResponseType(typeof(RideshareReservationDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateRideshareReservation([FromBody] RideshareReservationSaveDto body, CancellationToken cancellationToken)
		{
			var result = await service.CreateAsync(CompanyId, UserId, body, PortalUrl(), cancellationToken);
			return result.Code == null ? Created($"{Reservations}/{result.Reservation!.Id}", result.Reservation) : Answer(result);
		}

		[HttpPut(Reservations + "/{id:int}")]
		[ProducesResponseType(typeof(RideshareReservationDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateRideshareReservation([FromRoute] int id, [FromBody] RideshareReservationSaveDto body, CancellationToken cancellationToken) =>
			Answer(await service.UpdateAsync(CompanyId, UserId, id, body, PortalUrl(), cancellationToken));

		[HttpPost(Reservations + "/{id:int}/cancel")]
		[Idempotent]
		[ProducesResponseType(typeof(RideshareReservationDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CancelRideshareReservation([FromRoute] int id, [FromBody] RideshareVersionDto body, CancellationToken cancellationToken) =>
			Answer(await service.CancelAsync(CompanyId, UserId, id, body.Version, cancellationToken));

		[HttpPost(Reservations + "/{id:int}/check-out")]
		[Idempotent]
		[ProducesResponseType(typeof(RideshareReservationDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CheckOutRideshareReservation([FromRoute] int id, [FromBody] RideshareCheckDto body, CancellationToken cancellationToken) =>
			Answer(await service.CheckOutAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Reservations + "/{id:int}/check-in")]
		[Idempotent]
		[ProducesResponseType(typeof(RideshareReservationDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CheckInRideshareReservation([FromRoute] int id, [FromBody] RideshareCheckDto body, CancellationToken cancellationToken) =>
			Answer(await service.CheckInAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Reservations + "/{id:int}/files")]
		[Idempotent]
		[Consumes("application/octet-stream")]
		[RequestSizeLimit(MaxRequestBytes)]
		[ProducesResponseType(typeof(RideshareFileDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> AddRideshareFile([FromRoute] int id, [FromQuery] short stage, [FromHeader(Name = "X-File-Name")] string? fileName,
			CancellationToken cancellationToken)
		{
			var name = fileName == null ? null : Uri.UnescapeDataString(fileName);
			var result = await files.AddAsync(CompanyId, UserId, id, stage, Request.Body, Request.ContentLength, name, cancellationToken);
			if (result.StageClosed) return Closed();
			return result.Outcome == IncidentFileOutcome.Done ? Created($"{Reservations}/{id}/files/{result.File!.Id}", result.File) : Failure(result.Outcome);
		}

		[HttpGet(Reservations + "/{id:int}/files/{fileId:int}")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "application/octet-stream")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetRideshareFile([FromRoute] int id, [FromRoute] int fileId, CancellationToken cancellationToken)
		{
			var result = await files.OpenAsync(CompanyId, UserId, id, fileId, cancellationToken);
			if (result.Outcome != IncidentFileOutcome.Done) return Failure(result.Outcome);
			Response.Headers["X-Content-Type-Options"] = "nosniff";
			Response.Headers["Cache-Control"] = "private";
			Response.Headers.Append("Vary", "Authorization");
			return File(result.Content!, result.File!.ContentType);
		}

		[HttpDelete(Reservations + "/{id:int}/files/{fileId:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> RemoveRideshareFile([FromRoute] int id, [FromRoute] int fileId, CancellationToken cancellationToken)
		{
			var result = await files.RemoveAsync(CompanyId, UserId, id, fileId, cancellationToken);
			if (result.StageClosed) return Closed();
			return result.Outcome == IncidentFileOutcome.Done ? NoContent() : Failure(result.Outcome);
		}

		[HttpGet(Base + "/settings")]
		[ProducesResponseType(typeof(RideshareSettingsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetRideshareSettings(CancellationToken cancellationToken) => Ok(await settings.GetAsync(CompanyId, cancellationToken));

		[HttpPut(Base + "/settings/reminders/{reminderId:int}")]
		[ProducesResponseType(typeof(RideshareSettingsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> SaveRideshareReminder([FromRoute] int reminderId, [FromBody] RideshareReminderDto body, CancellationToken cancellationToken) =>
			Answer(await settings.SaveReminderAsync(CompanyId, (short)Math.Clamp(reminderId, 0, 100), body, cancellationToken));

		[HttpPut(Base + "/settings/keys")]
		[ProducesResponseType(typeof(RideshareSettingsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveRideshareKeys([FromBody] RideshareKeysSaveDto body, CancellationToken cancellationToken) =>
			Answer(await settings.SaveKeysAsync(CompanyId, body, PortalUrl(), cancellationToken));

		[HttpGet(Base + "/reports")]
		[ProducesResponseType(typeof(RideshareReportsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetRideshareReports(CancellationToken cancellationToken) => Ok(await reads.ReportsAsync(CompanyId, UserId, cancellationToken));

		[HttpGet(Base + "/reports/export")]
		[ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "text/csv")]
		public async Task<IActionResult> ExportRideshareReservations(CancellationToken cancellationToken) =>
			File(await reads.ExportAsync(CompanyId, UserId, cancellationToken), "text/csv; charset=utf-8", "rideshare-reservations.csv");

		/// <summary>The configured address of the portal, or the caller's origin when the API's own CORS list allows it (as for scheduled reports).</summary>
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

		private IActionResult Answer(RideshareResult result) =>
			result.Code == null ? Ok(result.Reservation)
			: result.Errors != null ? FailFields(result.Status, result.Code, result.Detail!, result.Errors)
			: Fail(result.Status, result.Code, result.Detail!);

		private IActionResult Answer(RideshareSettingsResult result) =>
			result.Errors != null ? FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the entries.", result.Errors)
			: result.Changed ? Fail(StatusCodes.Status409Conflict, "SettingsChanged", "Someone else saved the key instructions.")
			: Ok(result.Settings);

		private ObjectResult Closed() => Fail(StatusCodes.Status409Conflict, "StageClosed", "The photos of this inspection can no longer be changed.");

		private ObjectResult Failure(IncidentFileOutcome outcome)
		{
			const string rejected = "Use a JPG, PNG or WebP picture of at most 10 MB.";
			var code = outcome.ToString();
			return outcome switch
			{
				IncidentFileOutcome.IncidentNotFound => Fail(StatusCodes.Status404NotFound, "ReservationNotFound", "There is no such reservation."),
				IncidentFileOutcome.FileNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such file."),
				IncidentFileOutcome.FileMissing => Fail(StatusCodes.Status404NotFound, code, "File not available."),
				IncidentFileOutcome.FileRejected => FailFields(StatusCodes.Status400BadRequest, code, rejected, new Dictionary<string, string[]> { ["File"] = [rejected] }),
				IncidentFileOutcome.TooManyFiles => Fail(StatusCodes.Status409Conflict, code, $"An inspection can have at most {RideshareLimits.Photos} photos."),
				IncidentFileOutcome.FileStorageUnavailable => Fail(StatusCodes.Status503ServiceUnavailable, code, "Files are not available right now."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
		}
	}
}
