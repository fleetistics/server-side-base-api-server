using api_server.Controllers.Base;
using api_server.Idempotency;
using db_model.FleetManagement;
using Microsoft.AspNetCore.Mvc;

namespace api_server.FleetManagement
{
	/// <summary>
	/// Fleet ▸ Incidents: the incidents of the caller's company, their files and the emails to departments. Any member of the company may read and write; every query is
	/// scoped to the CompanyId of the token. Nothing is deleted. Errors: 400 <c>ValidationFailed</c>, <c>AssetNotFound</c>, <c>DriverNotMember</c>, <c>FileRejected</c>,
	/// <c>DepartmentWithoutEmail</c> (on the field); 404 <c>IncidentNotFound</c>, <c>FileNotFound</c>, <c>FileMissing</c>; 409 <c>IncidentChanged</c>,
	/// <c>TooManyFiles</c>; 503 <c>FileStorageUnavailable</c>, <c>EmailNotAvailable</c>.
	/// </summary>
	public class IncidentsController : AuthAPIController
	{
		/// <summary>A little over the largest file, so the service itself refuses one that is too large.</summary>
		private const long MaxRequestBytes = IncidentLimits.VideoBytes + 1024 * 1024;

		public IncidentsController(IIncidentsService incidents, IIncidentFilesService files, IIncidentSharesService shares)
		{
			mIncidents = incidents;
			mFiles = files;
			mShares = shares;
		}

