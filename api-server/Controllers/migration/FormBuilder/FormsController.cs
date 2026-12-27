using api_server.Controllers.Base;
using api_server.Idempotency;
using db_model.FormBuilder;
using Microsoft.AspNetCore.Mvc;

namespace api_server.FormBuilder
{
	/// <summary>
	/// Form Builder: the forms of the caller's company and their logos. Any member of the company may read and write; every query is scoped to the CompanyId of the
	/// token. Errors: 400 <c>ValidationFailed</c> (on the field, <c>Fields[3].Label</c>), <c>FileRejected</c>; 404 <c>FormNotFound</c>, <c>LogoNotFound</c>,
	/// <c>FileMissing</c>; 409 <c>FormChanged</c>, <c>FormNotPublished</c>, <c>FormAlreadyPublished</c>; 503 <c>FileStorageUnavailable</c>.
	/// </summary>
	public class FormsController : AuthAPIController
	{
		/// <summary>A little over the largest logo, so the service itself refuses one that is too large.</summary>
		private const long MaxLogoRequestBytes = FormLimits.LogoBytes + 1024 * 1024;

		public FormsController(IFormsService forms, IFormLogosService logos)
		{
			mForms = forms;
			mLogos = logos;
		}

		/// <summary>One page of 25. Sort: name, category, fields, status, updated (default, newest first).</summary>
		[HttpGet("/api/forms")]
		[ProducesResponseType(typeof(FormPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetForms([FromQuery] short? statusId, [FromQuery] string? search, [FromQuery] string? sort, [FromQuery] bool descending,
			[FromQuery] int page = 1, CancellationToken cancellationToken = default)
		{
			var query = new FormQuery(statusId, search, sort, descending, Math.Clamp(page, 1, 100_000));
			return Ok(await mForms.ListAsync(CompanyId, query, cancellationToken));
		}

		[HttpGet("/api/forms/{id:int}")]
		[ProducesResponseType(typeof(FormDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetForm([FromRoute] int id, CancellationToken cancellationToken) =>
			Answer(await mForms.GetAsync(CompanyId, id, cancellationToken));

		/// <summary>Creates a form, as a draft or published. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/forms")]
		[Idempotent]
		[ProducesResponseType(typeof(FormDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateForm([FromBody] FormCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mForms.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == FormOutcome.Done ? Created($"/api/forms/{result.Value!.Id}", result.Value) : Answer(result);
		}

		/// <summary>Saves the whole content as the draft, or publishes it.</summary>
		[HttpPut("/api/forms/{id:int}")]
		[ProducesResponseType(typeof(FormDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateForm([FromRoute] int id, [FromBody] FormUpdateDto body, CancellationToken cancellationToken) =>
			Answer(await mForms.UpdateAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost("/api/forms/{id:int}/status")]
		[ProducesResponseType(typeof(FormDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SetFormStatus([FromRoute] int id, [FromBody] FormStatusDto body, CancellationToken cancellationToken) =>
			Answer(await mForms.SetStatusAsync(CompanyId, UserId, id, body, cancellationToken));

		/// <summary>Publishes the stored draft of a form that was never published.</summary>
		[HttpPost("/api/forms/{id:int}/publish")]
		[ProducesResponseType(typeof(FormDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PublishForm([FromRoute] int id, [FromBody] FormVersionDto body, CancellationToken cancellationToken) =>
			Answer(await mForms.PublishAsync(CompanyId, UserId, id, body.Version!, cancellationToken));

		/// <summary>Copies the current content into a new draft. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/forms/{id:int}/duplicate")]
		[Idempotent]
		[ProducesResponseType(typeof(FormDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> DuplicateForm([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mForms.DuplicateAsync(CompanyId, UserId, id, cancellationToken);
			return result.Outcome == FormOutcome.Done ? Created($"/api/forms/{result.Value!.Id}", result.Value) : Answer(result);
		}

		[HttpDelete("/api/forms/{id:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> DeleteForm([FromRoute] int id, [FromQuery] string? version, CancellationToken cancellationToken)
		{
			if (string.IsNullOrWhiteSpace(version)) return Field("ValidationFailed", "Version", "Version is required and must be the Version of the form as loaded.");
			var result = await mForms.DeleteAsync(CompanyId, UserId, id, version, cancellationToken);
			return result.Outcome == FormOutcome.Done ? NoContent() : Answer(result);
		}

		/// <summary>Stores a logo. The request body is the file itself (application/octet-stream). Needs an Idempotency-Key.</summary>
		[HttpPost("/api/forms/logos")]
		[Idempotent]
		[Consumes("application/octet-stream")]
		[RequestSizeLimit(MaxLogoRequestBytes)]
		[ProducesResponseType(typeof(FormLogoDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> AddFormLogo(CancellationToken cancellationToken)
		{
			var result = await mLogos.AddAsync(CompanyId, UserId, Request.Body, Request.ContentLength, cancellationToken);
			return result.Outcome == FormLogoOutcome.Done ? Created($"/api/forms/logos/{result.Logo!.Id}", result.Logo) : Failure(result.Outcome);
		}

		[HttpGet("/api/forms/logos/{logoId:int}")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "application/octet-stream")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetFormLogo([FromRoute] int logoId, CancellationToken cancellationToken)
		{
			var result = await mLogos.OpenAsync(CompanyId, logoId, cancellationToken);
			if (result.Outcome != FormLogoOutcome.Done) return Failure(result.Outcome);
			Response.Headers["X-Content-Type-Options"] = "nosniff";
			Response.Headers["Cache-Control"] = "private";
			Response.Headers.Append("Vary", "Authorization");
			return File(result.Content!, result.Logo!.ContentType);
		}

		private IActionResult Answer(FormResult result) => result.Outcome switch
		{
			FormOutcome.Done => Ok(result.Value),
			FormOutcome.FormNotFound => Fail(StatusCodes.Status404NotFound, nameof(FormOutcome.FormNotFound), "There is no such form."),
			FormOutcome.FormChanged => Fail(StatusCodes.Status409Conflict, nameof(FormOutcome.FormChanged), "Someone else changed this form."),
			FormOutcome.FormNotPublished => Fail(StatusCodes.Status409Conflict, nameof(FormOutcome.FormNotPublished), "Publish the form first."),
			FormOutcome.FormAlreadyPublished => Fail(StatusCodes.Status409Conflict, nameof(FormOutcome.FormAlreadyPublished), "This form was published before."),
			FormOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", result.Errors!.Values.First()[0], result.Errors!),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};

		private ObjectResult Field(string code, string field, string text) =>
			FailFields(StatusCodes.Status400BadRequest, code, text, new Dictionary<string, string[]> { [field] = [text] });

		private ObjectResult Failure(FormLogoOutcome outcome)
		{
			var code = outcome.ToString();
			return outcome switch
			{
				FormLogoOutcome.LogoNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such logo."),
				FormLogoOutcome.FileMissing => Fail(StatusCodes.Status404NotFound, code, "File not available."),
				FormLogoOutcome.FileRejected => Field(code, "File", "Use a PNG, JPG or WebP picture of at most 2 MB."),
				FormLogoOutcome.FileStorageUnavailable => Fail(StatusCodes.Status503ServiceUnavailable, code, "Files are not available right now."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
		}

		private readonly IFormsService mForms;
		private readonly IFormLogosService mLogos;
	}
}
