using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CompanyManagement
{
	/// <summary>
	/// The links (name, URL, description, optional last valid day) of the caller's company. Any member of the company may read and write; every query is scoped to the CompanyId of the token.
	/// A caller in the public company reads an empty list and every write answers 400 <c>NoCompany</c>.
	/// Errors: 400 <c>ValidationFailed</c> (Name, Url, Description, ExpirationDate), 400 <c>NoCompany</c>, 404 <c>LinkNotFound</c>, 409 <c>LinkChanged</c>.
	/// </summary>
	public class LinksController : AuthAPIController
	{
		public LinksController(ILinksService links)
		{
			mLinks = links;
		}

		/// <summary>The company's links, newest first. There is no "expired" flag: the client compares ExpirationDate with the company's today.</summary>
		[HttpGet("/api/company/links")]
		[ProducesResponseType(typeof(List<LinkDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetLinks(CancellationToken cancellationToken)
		{
			return Ok(await mLinks.ListAsync(CompanyId, cancellationToken));
		}

		/// <summary>Adds a link. A repeated request adds a second row.</summary>
		[HttpPost("/api/company/links")]
		[ProducesResponseType(typeof(LinkDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateLink([FromBody] LinkCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mLinks.CreateAsync(CompanyId, body, cancellationToken);
			return result.Outcome == CompanyManagementOutcome.Done ? Created($"/api/company/links/{result.Value!.Id}", result.Value) : Failure(result.Outcome, result.Message);
		}

		/// <summary>Changes the fields that are sent. 200 with the full row; an empty body changes nothing.</summary>
		[HttpPatch("/api/company/links/{id:int}")]
		[ProducesResponseType(typeof(LinkDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PatchLink([FromRoute] int id, [FromBody] LinkPatchDto body, CancellationToken cancellationToken)
		{
			var result = await mLinks.PatchAsync(CompanyId, id, body, cancellationToken);
			return result.Outcome == CompanyManagementOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Message);
		}

		/// <summary>Deletes a link. A repeated delete answers 404.</summary>
		[HttpDelete("/api/company/links/{id:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> DeleteLink([FromRoute] int id, CancellationToken cancellationToken)
		{
			var outcome = await mLinks.DeleteAsync(CompanyId, id, cancellationToken);
			return outcome == CompanyManagementOutcome.Done ? NoContent() : Failure(outcome, null);
		}

		private ObjectResult Failure(CompanyManagementOutcome outcome, string? message) => outcome switch
		{
			CompanyManagementOutcome.NoCompany => Fail(StatusCodes.Status400BadRequest, nameof(CompanyManagementOutcome.NoCompany), message ?? "You are not in a company."),
			CompanyManagementOutcome.LinkNotFound => Fail(StatusCodes.Status404NotFound, nameof(CompanyManagementOutcome.LinkNotFound), message ?? "There is no such link."),
			CompanyManagementOutcome.LinkChanged => Fail(StatusCodes.Status409Conflict, nameof(CompanyManagementOutcome.LinkChanged), message ?? "Someone else changed this link. Reload it and try again."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private readonly ILinksService mLinks;
	}
}
