using api_server.Controllers.Base;
using api_server.Controllers.Contacts.Dto;
using api_server.Controllers.Contacts.Services;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Controllers.Contacts
{
	/// <summary>
	/// The ways of adding contacts beside the single form: CSV import, quick add's duplicate check, and a contact with a first activity.
	/// Same company scope and access as adding one contact.
	/// </summary>
	public class ContactsIntakeController(IContactImportService import, IContactWithActivityService withActivity) : AuthAPIController
	{
		/// <summary>Adds the good rows of a CSV file and names the others. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/contacts/people/import")]
		[Idempotent]
		[RequestSizeLimit(2 * 1024 * 1024)]
		[ProducesResponseType(typeof(ContactImportResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> Import([FromBody] ContactImportDto request, CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			return Ok(await import.ImportPeopleAsync(companyId, UserId, request, cancellationToken));
		}

		/// <summary>The person the caller can see with this email or phone, if any. A POST, so that no email gets into a URL.</summary>
		[HttpPost("/api/contacts/people/find-duplicate")]
		[ProducesResponseType(typeof(ContactDuplicateDto), StatusCodes.Status200OK)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> FindDuplicate([FromBody] FindContactDuplicateDto request, CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			return Ok(await import.FindDuplicateAsync(companyId, UserId, request, cancellationToken));
		}

		/// <summary>Adds a contact person and schedules the first activity with them, both or neither. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/contacts/people/with-activity")]
		[Idempotent]
		[ProducesResponseType(typeof(ContactPersonDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> CreateWithActivity([FromBody] SaveContactWithActivityDto request, CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			var result = await withActivity.CreateAsync(companyId, UserId, request, cancellationToken);
			return result.Outcome == ContactOutcome.Done
				? Created($"/api/contacts/people/{result.Value!.Id}", result.Value)
				: Problem(title: "Invalid input", detail: result.Message, statusCode: StatusCodes.Status400BadRequest);
		}
	}
}
