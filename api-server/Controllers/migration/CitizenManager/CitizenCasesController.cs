using api_server.Controllers.Base;
using api_server.FleetManagement;
using api_server.Idempotency;
using db_model.CitizenManager;
using db_model.FleetManagement;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CitizenManager
{
	/// <summary>
	/// Citizen Manager: the problems residents report; any signed-in user, everything scoped to the token's company. Errors: 400 ValidationFailed with
	/// field errors, 404 CaseNotFound, 409 CaseChanged or CaseClosed.
	/// </summary>
	public class CitizenCasesController(ICitizenCaseService cases, ICitizenFilesService files) : AuthAPIController
	{
		private const string Base = "/api/citizen-manager";
		private const string Route = Base + "/cases";
		private const long MaxRequestBytes = IncidentLimits.VideoBytes + 1024 * 1024;

		[HttpGet(Base + "/lists")]
		[ProducesResponseType(typeof(CitizenListsDto), StatusCodes.Status200OK)]
		public IActionResult GetCitizenLists() =>
			Ok(new CitizenListsDto { Areas = CitizenLists.Areas, Categories = CitizenLists.Categories, Departments = CitizenLists.Departments });

		[HttpGet(Base + "/figures")]
		[ProducesResponseType(typeof(CitizenFiguresDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCitizenFigures(CancellationToken cancellationToken) => Ok(await cases.FiguresAsync(CompanyId, cancellationToken));

		[HttpGet(Route)]
		[ProducesResponseType(typeof(CitizenCasePageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetCitizenCases([FromQuery] CitizenCaseQuery query, CancellationToken cancellationToken)
		{
			var errors = Check(query);
			if (query.Page < 1) errors["Page"] = ["The first page is 1."];
			if (query.PageSize is < 1 or > 100) errors["PageSize"] = ["From 1 to 100."];
			return errors.Count > 0 ? Refused(errors) : Ok(await cases.ListAsync(CompanyId, query, cancellationToken));
		}

		[HttpGet(Route + "/export")]
		[ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "text/csv")]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> ExportCitizenCases([FromQuery] CitizenCaseFilter filter, CancellationToken cancellationToken)
		{
			var errors = Check(filter);
			return errors.Count > 0 ? Refused(errors) : File(await cases.ExportAsync(CompanyId, filter, cancellationToken), "text/csv; charset=utf-8", "citizen-cases.csv");
		}

		[HttpGet(Route + "/{id:int}")]
		[ProducesResponseType(typeof(CitizenCaseDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetCitizenCase([FromRoute] int id, CancellationToken cancellationToken) => Answer(await cases.GetAsync(CompanyId, id, cancellationToken));

		[HttpPost(Route)]
		[Idempotent]
		[ProducesResponseType(typeof(CitizenCaseDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateCitizenCase([FromBody] CitizenCaseCreateDto body, CancellationToken cancellationToken)
		{
			var result = await cases.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == CitizenOutcome.Done ? Created($"{Route}/{result.Case!.Id}", result.Case) : Answer(result);
		}

		[HttpPut(Route + "/{id:int}/status")]
		[ProducesResponseType(typeof(CitizenCaseDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SetCitizenCaseStatus([FromRoute] int id, [FromBody] CitizenStatusDto body, CancellationToken cancellationToken) =>
			Answer(await cases.SetStatusAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPut(Route + "/{id:int}/priority")]
		[ProducesResponseType(typeof(CitizenCaseDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SetCitizenCasePriority([FromRoute] int id, [FromBody] CitizenPriorityDto body, CancellationToken cancellationToken) =>
			Answer(await cases.SetPriorityAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPut(Route + "/{id:int}/department")]
		[ProducesResponseType(typeof(CitizenCaseDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SetCitizenCaseDepartment([FromRoute] int id, [FromBody] CitizenDepartmentDto body, CancellationToken cancellationToken) =>
			Answer(await cases.SetDepartmentAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/notes")]
		[Idempotent]
		[ProducesResponseType(typeof(CitizenCaseDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> AddCitizenCaseNote([FromRoute] int id, [FromBody] CitizenNoteDto body, CancellationToken cancellationToken) =>
			Answer(await cases.AddNoteAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/job")]
		[Idempotent]
		[ProducesResponseType(typeof(CitizenCaseDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> AssignCitizenCaseJob([FromRoute] int id, [FromBody] CitizenJobDto body, CancellationToken cancellationToken) =>
			Answer(await cases.AssignJobAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/files")]
		[Idempotent]
		[Consumes("application/octet-stream")]
		[RequestSizeLimit(MaxRequestBytes)]
		[ProducesResponseType(typeof(CitizenCaseFileDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> AddCitizenCaseFile([FromRoute] int id, [FromHeader(Name = "X-File-Name")] string? fileName, CancellationToken cancellationToken)
		{
			var name = fileName == null ? null : Uri.UnescapeDataString(fileName);
			var result = await files.AddAsync(CompanyId, UserId, id, Request.Body, Request.ContentLength, name, cancellationToken);
			return result.Outcome == IncidentFileOutcome.Done ? Created($"{Route}/{id}/files/{result.File!.Id}", result.File) : Failure(result.Outcome);
		}

		[HttpGet(Route + "/{id:int}/files/{fileId:int}")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "application/octet-stream")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetCitizenCaseFile([FromRoute] int id, [FromRoute] int fileId, CancellationToken cancellationToken)
		{
			var result = await files.OpenAsync(CompanyId, id, fileId, cancellationToken);
			if (result.Outcome != IncidentFileOutcome.Done) return Failure(result.Outcome);
			Response.Headers["X-Content-Type-Options"] = "nosniff";
			Response.Headers["Cache-Control"] = "private";
			Response.Headers.Append("Vary", "Authorization");
			var file = result.File!;
			// A PDF is always a download.
			return file.KindId == IncidentFileKind.Pdf ? File(result.Content!, file.ContentType, file.Name) : File(result.Content!, file.ContentType);
		}

		private static Dictionary<string, string[]> Check(CitizenCaseFilter filter)
		{
			var errors = new Dictionary<string, string[]>();
			if (filter.Status is < CitizenStatus.New or > CitizenStatus.Closed) errors["Status"] = ["There is no such status."];
			if (filter.Show is not (null or "open" or "urgent" or "resolved")) errors["Show"] = ["There is no such filter."];
			if (!string.IsNullOrEmpty(filter.Area) && CitizenLists.Areas.All(a => a.Code != filter.Area)) errors["Area"] = ["There is no such service area."];
			if (filter.Search?.Length > CitizenLimits.Name) errors["Search"] = [$"At most {CitizenLimits.Name} characters."];
			return errors;
		}

		private IActionResult Refused(IDictionary<string, string[]> errors) => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the entries.", errors);

		private IActionResult Answer(CitizenResult result) => result.Outcome switch
		{
			CitizenOutcome.Done => Ok(result.Case),
			CitizenOutcome.Invalid => Refused(result.Errors!),
			CitizenOutcome.CaseNotFound => Fail(StatusCodes.Status404NotFound, "CaseNotFound", "There is no such case."),
			CitizenOutcome.CaseChanged => Fail(StatusCodes.Status409Conflict, "CaseChanged", "Someone else changed this case."),
			_ => Fail(StatusCodes.Status409Conflict, "CaseClosed", "A resolved or closed case cannot be assigned as a job."),
		};

		private ObjectResult Failure(IncidentFileOutcome outcome)
		{
			const string rejected = "Use a JPG, PNG or WebP picture or a PDF of at most 10 MB, or an MP4, MOV, 3GP or WebM video of at most 100 MB.";
			var code = outcome.ToString();
			return outcome switch
			{
				IncidentFileOutcome.IncidentNotFound => Fail(StatusCodes.Status404NotFound, "CaseNotFound", "There is no such case."),
				IncidentFileOutcome.FileNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such file."),
				IncidentFileOutcome.FileMissing => Fail(StatusCodes.Status404NotFound, code, "File not available."),
				IncidentFileOutcome.FileRejected => FailFields(StatusCodes.Status400BadRequest, code, rejected, new Dictionary<string, string[]> { ["File"] = [rejected] }),
				IncidentFileOutcome.TooManyFiles => Fail(StatusCodes.Status409Conflict, code, $"A case can have at most {IncidentLimits.Files} files."),
				IncidentFileOutcome.FileStorageUnavailable => Fail(StatusCodes.Status503ServiceUnavailable, code, "Files are not available right now."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
		}
	}
}