		/// <summary>One page. Show: open, critical (open and Critical), injuries (open), month (the company's current one). Sort: reported (default, newest first), incident, type, asset, driver, severity, status, shared.</summary>
		[HttpGet("/api/fleet/incidents")]
		[ProducesResponseType(typeof(IncidentPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetIncidents([FromQuery] string? search, [FromQuery] short? typeId, [FromQuery] short? statusId, [FromQuery] string? sort,
			[FromQuery] bool descending, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken cancellationToken = default,
			[FromQuery] string? show = null)
		{
			if (show is not (null or "open" or "critical" or "injuries" or "month"))
				return FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the entries.", new Dictionary<string, string[]> { ["Show"] = ["There is no such filter."] });
			var size = Math.Clamp(pageSize, 1, IncidentLimits.PageSize);
			return Ok(await mIncidents.ListAsync(CompanyId, UserId, new IncidentQuery(search, typeId, statusId, sort, descending, show), Math.Max(page, 1), size, cancellationToken));
		}

		[HttpGet("/api/fleet/incidents/summary")]
		[ProducesResponseType(typeof(IncidentSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetIncidentSummary(CancellationToken cancellationToken)
		{
			return Ok(await mIncidents.SummaryAsync(CompanyId, UserId, cancellationToken));
		}

		[HttpGet("/api/fleet/incidents/{id:int}")]
		[ProducesResponseType(typeof(IncidentDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetIncident([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mIncidents.GetAsync(CompanyId, UserId, id, cancellationToken);
			return result.Outcome == IncidentOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
		}

		/// <summary>Records an incident. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/fleet/incidents")]
		[Idempotent]
		[ProducesResponseType(typeof(IncidentDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateIncident([FromBody] IncidentCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mIncidents.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == IncidentOutcome.Done ? Created($"/api/fleet/incidents/{result.Value!.Id}", result.Value) : Failure(result.Outcome);
		}

		/// <summary>Changes the fields that are sent.</summary>
		[HttpPatch("/api/fleet/incidents/{id:int}")]
		[ProducesResponseType(typeof(IncidentDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PatchIncident([FromRoute] int id, [FromBody] IncidentPatchDto body, CancellationToken cancellationToken)
		{
			var result = await mIncidents.PatchAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == IncidentOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
		}

		/// <summary>
		/// Adds one file. The request body is the file itself (application/octet-stream) and X-File-Name is its percent-encoded name. Not multipart: form binding would read
		/// the whole file before anything is checked. Needs an Idempotency-Key.
		/// </summary>
		[HttpPost("/api/fleet/incidents/{id:int}/files")]
		[Idempotent]
		[Consumes("application/octet-stream")]
		[RequestSizeLimit(MaxRequestBytes)]
		[ProducesResponseType(typeof(IncidentFileDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> AddIncidentFile([FromRoute] int id, [FromHeader(Name = "X-File-Name")] string? fileName, CancellationToken cancellationToken)
		{
			var name = fileName == null ? null : Uri.UnescapeDataString(fileName);
			var result = await mFiles.AddAsync(CompanyId, UserId, id, Request.Body, Request.ContentLength, name, cancellationToken);
			return result.Outcome == IncidentFileOutcome.Done ? Created($"/api/fleet/incidents/{id}/files/{result.File!.Id}", result.File) : Failure(result.Outcome);
		}

		[HttpGet("/api/fleet/incidents/{id:int}/files/{fileId:int}")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "application/octet-stream")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetIncidentFile([FromRoute] int id, [FromRoute] int fileId, CancellationToken cancellationToken)
		{
			var result = await mFiles.OpenAsync(CompanyId, UserId, id, fileId, cancellationToken);
			if (result.Outcome != IncidentFileOutcome.Done) return Failure(result.Outcome);
			Response.Headers["X-Content-Type-Options"] = "nosniff";
			Response.Headers["Cache-Control"] = "private";
			Response.Headers.Append("Vary", "Authorization");
			var file = result.File!;
			// A PDF is always a download.
			return file.KindId == IncidentFileKind.Pdf ? File(result.Content!, file.ContentType, file.Name) : File(result.Content!, file.ContentType);
		}

		/// <summary>The departments with the company's contact for each.</summary>
		[HttpGet("/api/fleet/incidents/departments")]
		[ProducesResponseType(typeof(List<IncidentDepartmentDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetIncidentDepartments(CancellationToken cancellationToken)
		{
			return Ok(await mShares.DepartmentsAsync(CompanyId, cancellationToken));
		}

		[HttpPatch("/api/fleet/incidents/departments")]
		[ProducesResponseType(typeof(List<IncidentDepartmentDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> PatchIncidentDepartments([FromBody] IncidentDepartmentsPatchDto body, CancellationToken cancellationToken)
		{
			return Ok(await mShares.SaveDepartmentsAsync(CompanyId, body, cancellationToken));
		}

		/// <summary>Emails the incident to departments and returns it. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/fleet/incidents/{id:int}/shares")]
		[Idempotent]
		[ProducesResponseType(typeof(IncidentDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> ShareIncident([FromRoute] int id, [FromBody] IncidentShareCreateDto body, CancellationToken cancellationToken)
		{
			var outcome = await mShares.ShareAsync(CompanyId, UserId, id, body, Request.Headers.Origin.FirstOrDefault(), cancellationToken);
			switch (outcome)
			{
				case IncidentShareOutcome.Done:
					var result = await mIncidents.GetAsync(CompanyId, UserId, id, cancellationToken);
					return Created($"/api/fleet/incidents/{id}", result.Value);
				case IncidentShareOutcome.IncidentNotFound:
					return Failure(IncidentOutcome.IncidentNotFound);
				case IncidentShareOutcome.DepartmentWithoutEmail:
					return Field(nameof(IncidentShareOutcome.DepartmentWithoutEmail), "DepartmentIds", "A chosen department has no email address.");
				default:
					return Fail(StatusCodes.Status503ServiceUnavailable, nameof(IncidentShareOutcome.EmailNotAvailable), "Email is not available right now.");
			}
		}

		private ObjectResult Field(string code, string field, string text) =>
			FailFields(StatusCodes.Status400BadRequest, code, text, new Dictionary<string, string[]> { [field] = [text] });

		private ObjectResult Failure(IncidentOutcome outcome) => outcome switch
		{
			IncidentOutcome.IncidentNotFound => Fail(StatusCodes.Status404NotFound, nameof(IncidentOutcome.IncidentNotFound), "There is no such incident."),
			IncidentOutcome.AssetNotFound => Field(nameof(IncidentOutcome.AssetNotFound), "AssetId", "That asset is not available."),
			IncidentOutcome.AssetLosesView => Field(nameof(IncidentOutcome.AssetLosesView), "AssetId", "Choose a vehicle or person of your level, or leave this as it is."),
			IncidentOutcome.DriverLosesView => Field(nameof(IncidentOutcome.DriverLosesView), "DriverUserId", "Choose a vehicle or person of your level, or leave this as it is."),
			IncidentOutcome.DriverNotMember => Field(nameof(IncidentOutcome.DriverNotMember), "DriverUserId", "Choose an active member of your company."),
			IncidentOutcome.DateInFuture => Field("ValidationFailed", "IncidentDate", "The date cannot be in the future."),
			IncidentOutcome.IncidentChanged => Fail(StatusCodes.Status409Conflict, nameof(IncidentOutcome.IncidentChanged), "Someone else changed this incident."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private ObjectResult Failure(IncidentFileOutcome outcome)
		{
			var code = outcome.ToString();
			return outcome switch
			{
				IncidentFileOutcome.IncidentNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such incident."),
				IncidentFileOutcome.FileNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such file."),
				IncidentFileOutcome.FileMissing => Fail(StatusCodes.Status404NotFound, code, "File not available."),
				IncidentFileOutcome.FileRejected => Field(code, "File", "Use a JPG, PNG or WebP picture or a PDF of at most 10 MB, or an MP4, MOV, 3GP or WebM video of at most 100 MB."),
				IncidentFileOutcome.TooManyFiles => Fail(StatusCodes.Status409Conflict, code, $"An incident can have at most {IncidentLimits.Files} files."),
				IncidentFileOutcome.FileStorageUnavailable => Fail(StatusCodes.Status503ServiceUnavailable, code, "Files are not available right now."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
		}

		private readonly IIncidentsService mIncidents;
		private readonly IIncidentFilesService mFiles;
		private readonly IIncidentSharesService mShares;
	}
}
