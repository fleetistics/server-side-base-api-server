using api_server.Controllers.Base;
using db_model.CompanySettings;
using exs.Database.Commons.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace api_server.CompanySettings
{
	/// <summary>
	/// The company's own wording of its emails to customers. Any member may read and write, as for the company settings. Errors: 400
	/// <c>ValidationFailed</c> (errors.Subject, errors.Text); 404 <c>TemplateNotFound</c>.
	/// </summary>
	public class EmailTemplatesController(IRepository repository) : AuthAPIController
	{
		private const string Route = "/api/companies/current/email-templates";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(List<EmailTemplateDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetEmailTemplates(CancellationToken cancellationToken) => Ok(await AllAsync(cancellationToken));

		[HttpPut(Route + "/{kindId:int}")]
		[ProducesResponseType(typeof(List<EmailTemplateDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> SaveEmailTemplate([FromRoute] int kindId, [FromBody] EmailTemplateSaveDto request, CancellationToken cancellationToken)
		{
			if (kindId is < 1 or > EmailTemplateKind.Max) return NotThere();
			var (subject, text, errors) = EmailTemplates.Check(request);
			if (errors.Count > 0) return FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the text.", errors);
			var row = await Row((short)kindId).SingleOrDefaultAsync(cancellationToken);
			if (row == null)
			{
				row = new CompanyEmailTemplate { CompanyId = CompanyId, KindId = (short)kindId, Subject = subject, Text = text };
				repository.Create(row);
			}
			row.Subject = subject;
			row.Text = text;
			row.UpdatedByUserId = UserId;
			await repository.SaveAsync(cancellationToken);
			return Ok(await AllAsync(cancellationToken));
		}

		/// <summary>Back to the standard text.</summary>
		[HttpDelete(Route + "/{kindId:int}")]
		[ProducesResponseType(typeof(List<EmailTemplateDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> ResetEmailTemplate([FromRoute] int kindId, CancellationToken cancellationToken)
		{
			if (kindId is < 1 or > EmailTemplateKind.Max) return NotThere();
			if (await Row((short)kindId).SingleOrDefaultAsync(cancellationToken) is { } row)
			{
				repository.Delete(row);
				await repository.SaveAsync(cancellationToken);
			}
			return Ok(await AllAsync(cancellationToken));
		}

		private ObjectResult NotThere() => Fail(StatusCodes.Status404NotFound, "TemplateNotFound", "That email does not exist.");

		private IQueryable<CompanyEmailTemplate> Row(short kindId)
		{
			var companyId = CompanyId;
			return repository.GetQueryable<CompanyEmailTemplate>(t => t.CompanyId == companyId && t.KindId == kindId).AsTracking();
		}

		private async Task<List<EmailTemplateDto>> AllAsync(CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			return EmailTemplates.All(await repository.GetQueryable<CompanyEmailTemplate>(t => t.CompanyId == companyId).AsNoTracking().ToListAsync(cancellationToken));
		}
	}
}
