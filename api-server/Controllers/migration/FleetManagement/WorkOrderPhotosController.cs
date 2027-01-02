using api_server.Controllers.Base;
using api_server.Idempotency;
using db_model.FleetManagement;
using Microsoft.AspNetCore.Mvc;

namespace api_server.FleetManagement
{
	/// <summary>
	/// The photos of a maintenance order. The files are private: they are served only here, to members of the order's company. Errors: 404 <c>WorkOrderNotFound</c>,
	/// <c>PhotoNotFound</c>, <c>PhotoFileMissing</c>; 400 <c>PhotoRejected</c>; 409 <c>TooManyPhotos</c>; 503 <c>PhotoStorageUnavailable</c>.
	/// </summary>
	public class WorkOrderPhotosController : AuthAPIController
	{
		/// <summary>A little above the file limit, for the multipart envelope; a larger file within it gets <c>PhotoRejected</c>.</summary>
		private const long MaxRequestBytes = WorkOrderLimits.PhotoBytes + 1024 * 1024;

		public WorkOrderPhotosController(IWorkOrderPhotosService photos)
		{
			mPhotos = photos;
		}

		/// <summary>Adds one photo (field <c>File</c>). Needs an Idempotency-Key.</summary>
		[HttpPost("/api/fleet/work-orders/{id:int}/photos")]
		[Idempotent]
		[Consumes("multipart/form-data")]
		[RequestSizeLimit(MaxRequestBytes)]
		[RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
		[ProducesResponseType(typeof(WorkOrderPhotoDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> AddWorkOrderPhoto([FromRoute] int id, [FromForm] WorkOrderPhotoUploadRequest request, CancellationToken cancellationToken)
		{
			var result = await mPhotos.AddAsync(CompanyId, UserId, id, request.File, cancellationToken);
			return result.Outcome == WorkOrderPhotoOutcome.Done ? Created($"/api/fleet/work-orders/{id}/photos/{result.Photo!.Id}", result.Photo) : Failure(result.Outcome);
		}

		[HttpGet("/api/fleet/work-orders/{id:int}/photos/{photoId:int}")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "image/jpeg")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetWorkOrderPhoto([FromRoute] int id, [FromRoute] int photoId, CancellationToken cancellationToken)
		{
			var result = await mPhotos.OpenAsync(CompanyId, UserId, id, photoId, cancellationToken);
			if (result.Outcome != WorkOrderPhotoOutcome.Done) return Failure(result.Outcome);
			Response.Headers["X-Content-Type-Options"] = "nosniff";
			Response.Headers["Cache-Control"] = "private";
			Response.Headers.Append("Vary", "Authorization");
			return File(result.Content!, "image/jpeg");
		}

		[HttpDelete("/api/fleet/work-orders/{id:int}/photos/{photoId:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> RemoveWorkOrderPhoto([FromRoute] int id, [FromRoute] int photoId, CancellationToken cancellationToken)
		{
			var result = await mPhotos.RemoveAsync(CompanyId, UserId, id, photoId, cancellationToken);
			return result.Outcome == WorkOrderPhotoOutcome.Done ? NoContent() : Failure(result.Outcome);
		}

		private ObjectResult Failure(WorkOrderPhotoOutcome outcome)
		{
			var code = outcome.ToString();
			return outcome switch
			{
				WorkOrderPhotoOutcome.WorkOrderNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such maintenance order."),
				WorkOrderPhotoOutcome.PhotoNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such photo."),
				WorkOrderPhotoOutcome.PhotoFileMissing => Fail(StatusCodes.Status404NotFound, code, "Photo not available."),
				WorkOrderPhotoOutcome.PhotoRejected => FailFields(StatusCodes.Status400BadRequest, code, "Use a PNG, JPG or WebP picture of at most 10 MB and 50 megapixels.",
					new Dictionary<string, string[]> { ["File"] = ["Use a PNG, JPG or WebP picture of at most 10 MB and 50 megapixels."] }),
				WorkOrderPhotoOutcome.TooManyPhotos => Fail(StatusCodes.Status409Conflict, code, $"An order can have at most {WorkOrderLimits.Photos} photos."),
				WorkOrderPhotoOutcome.PhotoStorageUnavailable => Fail(StatusCodes.Status503ServiceUnavailable, code, "Photos are not available right now."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
		}

		private readonly IWorkOrderPhotosService mPhotos;
	}
}
