using api_server.Controllers.Base;
using api_server.SupportCases;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CustomerNotices
{
	/// <summary>
	/// Notices of the operator to its customers. Every endpoint answers 403 <c>NotSiteOwner</c> to a company that is not the operator. Errors: 400
	/// <c>ValidationFailed</c>; 404 <c>NoticeNotFound</c>, <c>TemplateNotFound</c>; 409 <c>AudienceChanged</c> (with <c>companies</c>, <c>people</c>,
	/// <c>withEmail</c>), <c>NoticeEnded</c>, <c>TemplateNameTaken</c>, <c>TemplateChanged</c>; 503 <c>EmailNotAvailable</c>.
	/// </summary>
	[TypeFilter(typeof(SiteOwnerOnlyFilter), Arguments = ["Only the operator can manage customer notifications."])]
	[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
	public class CustomerNoticesController : AuthAPIController
	{
		public CustomerNoticesController(ICustomerNoticesService notices, ICustomerNoticeTemplatesService templates)
		{
			mNotices = notices;
			mTemplates = templates;
		}

		[HttpGet("/api/customer-notices/companies")]
		[ProducesResponseType(typeof(List<NoticeCompanyDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetNoticeCompanies([FromQuery] string? search, CancellationToken cancellationToken) =>
			Ok(await mNotices.CompaniesAsync(CompanyId, search, cancellationToken));

		[HttpGet("/api/customer-notices/roles")]
		[ProducesResponseType(typeof(List<NoticeRoleDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetNoticeRoles([FromQuery] int? companyId, CancellationToken cancellationToken) =>
			Ok(await mNotices.RolesAsync(CompanyId, companyId, cancellationToken));

		/// <summary>Who would get a notice now. Changes nothing.</summary>
		[HttpPost("/api/customer-notices/audience")]
		[ProducesResponseType(typeof(NoticeAudienceDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetNoticeAudience([FromBody] NoticeAudienceRequestDto body, CancellationToken cancellationToken) =>
			Ok(await mNotices.AudienceAsync(CompanyId, body, cancellationToken));

		/// <summary>Twenty notices, the newest first. Status: 1 active, 2 ended, 3 lifted.</summary>
		[HttpGet("/api/customer-notices")]
		[ProducesResponseType(typeof(CustomerNoticePageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCustomerNotices([FromQuery] string? search, [FromQuery] short? statusId, [FromQuery] bool window, [FromQuery] int page = 1,
			CancellationToken cancellationToken = default) =>
			Ok(await mNotices.ListAsync(new NoticeQuery(search, statusId, window), Math.Clamp(page, 1, 1_000_000), cancellationToken));

		[HttpGet("/api/customer-notices/summary")]
		[ProducesResponseType(typeof(CustomerNoticeSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCustomerNoticeSummary(CancellationToken cancellationToken) => Ok(await mNotices.SummaryAsync(cancellationToken));

		[HttpGet("/api/customer-notices/{id:int}")]
		[ProducesResponseType(typeof(CustomerNoticeDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetCustomerNotice([FromRoute] int id, CancellationToken cancellationToken) => await NoticeAsync(id, cancellationToken);

		[HttpGet("/api/customer-notices/{id:int}/recipients")]
		[ProducesResponseType(typeof(CustomerNoticeRecipientPageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetCustomerNoticeRecipients([FromRoute] int id, [FromQuery] string? search, [FromQuery] short? emailStatusId,
			[FromQuery] int page = 1, CancellationToken cancellationToken = default)
		{
			var people = await mNotices.RecipientsAsync(id, search, emailStatusId, Math.Clamp(page, 1, 1_000_000), cancellationToken);
			return people == null ? NoNotice() : Ok(people);
		}

		/// <summary>The same RequestKey again gives the notice already sent.</summary>
		[HttpPost("/api/customer-notices")]
		[ProducesResponseType(typeof(CustomerNoticeDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> SendCustomerNotice([FromBody] CustomerNoticeCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mNotices.SendAsync(CompanyId, UserId, body, Request.Headers.Origin.FirstOrDefault(), cancellationToken);
			switch (result.Outcome)
			{
				case NoticeOutcome.Done: return await NoticeAsync(result.Id, cancellationToken);
				case NoticeOutcome.Invalid: return Invalid(result.Errors!);
				case NoticeOutcome.EmailNotAvailable:
					return Fail(StatusCodes.Status503ServiceUnavailable, nameof(NoticeOutcome.EmailNotAvailable), "Email is not available right now. Nothing was sent.");
				default:
					var changed = Fail(StatusCodes.Status409Conflict, nameof(NoticeOutcome.AudienceChanged), "The audience changed in the meantime. Nothing was sent.");
					var problem = (ProblemDetails)changed.Value!;
					problem.Extensions["companies"] = result.Audience!.Companies;
					problem.Extensions["people"] = result.Audience.People;
					problem.Extensions["withEmail"] = result.Audience.WithEmail;
					return changed;
			}
		}

		/// <summary>Ends a notice early for everyone. A repeat changes nothing.</summary>
		[HttpPost("/api/customer-notices/{id:int}/lift")]
		[ProducesResponseType(typeof(CustomerNoticeDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> LiftCustomerNotice([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mNotices.LiftAsync(UserId, id, cancellationToken);
			return result.Outcome switch
			{
				NoticeOutcome.Done => await NoticeAsync(id, cancellationToken),
				NoticeOutcome.NoticeEnded => Fail(StatusCodes.Status409Conflict, nameof(NoticeOutcome.NoticeEnded), "This notice has already ended."),
				_ => NoNotice(),
			};
		}

		[HttpGet("/api/customer-notices/templates")]
		[ProducesResponseType(typeof(List<CustomerNoticeTemplateDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetNoticeTemplates(CancellationToken cancellationToken) => Ok(await mTemplates.ListAsync(cancellationToken));

		[HttpPost("/api/customer-notices/templates")]
		[ProducesResponseType(typeof(CustomerNoticeTemplateDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateNoticeTemplate([FromBody] CustomerNoticeTemplateSaveDto body, CancellationToken cancellationToken) =>
			Answer(await mTemplates.SaveAsync(UserId, null, body, cancellationToken));

		[HttpPut("/api/customer-notices/templates/{id:int}")]
		[ProducesResponseType(typeof(CustomerNoticeTemplateDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveNoticeTemplate([FromRoute] int id, [FromBody] CustomerNoticeTemplateSaveDto body, CancellationToken cancellationToken) =>
			Answer(await mTemplates.SaveAsync(UserId, id, body, cancellationToken));

		[HttpDelete("/api/customer-notices/templates/{id:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> DeleteNoticeTemplate([FromRoute] int id, CancellationToken cancellationToken) =>
			await mTemplates.DeleteAsync(id, cancellationToken) ? NoContent() : NoTemplate();

		private IActionResult Answer(NoticeTemplateResult result) => result.Outcome switch
		{
			NoticeTemplateOutcome.Done => Ok(result.Template),
			NoticeTemplateOutcome.Invalid => Invalid(result.Errors!),
			NoticeTemplateOutcome.TemplateNameTaken => Fail(StatusCodes.Status409Conflict, nameof(NoticeTemplateOutcome.TemplateNameTaken), "There is already a template with this name."),
			NoticeTemplateOutcome.TemplateChanged => Fail(StatusCodes.Status409Conflict, nameof(NoticeTemplateOutcome.TemplateChanged), "The template was changed in the meantime."),
			_ => NoTemplate(),
		};

		private async Task<IActionResult> NoticeAsync(int id, CancellationToken cancellationToken)
		{
			var item = await mNotices.ReadAsync(id, cancellationToken);
			return item == null ? NoNotice() : Ok(item);
		}

		private ObjectResult NoNotice() => Fail(StatusCodes.Status404NotFound, "NoticeNotFound", "There is no such notice.");

		private ObjectResult NoTemplate() => Fail(StatusCodes.Status404NotFound, nameof(NoticeTemplateOutcome.TemplateNotFound), "There is no such template.");

		private ObjectResult Invalid(IDictionary<string, string[]> errors) =>
			FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", errors.Values.First()[0], errors);

		private readonly ICustomerNoticesService mNotices;
		private readonly ICustomerNoticeTemplatesService mTemplates;
	}
}
