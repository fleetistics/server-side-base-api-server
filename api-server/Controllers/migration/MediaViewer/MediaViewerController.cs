using System.Globalization;
using api_server.Controllers.Base;
using api_server.FleetManagement;
using Microsoft.AspNetCore.Mvc;

namespace api_server.MediaViewer
{
	/// <summary>
	/// The Media Viewer: the photos of the maintenance orders and the photos and videos of the incidents of the company of the session; any signed-in
	/// user. The files themselves are read through the order and incident endpoints.
	/// </summary>
	public class MediaViewerController(IMediaViewerService media, IWorkOrderPhotosService photos, IIncidentFilesService incidentFiles, TimeProvider time) : AuthAPIController
	{
		private const string Route = "/api/media-viewer";

		/// <summary><c>period</c>: today, yesterday, 7days, 30days, month or custom. <c>source</c>: order or incident; anything else is both.</summary>
		[HttpGet(Route)]
		[ProducesResponseType(typeof(MediaViewerPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMediaViewerItems([FromQuery] string? period, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? source,
			[FromQuery] string[]? flags, [FromQuery] int[]? people, [FromQuery] bool archived = false, [FromQuery] int page = 1, CancellationToken cancellationToken = default)
		{
			var query = new MediaViewerQuery(period, from, to, source, flags ?? [], people ?? [], archived, Math.Clamp(page, 1, 1_000_000));
			var (result, field, message) = await media.ListAsync(CompanyId, UserId, query, cancellationToken);
			return field == null ? Ok(result) : Invalid(field, message!);
		}

		[HttpGet(Route + "/items/{source}/{id:int}")]
		[ProducesResponseType(typeof(MediaViewerRowDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMediaViewerItem([FromRoute] string source, [FromRoute] int id, CancellationToken cancellationToken)
		{
			var item = IsSource(source) ? await media.GetAsync(CompanyId, UserId, source, id, cancellationToken) : null;
			return item == null ? NoMedia() : Ok(item);
		}

		[HttpGet(Route + "/people")]
		[ProducesResponseType(typeof(List<MediaViewerPersonDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMediaViewerPeople(CancellationToken cancellationToken) => Ok(await media.PeopleAsync(CompanyId, UserId, cancellationToken));

		[HttpPost(Route + "/marks")]
		[ProducesResponseType(typeof(MediaViewerMarksResultDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> SetMediaViewerMarks([FromBody] MediaViewerMarksDto request, CancellationToken cancellationToken)
		{
			if (!Valid(request.Items, MediaViewerLimits.PageSize)) return Invalid("Items", $"Give 1 to {MediaViewerLimits.PageSize} items.");
			if (new[] { request.Flagged, request.Locked, request.Archived }.Count(v => v != null) != 1) return Invalid("Flagged", "Give exactly one of Flagged, Locked or Archived.");
			var result = await media.MarkAsync(CompanyId, UserId, request, cancellationToken);
			return result == null ? NoMedia() : Ok(result);
		}

		/// <summary>The items as one ZIP, written while it is read. A file that is not there is left out and named inside.</summary>
		[HttpPost(Route + "/download")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "application/zip")]
		public async Task<IActionResult> DownloadMediaViewerItems([FromBody] MediaViewerDownloadDto request, CancellationToken cancellationToken)
		{
			if (!Valid(request.Items, MediaViewerLimits.DownloadItems)) return Invalid("Items", $"Give 1 to {MediaViewerLimits.DownloadItems} items.");
			var items = request.Items.DistinctBy(r => (r.Source, r.Id)).ToList();
			var rows = await media.FindAsync(CompanyId, UserId, items, cancellationToken);
			if (rows.Count == 0) return NoMedia();
			if (rows.Sum(r => r.SizeBytes) > MediaViewerLimits.DownloadBytes)
				return Invalid("Items", "These files are larger than 300 MB together. Select fewer.");

			var found = rows.ToDictionary(r => (r.Source, r.Id));
			var missing = new List<string>();
			MediaViewerZip? zip = null;
			try
			{
				foreach (var item in items)
				{
					if (!found.TryGetValue((item.Source, item.Id), out var row))
					{
						missing.Add($"{item.Source}-{item.Id}");
						continue;
					}
					var name = MediaViewerZip.EntryName(row.Title.Split(" · ")[0], row.Name, row.Kind == "photo");
					await using var content = await OpenAsync(row, cancellationToken);
					if (content == null)
					{
						missing.Add(name);
						continue;
					}
					// The answer starts with the first file that is there, so that "none" can still be a 404.
					if (zip == null)
					{
						Response.ContentType = "application/zip";
						Response.Headers["Content-Disposition"] = string.Create(CultureInfo.InvariantCulture, $"attachment; filename=\"media-{time.GetUtcNow():yyyyMMdd-HHmm}.zip\"");
						Response.Headers["X-Content-Type-Options"] = "nosniff";
						Response.Headers["Cache-Control"] = "private";
						zip = await MediaViewerZip.CreateAsync(Response.Body, cancellationToken);
					}
					await zip.AddAsync(name, content, cancellationToken);
				}
				if (zip == null) return NoMedia();
				await zip.AddMissingAsync(missing, cancellationToken);
				return new EmptyResult();
			}
			finally
			{
				if (zip != null) await zip.DisposeAsync();
			}
		}

		private async Task<Stream?> OpenAsync(MediaViewerRowDto row, CancellationToken cancellationToken) =>
			row.Source == MediaViewerSource.Order
				? (await photos.OpenAsync(CompanyId, UserId, row.ParentId, row.Id, cancellationToken)).Content
				: (await incidentFiles.OpenAsync(CompanyId, UserId, row.ParentId, row.Id, cancellationToken)).Content;

		private static bool IsSource(string? source) => source is MediaViewerSource.Order or MediaViewerSource.Incident;

		private static bool Valid(List<MediaViewerRefDto>? items, int most) => items is { Count: > 0 } && items.Count <= most && items.All(r => r != null && IsSource(r.Source));

		private ObjectResult Invalid(string field, string message) =>
			FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", message, new Dictionary<string, string[]> { [field] = [message] });

		private ObjectResult NoMedia() => Fail(StatusCodes.Status404NotFound, "MediaNotFound", "That item does not exist.");
	}
}
