using exs.Database.Commons.Interfaces;
using api_server.Notifications;
using api_server.Controllers.Base;
using api_server.Idempotency;
using db_model.FleetManagement;
using db_model.SupportCases;
using Microsoft.AspNetCore.Mvc;

namespace api_server.SupportCases
{
	/// <summary>
	/// The staff side of the support cases, across all companies. Every endpoint answers 403 <c>NotSiteOwner</c> to a company that is not the operator. Errors:
	/// 400 <c>ValidationFailed</c>, <c>FileRejected</c>; 404 <c>CaseNotFound</c>, <c>CompanyNotFound</c>, <c>FileNotFound</c>, <c>FileMissing</c>; 409
	/// <c>CaseClosed</c>, <c>CaseChanged</c> (with <c>changed</c> and <c>changedBy</c>), <c>TooManyFiles</c>; 503 <c>FileStorageUnavailable</c>.
	/// </summary>
	[TypeFilter(typeof(SiteOwnerOnlyFilter), Arguments = ["Only the operator can manage support cases."])]
	[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
	public class SupportCasesAdminController : AuthAPIController
	{
		private const long MaxFileRequestBytes = SupportCaseLimits.FileBytes + 1024 * 1024;

		public SupportCasesAdminController(ISupportCaseAdminService cases, ISupportCaseWriteService writes, ISupportCaseFilesService files)
		{
			mCases = cases;
			mWrites = writes;
			mFiles = files;
		}

		/// <summary>Twenty cases, the highest number first unless sorted by number, account, subject, category, priority, agent, age or status.</summary>
		[HttpGet("/api/support-cases-admin")]
		[ProducesResponseType(typeof(SupportCaseAdminPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSupportCasesAdmin([FromQuery] int? companyId, [FromQuery] string? search, [FromQuery] string? person, [FromQuery] string? role,
			[FromQuery] short? categoryId, [FromQuery] short? statusId, [FromQuery] short? priorityId, [FromQuery] string? needs, [FromQuery] string? sort,
			[FromQuery] bool descending, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await mCases.ListAsync(new SupportCaseAdminQuery(companyId, search, person, role, categoryId, statusId, priorityId, needs, sort, descending),
				Math.Clamp(page, 1, 1_000_000), cancellationToken));

		[HttpGet("/api/support-cases-admin/summary")]
		[ProducesResponseType(typeof(SupportCaseAdminSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSupportCasesAdminSummary(CancellationToken cancellationToken) => Ok(await mCases.SummaryAsync(cancellationToken));

		/// <summary>All cases of the same filters and sort as CSV, at most 20,000.</summary>
		[HttpGet("/api/support-cases-admin/export")]
		[ProducesResponseType(typeof(SupportCaseExportDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> ExportSupportCasesAdmin([FromQuery] int? companyId, [FromQuery] string? search, [FromQuery] string? person, [FromQuery] string? role,
			[FromQuery] short? categoryId, [FromQuery] short? statusId, [FromQuery] short? priorityId, [FromQuery] string? needs, [FromQuery] string? sort,
			[FromQuery] bool descending, CancellationToken cancellationToken)
		{
			Response.Headers.CacheControl = "private, no-store";
			return Ok(await mCases.ExportAsync(new SupportCaseAdminQuery(companyId, search, person, role, categoryId, statusId, priorityId, needs, sort, descending),
				cancellationToken));
		}

		/// <summary>At most twenty companies; for a new case the archived ones are left out.</summary>
		[HttpGet("/api/support-cases-admin/companies")]
		[ProducesResponseType(typeof(List<SupportCaseCompanyDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSupportCaseCompanies([FromQuery] string? search, [FromQuery] bool forNewCase, CancellationToken cancellationToken) =>
			Ok(await mCases.CompaniesAsync(search, forNewCase, cancellationToken));

		[HttpGet("/api/support-cases-admin/companies/{companyId:int}/contacts")]
		[ProducesResponseType(typeof(SupportCaseContactsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetSupportCaseContacts([FromRoute] int companyId, [FromQuery] string? search, CancellationToken cancellationToken)
		{
			var contacts = await mCases.ContactsAsync(companyId, search, cancellationToken);
			return contacts == null ? Fail(StatusCodes.Status404NotFound, "CompanyNotFound", "There is no such company.") : Ok(contacts);
		}

		[HttpGet("/api/support-cases-admin/staff")]
		[ProducesResponseType(typeof(List<SupportCaseStaffDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSupportCaseStaff(CancellationToken cancellationToken) => Ok(await mCases.StaffAsync(CompanyId, UserId, cancellationToken));

		[HttpGet("/api/support-cases-admin/{number:int}")]
		[ProducesResponseType(typeof(SupportCaseAdminDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetSupportCaseAdmin([FromRoute] int number, CancellationToken cancellationToken) => await CaseAsync(number, cancellationToken);

		/// <summary>A case for a customer, opened by the caller. The same RequestKey again gives the case already made.</summary>
		[HttpPost("/api/support-cases-admin")]
		[ProducesResponseType(typeof(SupportCaseAdminDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateSupportCaseAdmin([FromBody] SupportCaseAdminCreateDto body, CancellationToken cancellationToken)
		{
			if (!await mCases.CanOpenCaseForAsync(body.CompanyId, cancellationToken))
			{
				return Invalid(new Dictionary<string, string[]> { ["CompanyId"] = ["Select a company."] });
			}
			var result = await mWrites.CreateAsync(body.CompanyId, UserId, body, cancellationToken, PortalAddress.Of(HttpContext));
			return result.Outcome == SupportCaseOutcome.Done ? await CaseAsync(result.Number, cancellationToken) : Invalid(result.Errors!);
		}

		[HttpPut("/api/support-cases-admin/{number:int}")]
		[ProducesResponseType(typeof(SupportCaseAdminDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveSupportCaseAdmin([FromRoute] int number, [FromBody] SupportCaseSaveDto body, CancellationToken cancellationToken)
		{
			var result = await mCases.SaveAsync(CompanyId, UserId, number, body, cancellationToken);
			switch (result.Outcome)
			{
				case SupportCaseOutcome.Done: return await CaseAsync(number, cancellationToken);
				case SupportCaseOutcome.CaseNotFound: return NoCase();
				case SupportCaseOutcome.Invalid: return Invalid(result.Errors!);
				default:
					var changed = Fail(StatusCodes.Status409Conflict, nameof(SupportCaseOutcome.CaseChanged), "The case was changed in the meantime.");
					var problem = (ProblemDetails)changed.Value!;
					problem.Extensions["changed"] = result.Changed;
					problem.Extensions["changedBy"] = result.ChangedBy;
					return changed;
			}
		}

		[HttpPost("/api/support-cases-admin/{number:int}/messages")]
		[ProducesResponseType(typeof(SupportCaseMessageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> AddSupportCaseAdminMessage([FromRoute] int number, [FromBody] SupportCaseMessageCreateDto body, CancellationToken cancellationToken)
		{
			if (await mCases.CompanyOfAsync(number, cancellationToken) is not { } company) return NoCase();
			var result = await mWrites.AddMessageAsync(company, UserId, number, body, true, cancellationToken);
			return result.Outcome switch
			{
				SupportCaseOutcome.Done => Ok(result.Message),
				SupportCaseOutcome.CaseClosed => Fail(StatusCodes.Status409Conflict, nameof(SupportCaseOutcome.CaseClosed), "This case is closed. Reopen it first."),
				SupportCaseOutcome.CaseNotFound => NoCase(),
				_ => Invalid(result.Errors!),
			};
		}

		[HttpPost("/api/support-cases-admin/{number:int}/notes")]
		[Idempotent]
		[ProducesResponseType(typeof(SupportCaseAdminDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> AddSupportCaseNote([FromRoute] int number, [FromBody] SupportCaseNoteCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mCases.AddNoteAsync(UserId, number, body.Body, cancellationToken);
			return result.Outcome switch
			{
				SupportCaseOutcome.Done => Created($"/api/support-cases-admin/{number}", await mCases.ReadAsync(number, cancellationToken)),
				SupportCaseOutcome.CaseNotFound => NoCase(),
				_ => Invalid(result.Errors!),
			};
		}

		/// <summary>Adds one file, which the customer sees. The body is the file itself and X-File-Name is its percent-encoded name. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/support-cases-admin/{number:int}/files")]
		[Idempotent]
		[Consumes("application/octet-stream")]
		[RequestSizeLimit(MaxFileRequestBytes)]
		[ProducesResponseType(typeof(SupportCaseFileDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> AddSupportCaseAdminFile([FromRoute] int number, [FromHeader(Name = "X-File-Name")] string? fileName, CancellationToken cancellationToken)
		{
			if (await mCases.CompanyOfAsync(number, cancellationToken) is not { } company) return NoCase();
			var name = fileName == null ? null : Uri.UnescapeDataString(fileName);
			var result = await mFiles.AddAsync(company, UserId, number, Request.Body, Request.ContentLength, name, cancellationToken);
			return result.Outcome == SupportCaseFileOutcome.Done
				? Created($"/api/support-cases-admin/{number}/files/{result.File!.Id}", result.File)
				: Failure(result.Outcome);
		}

		[HttpGet("/api/support-cases-admin/{number:int}/files/{fileId:int}")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "application/octet-stream")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetSupportCaseAdminFile([FromRoute] int number, [FromRoute] int fileId, CancellationToken cancellationToken)
		{
			if (await mCases.CompanyOfAsync(number, cancellationToken) is not { } company) return NoCase();
			var result = await mFiles.OpenAsync(company, number, fileId, cancellationToken);
			if (result.Outcome != SupportCaseFileOutcome.Done) return Failure(result.Outcome);
			Response.Headers.XContentTypeOptions = "nosniff";
			Response.Headers.CacheControl = "private, no-store";
			var file = result.File!;
			// A PDF is always a download.
			return file.KindId == IncidentFileKind.Pdf ? File(result.Content!, file.ContentType, file.Name) : File(result.Content!, file.ContentType);
		}

		/// <summary>Turns the reminder of a case on or off and sets its text. 409 CaseClosed or ReminderChanged.</summary>
		[HttpPut("/api/support-cases-admin/{number:int}/reminder")]
		[ProducesResponseType(typeof(CaseReminderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveSupportCaseAdminReminder([FromRoute] int number, [FromBody] CaseReminderSaveDto body, [FromServices] IRepository repository,
			[FromServices] TimeProvider time, CancellationToken cancellationToken)
		{
			var result = await CaseReminderStore.SaveAsync(repository, null, UserId, number, body, PortalAddress.Of(HttpContext), time, cancellationToken);
			return result.Outcome switch
			{
				CaseReminderOutcome.Done => Ok(result.Reminder),
				CaseReminderOutcome.CaseNotFound => Fail(StatusCodes.Status404NotFound, nameof(CaseReminderOutcome.CaseNotFound), "There is no such case."),
				CaseReminderOutcome.CaseClosed => Fail(StatusCodes.Status409Conflict, nameof(CaseReminderOutcome.CaseClosed), "This case is closed. Reopen it first."),
				CaseReminderOutcome.ReminderChanged => Fail(StatusCodes.Status409Conflict, nameof(CaseReminderOutcome.ReminderChanged),
					"Somebody else changed this reminder. Load the case again, then make your changes."),
				_ => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", result.Errors!.Values.First()[0], result.Errors),
			};
		}

		private async Task<IActionResult> CaseAsync(int number, CancellationToken cancellationToken)
		{
			var item = await mCases.ReadAsync(number, cancellationToken);
			return item == null ? NoCase() : Ok(item);
		}

		private ObjectResult NoCase() => Fail(StatusCodes.Status404NotFound, nameof(SupportCaseOutcome.CaseNotFound), "There is no such case.");

		private ObjectResult Invalid(IDictionary<string, string[]> errors) =>
			FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", errors.Values.First()[0], errors);

		private ObjectResult Failure(SupportCaseFileOutcome outcome)
		{
			var code = outcome.ToString();
			return outcome switch
			{
				SupportCaseFileOutcome.CaseNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such case."),
				SupportCaseFileOutcome.CaseClosed => Fail(StatusCodes.Status409Conflict, code, "This case is closed. Reopen it first."),
				SupportCaseFileOutcome.FileNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such file."),
				SupportCaseFileOutcome.FileMissing => Fail(StatusCodes.Status404NotFound, code, "File not available."),
				SupportCaseFileOutcome.FileRejected => FailFields(StatusCodes.Status400BadRequest, code, RejectedText,
					new Dictionary<string, string[]> { ["File"] = [RejectedText] }),
				SupportCaseFileOutcome.TooManyFiles => Fail(StatusCodes.Status409Conflict, code, $"A case can have at most {SupportCaseLimits.Files} files."),
				SupportCaseFileOutcome.FileStorageUnavailable => Fail(StatusCodes.Status503ServiceUnavailable, code, "Files are not available right now."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
		}

		private const string RejectedText = "Use a JPG, PNG or WebP picture or a PDF of at most 10 MB.";

		private readonly ISupportCaseAdminService mCases;
		private readonly ISupportCaseWriteService mWrites;
		private readonly ISupportCaseFilesService mFiles;
	}
}
