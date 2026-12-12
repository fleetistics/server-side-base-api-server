using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.SalesManagement
{
	/// <summary>
	/// The sales pipeline of the caller's company. Any member may read and write; every query is scoped to the CompanyId of the token and to the Contacts visibility rule. A caller in the public company reads empty
	/// lists and every write answers 400 <c>NoCompany</c>.
	/// Errors: 400 <c>ValidationFailed</c> (keys as the body, <c>NewCompany.Field</c> for a new company), <c>NoCompany</c>; 404 <c>PipelineEntryNotFound</c>, <c>CompanyNotFound</c> (CompanyId),
	/// <c>UserNotFound</c> (NewCompany.OwnerUserId); 409 <c>AlreadyInPipeline</c> (CompanyId), <c>PipelineEntryChanged</c>.
	/// </summary>
	public class PipelineController : AuthAPIController
	{
		public PipelineController(IPipelineService pipeline)
		{
			mPipeline = pipeline;
		}

		/// <summary>One page of entries. <c>StageId</c> picks a board column; none = all (the table).</summary>
		[HttpGet("/api/sales/pipeline")]
		[ProducesResponseType(typeof(PipelineListDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetPipeline([FromQuery] PipelineListQuery query, CancellationToken cancellationToken)
		{
			return Ok(await mPipeline.ListAsync(CompanyId, UserId, query, cancellationToken));
		}

		/// <summary>The KPIs and the four stage totals, with the same search and owner filters as the list.</summary>
		[HttpGet("/api/sales/pipeline/summary")]
		[ProducesResponseType(typeof(PipelineSummaryDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetSummary([FromQuery] PipelineSummaryQuery query, CancellationToken cancellationToken)
		{
			return Ok(await mPipeline.SummaryAsync(CompanyId, UserId, query, cancellationToken));
		}

		/// <summary>One entry with its notes.</summary>
		[HttpGet("/api/sales/pipeline/{id:int}")]
		[ProducesResponseType(typeof(PipelineEntryDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetEntry([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mPipeline.GetAsync(CompanyId, UserId, id, cancellationToken);
			return result.Outcome == SalesOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>Adds an existing Contacts company or creates a new one with it (one transaction). Needs an <c>Idempotency-Key</c> header (a GUID). 201 with the entry.</summary>
		[Idempotent]
		[HttpPost("/api/sales/pipeline")]
		[ProducesResponseType(typeof(PipelineEntryDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateEntry([FromBody] PipelineEntryCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mPipeline.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == SalesOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result);
		}

		/// <summary>Edits stage, temperature, value and notes. The body carries the <c>Version</c> the client loaded (400 under key Version if missing).</summary>
		[HttpPut("/api/sales/pipeline/{id:int}")]
		[ProducesResponseType(typeof(PipelineEntryDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateEntry([FromRoute] int id, [FromBody] PipelineEntryPutDto body, CancellationToken cancellationToken)
		{
			var result = await mPipeline.UpdateAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == SalesOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>The board move: the stage only, no Version, the last move wins. The same stage again is a 200 no-op.</summary>
		[HttpPut("/api/sales/pipeline/{id:int}/stage")]
		[ProducesResponseType(typeof(PipelineStageMovedDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> MoveEntry([FromRoute] int id, [FromBody] PipelineStageMoveDto body, CancellationToken cancellationToken)
		{
			var result = await mPipeline.MoveAsync(CompanyId, UserId, id, body.StageId, cancellationToken);
			return result.Outcome == SalesOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>Removes the entry only; the company, its activities and its opportunities stay. A retry after a lost 204 answers 404.</summary>
		[HttpDelete("/api/sales/pipeline/{id:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> DeleteEntry([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mPipeline.DeleteAsync(CompanyId, UserId, id, cancellationToken);
			return result.Outcome == SalesOutcome.Done ? NoContent() : Failure(result);
		}

		private ObjectResult Failure<T>(SalesResult<T> result) => result.Outcome switch
		{
			SalesOutcome.NoCompany => Fail(StatusCodes.Status400BadRequest, nameof(SalesOutcome.NoCompany), "You are not in a company."),
			SalesOutcome.PipelineEntryNotFound => Fail(StatusCodes.Status404NotFound, nameof(SalesOutcome.PipelineEntryNotFound), "There is no such pipeline entry."),
			SalesOutcome.CompanyNotFound => FailFields(StatusCodes.Status404NotFound, nameof(SalesOutcome.CompanyNotFound), "That company is not in your Contacts.",
				new Dictionary<string, string[]> { ["CompanyId"] = ["Choose a company from your Contacts."] }),
			SalesOutcome.UserNotFound => FailFields(StatusCodes.Status404NotFound, nameof(SalesOutcome.UserNotFound), "That owner is not a member of your company.",
				new Dictionary<string, string[]> { ["NewCompany.OwnerUserId"] = ["Choose an owner from your company."] }),
			SalesOutcome.AlreadyInPipeline => FailFields(StatusCodes.Status409Conflict, nameof(SalesOutcome.AlreadyInPipeline), "That company is already in the pipeline.",
				new Dictionary<string, string[]> { ["CompanyId"] = ["This company is already in your pipeline."] }),
			SalesOutcome.PipelineEntryChanged => Fail(StatusCodes.Status409Conflict, nameof(SalesOutcome.PipelineEntryChanged), "Someone else changed this entry. Reload it and try again."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};

		private readonly IPipelineService mPipeline;
	}
}
