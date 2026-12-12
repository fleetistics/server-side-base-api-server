using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CompanyManagement
{
	/// <summary>
	/// The KPI standards (targets) of the caller's company: one row per KPI of the fixed catalog. Any member of the company may read and write; every query is scoped to the CompanyId of the token.
	/// A caller in the public company reads an empty list and every write answers 400 <c>NoCompany</c>. Nothing reads the targets yet.
	/// Errors: 400 <c>ValidationFailed</c> (KpiKey, Unit, GoalId, NumberValue, TimeValue), 400 <c>NoCompany</c>, 404 <c>KpiStandardNotFound</c>,
	/// 409 <c>KpiAlreadyAdded</c> (errors.KpiKey), 409 <c>KpiStandardChanged</c>.
	/// </summary>
	public class KpiStandardsController : AuthAPIController
	{
		public KpiStandardsController(IKpiStandardsService kpiStandards)
		{
			mKpiStandards = kpiStandards;
		}

		/// <summary>The company's rows in Id order. A row whose key left the catalog is included (clients ignore it).</summary>
		[HttpGet("/api/company/kpi-standards")]
		[ProducesResponseType(typeof(List<KpiStandardDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetKpiStandards(CancellationToken cancellationToken)
		{
			return Ok(await mKpiStandards.ListAsync(CompanyId, cancellationToken));
		}

		/// <summary>Adds a KPI. A repeat answers 409 KpiAlreadyAdded.</summary>
		[HttpPost("/api/company/kpi-standards")]
		[ProducesResponseType(typeof(KpiStandardDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateKpiStandard([FromBody] KpiStandardCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mKpiStandards.CreateAsync(CompanyId, body, cancellationToken);
			return result.Outcome == CompanyManagementOutcome.Done ? Created($"/api/company/kpi-standards/{result.Value!.Id}", result.Value) : Failure(result.Outcome, result.Message, result.Field);
		}

		/// <summary>Changes the fields that are sent, judged against the row's KPI. 200 with the full row; an empty body changes nothing.</summary>
		[HttpPatch("/api/company/kpi-standards/{id:int}")]
		[ProducesResponseType(typeof(KpiStandardDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PatchKpiStandard([FromRoute] int id, [FromBody] KpiStandardPatchDto body, CancellationToken cancellationToken)
		{
			var result = await mKpiStandards.PatchAsync(CompanyId, id, body, cancellationToken);
			return result.Outcome == CompanyManagementOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Message, result.Field);
		}

		/// <summary>Removes one KPI row (a row whose key left the catalog too). A repeated delete answers 404.</summary>
		[HttpDelete("/api/company/kpi-standards/{id:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> DeleteKpiStandard([FromRoute] int id, CancellationToken cancellationToken)
		{
			var outcome = await mKpiStandards.DeleteAsync(CompanyId, id, cancellationToken);
			return outcome == CompanyManagementOutcome.Done ? NoContent() : Failure(outcome, null, null);
		}

		/// <summary>Clear all: removes every KPI row of the company. An empty list is fine.</summary>
		[HttpDelete("/api/company/kpi-standards")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> ClearKpiStandards(CancellationToken cancellationToken)
		{
			var outcome = await mKpiStandards.ClearAsync(CompanyId, cancellationToken);
			return outcome == CompanyManagementOutcome.Done ? NoContent() : Failure(outcome, null, null);
		}

		private ObjectResult Failure(CompanyManagementOutcome outcome, string? message, string? field) => outcome switch
		{
			CompanyManagementOutcome.NoCompany => Fail(StatusCodes.Status400BadRequest, nameof(CompanyManagementOutcome.NoCompany), message ?? "You are not in a company."),
			CompanyManagementOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", message ?? "The request is not valid.",
				new Dictionary<string, string[]> { [field ?? "KpiKey"] = [message ?? "The request is not valid."] }),
			CompanyManagementOutcome.KpiStandardNotFound => Fail(StatusCodes.Status404NotFound, nameof(CompanyManagementOutcome.KpiStandardNotFound), message ?? "There is no such KPI standard."),
			CompanyManagementOutcome.KpiAlreadyAdded => FailFields(StatusCodes.Status409Conflict, nameof(CompanyManagementOutcome.KpiAlreadyAdded), message ?? "This KPI is already added.",
				new Dictionary<string, string[]> { ["KpiKey"] = [message ?? "This KPI is already added."] }),
			CompanyManagementOutcome.KpiStandardChanged => Fail(StatusCodes.Status409Conflict, nameof(CompanyManagementOutcome.KpiStandardChanged), message ?? "Someone else changed this KPI. Reload it and try again."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private readonly IKpiStandardsService mKpiStandards;
	}
}
