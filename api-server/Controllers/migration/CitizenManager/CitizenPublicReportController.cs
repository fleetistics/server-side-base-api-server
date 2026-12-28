using System.Text.Json;
using api_server.Controllers.Base;
using api_server.FleetManagement;
using db_model.FleetManagement;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace api_server.CitizenManager
{
	/// <summary>Keeps the framework from reading a multipart body before the action has checked the request.</summary>
	public sealed class LeaveFormUnreadAttribute : Attribute, IResourceFilter
	{
		public void OnResourceExecuting(ResourceExecutingContext context)
		{
			var factories = context.ValueProviderFactories;
			factories.RemoveType<FormValueProviderFactory>();
			factories.RemoveType<FormFileValueProviderFactory>();
			factories.RemoveType<JQueryFormValueProviderFactory>();
		}

		public void OnResourceExecuted(ResourceExecutedContext context)
		{
		}
	}

	/// <summary>
	/// The public "Report a Problem" form. Nobody is signed in here and a token is never read: the company comes from the key of the link. A key that
	/// is unknown, old, malformed or switched off gets the same 404 ReportFormNotFound.
	/// </summary>
	[AllowAnonymous]
	public class CitizenPublicReportController(ICitizenPublicReportService reports, CitizenReportLimits limits, IIncidentFileStore store,
		IWorkOrderPhotoProcessor processor, ILogger<CitizenPublicReportController> logger) : BaseAPIController
	{
		private const string Route = "/api/public/citizen-report/{key}";
		private const long MaxRequestBytes = 52 * 1024 * 1024;
		private const int MaxReportBytes = 32 * 1024;
		private const int MaxPhotos = 5;
		private const int MaxPhotoBytes = IncidentLimits.PictureOrPdfBytes;
		private static readonly TimeSpan ReadLimit = TimeSpan.FromMinutes(10);
		private static readonly JsonSerializerOptions ReportJson = new() { PropertyNameCaseInsensitive = true };

		[HttpGet(Route)]
		[EnableRateLimiting(CitizenReportLimits.OpenPolicy)]
		[ProducesResponseType(typeof(CitizenPublicFormDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetPublicReportForm([FromRoute] string key, CancellationToken cancellationToken)
		{
			var form = await reports.FindAsync(key, cancellationToken);
			return form == null ? NoForm() : Ok(new CitizenPublicFormDto
			{
				CompanyName = form.CompanyName, Title = form.Title, Introduction = form.Introduction, Areas = CitizenLists.Areas,
				Categories = CitizenLists.Categories.Select(c => new CitizenPublicCategoryDto { Code = c.Code, AreaCode = c.AreaCode, Name = c.Name, Subs = c.Subs }).ToList(),
			});
		}

		[HttpPost(Route)]
		[EnableRateLimiting(CitizenReportLimits.SendPolicy)]
		[RequestSizeLimit(MaxRequestBytes)]
		[LeaveFormUnread]
		[ProducesResponseType(typeof(CitizenPublicReceiptDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> SendPublicReport([FromRoute] string key, CancellationToken cancellationToken)
		{
			var form = await reports.FindAsync(key, cancellationToken);
			if (form == null) return NoForm();
			if (!limits.TryCountForForm(form.Id)) return Busy();
			using var place = limits.TryReceive(HttpContext);
			if (place == null) return Busy();
			if (Request.ContentLength is not { } length) return Fail(StatusCodes.Status411LengthRequired, "LengthRequired", "The size of the report is missing.");
			if (length > MaxRequestBytes) return Fail(StatusCodes.Status413PayloadTooLarge, "TooLarge", "The report is too large.");

			using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			limit.CancelAfter(ReadLimit);
			var photos = new List<StoredReportPhoto>();
			var handedOver = false;
			// From here on the report was read: the sender's page can show a refusal, if the answer reaches it.
			var parsed = false;
			try
			{
				if (!MediaTypeHeaderValue.TryParse(Request.ContentType, out var type) || !type.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase)
					|| HeaderUtilities.RemoveQuotes(type.Boundary).Value is not { Length: > 0 and <= 100 } boundary)
					return Refused("Report", "The report could not be read.");
				var reader = new MultipartReader(boundary, Request.Body);

				var first = await reader.ReadNextSectionAsync(limit.Token);
				if (first == null || NameOf(first) != "report" || await ReadAsync(first.Body, MaxReportBytes, limit.Token) is not { } json)
					return Refused("Report", "The report could not be read.");
				CitizenPublicReportDto? report;
				try
				{
					report = JsonSerializer.Deserialize<CitizenPublicReportDto>(json, ReportJson);
				}
				catch (JsonException)
				{
					report = null;
				}
				if (report == null) return Refused("Report", "The report could not be read.");
				parsed = true;
				// Never a "received" for a robot.
				if (!string.IsNullOrEmpty(report.Website)) return await AfterTheRestAsync(Refused("Report", "The report could not be accepted."), limit.Token);

				var errors = new Dictionary<string, string[]>();
				if (report.SubmissionId is not { } submissionId || submissionId == Guid.Empty) errors["SubmissionId"] = ["The report has no id."];
				CitizenCaseCreation.Check(CitizenPublicReportService.CaseOf(report), nameRequired: false, errors);
				if (report.WantsReceipt && report.IsAnonymous) errors["WantsReceipt"] = ["An anonymous report gets no receipt."];
				else if (report.WantsReceipt && string.IsNullOrWhiteSpace(report.ReporterEmail)) errors["WantsReceipt"] = ["Enter an email address, or clear the receipt box."];
				if (errors.Count > 0) return await AfterTheRestAsync(Refused(errors), limit.Token);

				if (await reports.SavedAsync(form.CompanyId, report.SubmissionId!.Value, cancellationToken) is { } earlier)
				{
					return await AfterTheRestAsync(Ok(earlier), limit.Token);
				}

				while (await reader.ReadNextSectionAsync(limit.Token) is { } section)
				{
					var position = photos.Count + 1;
					if (NameOf(section) != "photo") return await AfterTheRestAsync(Refused("Report", "The report has a part that is not expected."), limit.Token);
					if (position > MaxPhotos) return await AfterTheRestAsync(Refused("Photos", $"At most {MaxPhotos} photos."), limit.Token);
					if (!store.Available) return await AfterTheRestAsync(NoStorage(), limit.Token);
					var content = await ReadAsync(section.Body, MaxPhotoBytes, limit.Token);
					var processed = content == null ? null : await processor.ProcessAsync(content, limit.Token);
					var rejected = $"Photo {position} is not a JPG, PNG or WebP picture of at most 10 MB.";
					if (processed == null) return await AfterTheRestAsync(Refused("Photos", rejected), limit.Token);
					var fileName = Guid.NewGuid().ToString("N") + ".jpg";
					long? size;
					try
					{
						size = await store.WriteAsync(fileName, processed.Jpeg, Stream.Null, int.MaxValue, limit.Token);
					}
					// The store's failure, not the sender's.
					catch (Exception e) when (e is IOException or UnauthorizedAccessException)
					{
						logger.LogError(e, "A photo of a public report could not be stored");
						return await AfterTheRestAsync(NoStorage(), limit.Token);
					}
					if (size == null) return await AfterTheRestAsync(Refused("Photos", rejected), limit.Token);
					photos.Add(new StoredReportPhoto(fileName, size.Value));
				}

				handedOver = true;
				return Ok(await reports.SaveAsync(form, report, photos, cancellationToken));
			}
			catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && limit.IsCancellationRequested)
			{
				return Fail(StatusCodes.Status408RequestTimeout, "TooSlow", "Sending the report took too long.");
			}
			// A body that is broken off or not the multipart it says to be.
			catch (Exception e) when (!handedOver && e is IOException or InvalidDataException && e is not BadHttpRequestException)
			{
				var refusal = Refused("Report", "The report could not be read.");
				if (!parsed) return refusal;
				try
				{
					return await AfterTheRestAsync(refusal, limit.Token);
				}
				catch (Exception again) when (again is IOException or OperationCanceledException)
				{
					return refusal;
				}
			}
			finally
			{
				if (!handedOver) reports.Delete(photos);
			}
		}

		/// <summary>
		/// Gives the answer after throwing away what is still being sent: a connection closed on a browser that is still sending would lose the answer.
		/// </summary>
		private async Task<IActionResult> AfterTheRestAsync(IActionResult answer, CancellationToken cancellationToken)
		{
			await Request.Body.CopyToAsync(Stream.Null, cancellationToken);
			return answer;
		}

		private ObjectResult NoStorage() => Fail(StatusCodes.Status503ServiceUnavailable, "FileStorageUnavailable", "Photos cannot be received right now.");

		private static string? NameOf(MultipartSection section) =>
			ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition) ? HeaderUtilities.RemoveQuotes(disposition.Name).Value : null;

		/// <summary>A part in memory, or null when it is larger than the limit.</summary>
		private static async Task<byte[]?> ReadAsync(Stream part, int limit, CancellationToken cancellationToken)
		{
			using var content = new MemoryStream();
			var block = new byte[81920];
			int read;
			while (content.Length <= limit && (read = await part.ReadAsync(block, cancellationToken)) > 0) content.Write(block, 0, read);
			return content.Length > limit ? null : content.ToArray();
		}

		private ObjectResult NoForm() => Fail(StatusCodes.Status404NotFound, "ReportFormNotFound", "This form is not available.");

		private ObjectResult Busy() => Fail(StatusCodes.Status429TooManyRequests, "TooManyRequests", "Too many attempts. Please wait a minute and try again.");

		private ObjectResult Refused(string field, string message) => Refused(new Dictionary<string, string[]> { [field] = [message] });

		private ObjectResult Refused(IDictionary<string, string[]> errors) =>
			FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", errors.First().Value[0], errors);
	}
}
