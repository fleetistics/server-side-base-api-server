using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.MapIcons
{
	/// <summary>
	/// The map icon library (companyMapIcons_spec.md sections 6.3 and 6.4). Everything except the catalog is for portal owners only.
	/// Error codes: 403 <c>NotAllowed</c>, 404 <c>MapIconNotFound</c> / <c>MapIconColorNotFound</c>, 400 <c>Invalid</c> (with <c>errors</c> per field) /
	/// <c>MapIconPackRefused</c>, 409 <c>NameTaken</c> (field <c>Name</c>) / <c>MapIconChanged</c>, 503 <c>MapIconStorageUnavailable</c>.
	/// The three upload endpoints take multipart/form-data (the project's JSON-only rule has this one exception, by decision).
	/// </summary>
	public class MapIconLibraryController : AuthAPIController
	{
		private const int MaxIconUploadBytes = 5 * 1024 * 1024;   // four SVGs of at most 1 MiB, plus the form
		private const int MaxFileUploadBytes = 2 * 1024 * 1024;
		private const long MaxPackUploadBytes = MapIconPackReader.MaxZipBytes + 1024 * 1024;

		public MapIconLibraryController(IMapIconLibraryService library)
		{
			mLibrary = library;
		}

		/// <summary>Colours, categories, kinds and states with their ids and keys. Open to every signed-in user.</summary>
		[HttpGet("/api/map-icons/catalog")]
		[ProducesResponseType(typeof(MapIconCatalogDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCatalog(CancellationToken cancellationToken) =>
			Ok(await mLibrary.GetCatalogAsync(cancellationToken));

		/// <summary>All icons with their colour files, and how many were edited or replaced. About 300 rows: the client filters and searches.</summary>
		[HttpGet("/api/map-icons")]
		[ProducesResponseType(typeof(MapIconListDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetIcons([FromQuery] bool includeHidden, CancellationToken cancellationToken) =>
			Answer(await mLibrary.ListAsync(UserId, includeHidden, cancellationToken));

		[HttpGet("/api/map-icons/{iconId:int}")]
		[ProducesResponseType(typeof(MapIconDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetIcon([FromRoute] int iconId, CancellationToken cancellationToken) =>
			Answer(await mLibrary.GetAsync(UserId, iconId, cancellationToken));

		/// <summary>Creates an icon from four SVG files (FileBlue, FileOrange, FileRed, FileBlack). Retrying after a lost answer gets 409 <c>NameTaken</c>.</summary>
		[HttpPost("/api/map-icons")]
		[Consumes("multipart/form-data")]
		[RequestSizeLimit(MaxIconUploadBytes)]
		[ProducesResponseType(typeof(MapIconDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> CreateIcon([FromForm] MapIconCreateRequest request, CancellationToken cancellationToken)
		{
			var result = await mLibrary.CreateAsync(UserId, request, cancellationToken);
			return result.Outcome == MapIconOutcome.Done ? Created($"/api/map-icons/{result.Value!.Id}", result.Value) : Failure(result.Outcome, result.Message, result.Errors);
		}

		/// <summary>Changes name, category, tags or visibility. Only the fields present are applied.</summary>
		[HttpPatch("/api/map-icons/{iconId:int}")]
		[ProducesResponseType(typeof(MapIconDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PatchIcon([FromRoute] int iconId, [FromBody] MapIconPatchDto patch, CancellationToken cancellationToken) =>
			Answer(await mLibrary.PatchAsync(UserId, iconId, patch, cancellationToken));

		/// <summary>Replaces the SVG of one colour (<c>colorKey</c>: blue, orange, red or black). The old stored file stays until the cleanup job.</summary>
		[HttpPut("/api/map-icons/{iconId:int}/files/{colorKey}")]
		[Consumes("multipart/form-data")]
		[RequestSizeLimit(MaxFileUploadBytes)]
		[ProducesResponseType(typeof(MapIconDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> ReplaceFile([FromRoute] int iconId, [FromRoute] string colorKey, [FromForm] MapIconFileUploadRequest request, CancellationToken cancellationToken) =>
			Answer(await mLibrary.ReplaceFileAsync(UserId, iconId, colorKey, request.File, cancellationToken));

		/// <summary>
		/// Puts the colour files of the icon that were replaced back to the library's (the file a pack import or the icon's creation brought in), and clears its
		/// "edited" mark. Colours that were not replaced are left alone; nothing to reset is not an error. A rename or a tag change is not undone.
		/// </summary>
		[HttpPost("/api/map-icons/{iconId:int}/files/reset")]
		[ProducesResponseType(typeof(MapIconDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> ResetFiles([FromRoute] int iconId, CancellationToken cancellationToken) =>
			Answer(await mLibrary.ResetFilesAsync(UserId, iconId, cancellationToken));

		/// <summary>The stored (cleaned) SVG of one colour as a download. The original upload is not kept, only its cleaned form.</summary>
		[HttpGet("/api/map-icons/{iconId:int}/files/{colorKey}/download")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "image/svg+xml")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> DownloadFile([FromRoute] int iconId, [FromRoute] string colorKey, CancellationToken cancellationToken)
		{
			var result = await mLibrary.GetDownloadAsync(UserId, iconId, colorKey, cancellationToken);
			if (result.Outcome != MapIconOutcome.Done)
			{
				return Failure(result.Outcome, result.Message, result.Errors);
			}
			// It is a file the user saves, never a page of ours: no sniffing, no script.
			Response.Headers["X-Content-Type-Options"] = "nosniff";
			Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; sandbox";
			return File(result.Value!.Content, "image/svg+xml", result.Value.FileName);
		}

		/// <summary>
		/// Imports an icon pack zip in the layout of Map Icons.zip (index.csv is the manifest). An icon that exists is changed only where its cleaned
		/// file differs. With <c>DryRun</c> nothing is changed. 400 <c>MapIconPackRefused</c> when the whole pack is refused.
		/// </summary>
		[HttpPost("/api/map-icons/import")]
		[Consumes("multipart/form-data")]
		[RequestSizeLimit(MaxPackUploadBytes)]
		[ProducesResponseType(typeof(ImportMapIconsResponseData), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> ImportPack([FromForm] MapIconImportRequest request, CancellationToken cancellationToken) =>
			Answer(await mLibrary.ImportAsync(UserId, request.File, request.DryRun, cancellationToken));

		private IActionResult Answer<T>(MapIconResult<T> result) =>
			result.Outcome == MapIconOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Message, result.Errors);

		private ObjectResult Failure(MapIconOutcome outcome, string? message, IDictionary<string, string[]>? errors) => outcome switch
		{
			MapIconOutcome.NotAllowed => Fail(StatusCodes.Status403Forbidden, nameof(MapIconOutcome.NotAllowed), message ?? "Only the portal owner can use the icon library."),
			MapIconOutcome.NotFound => Fail(StatusCodes.Status404NotFound, "MapIconNotFound", message ?? "There is no such icon."),
			MapIconOutcome.ColorNotFound => Fail(StatusCodes.Status404NotFound, "MapIconColorNotFound", message ?? "There is no such colour."),
			MapIconOutcome.Invalid when errors != null => FailFields(StatusCodes.Status400BadRequest, nameof(MapIconOutcome.Invalid), message ?? "The icon is not valid.", errors),
			MapIconOutcome.Invalid => Fail(StatusCodes.Status400BadRequest, nameof(MapIconOutcome.Invalid), message ?? "The icon is not valid."),
			MapIconOutcome.NameTaken => FailFields(StatusCodes.Status409Conflict, nameof(MapIconOutcome.NameTaken), "That name is already used in this category.",
				new Dictionary<string, string[]> { ["Name"] = ["Another icon of this category already has that name."] }),
			MapIconOutcome.Conflict => Fail(StatusCodes.Status409Conflict, "MapIconChanged", message ?? "The icon library changed while this was being saved. Reload it and try again."),
			MapIconOutcome.PackRefused => Fail(StatusCodes.Status400BadRequest, "MapIconPackRefused", message ?? "The pack was refused."),
			MapIconOutcome.StorageUnavailable => Fail(StatusCodes.Status503ServiceUnavailable, "MapIconStorageUnavailable", "The icon file storage is not available."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private readonly IMapIconLibraryService mLibrary;
	}
}
