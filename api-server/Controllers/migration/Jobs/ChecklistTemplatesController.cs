using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace api_server.Jobs
{
	/// <summary>
	/// The company's checklist templates; any signed-in user. Errors: 400 <c>ValidationFailed</c> (errors.Name, errors.AppliesId, errors.Items); 404
	/// <c>ChecklistNotFound</c>.
	/// </summary>
	public class ChecklistTemplatesController(IRepository repository) : JobsAreaController
	{
		private const string Route = "/api/jobs/checklist-templates";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(List<ChecklistTemplateDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetChecklistTemplates(CancellationToken cancellationToken) => Ok(await AllAsync(cancellationToken));

		[HttpPost(Route)]
		[ProducesResponseType(typeof(List<ChecklistTemplateDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateChecklistTemplate([FromBody] ChecklistTemplateSaveDto body, CancellationToken cancellationToken)
		{
			var (name, items, errors) = Check(body);
			if (errors.Count > 0) return Refused(errors);
			repository.Create(new ChecklistTemplate { CompanyId = CompanyId, Name = name, AppliesId = body.AppliesId, Items = items, CreatedByUserId = UserId });
			await repository.SaveAsync(cancellationToken);
			return Ok(await AllAsync(cancellationToken));
		}

		[HttpPut(Route + "/{id:int}")]
		[ProducesResponseType(typeof(List<ChecklistTemplateDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> UpdateChecklistTemplate([FromRoute] int id, [FromBody] ChecklistTemplateSaveDto body, CancellationToken cancellationToken)
		{
			var (name, items, errors) = Check(body);
			if (errors.Count > 0) return Refused(errors);
			if (await FindAsync(id, cancellationToken) is not { } row) return NotThere();
			row.Name = name;
			row.AppliesId = body.AppliesId;
			row.Items = items;
			await repository.SaveAsync(cancellationToken);
			return Ok(await AllAsync(cancellationToken));
		}

		[HttpPost(Route + "/{id:int}/archive")]
		[ProducesResponseType(typeof(List<ChecklistTemplateDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> ArchiveChecklistTemplate([FromRoute] int id, CancellationToken cancellationToken)
		{
			if (await FindAsync(id, cancellationToken) is not { } row) return NotThere();
			row.IsArchived = true;
			await repository.SaveAsync(cancellationToken);
			return Ok(await AllAsync(cancellationToken));
		}

		private ObjectResult NotThere() => Fail(StatusCodes.Status404NotFound, "ChecklistNotFound", "That checklist does not exist.");

		private IActionResult Refused(Dictionary<string, string[]> errors) => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the highlighted fields.", errors);

		private static (string Name, List<string> Items, Dictionary<string, string[]> Errors) Check(ChecklistTemplateSaveDto body)
		{
			var errors = new Dictionary<string, string[]>();
			var name = (body.Name ?? "").Trim();
			if (name.Length is 0 or > ChecklistLimits.Name) errors[nameof(body.Name)] = [$"From 1 to {ChecklistLimits.Name} characters."];
			if (body.AppliesId is not (ChecklistApplies.Manual or ChecklistApplies.EveryVisit)) errors[nameof(body.AppliesId)] = ["Choose when it applies."];
			var items = (body.Items ?? []).Select(i => (i ?? "").Trim()).Where(i => i.Length > 0).ToList();
			if (items.Count is 0 or > ChecklistLimits.Items) errors[nameof(body.Items)] = [$"From 1 to {ChecklistLimits.Items} items."];
			else if (items.Any(i => i.Length > ChecklistLimits.Item)) errors[nameof(body.Items)] = [$"An item is at most {ChecklistLimits.Item} characters."];
			return (name, items, errors);
		}

		private Task<ChecklistTemplate?> FindAsync(int id, CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			return repository.GetQueryable<ChecklistTemplate>(t => t.Id == id && t.CompanyId == companyId && !t.IsArchived).AsTracking().SingleOrDefaultAsync(cancellationToken);
		}

		private async Task<List<ChecklistTemplateDto>> AllAsync(CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			var rows = await repository.GetQueryable<ChecklistTemplate>(t => t.CompanyId == companyId && !t.IsArchived).AsNoTracking()
				.OrderBy(t => t.Name).ThenBy(t => t.Id).ToListAsync(cancellationToken);
			return rows.Select(t => new ChecklistTemplateDto { Id = t.Id, Name = t.Name, AppliesId = t.AppliesId, Items = t.Items }).ToList();
		}
	}
}
