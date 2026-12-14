using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.SalesManagement
{
	/// <summary>
	/// The sales opportunities of the caller's company. Any member may read and write; every query is scoped to the CompanyId of the token and to the Contacts visibility rule. A caller in the public company reads
	/// empty lists and every write answers 400 <c>NoCompany</c>.
	/// Errors: 400 <c>ValidationFailed</c>, <c>NoCompany</c>, <c>ProductNotFound</c> (ProductIds); 404 <c>OpportunityNotFound</c>, <c>CompanyNotFound</c> (CompanyId), <c>UserNotFound</c> (OwnerUserId);
	/// 409 <c>OpportunityChanged</c>, <c>OpportunityNotDeletable</c>.
	/// </summary>
	public class OpportunitiesController : AuthAPIController
	{
		public OpportunitiesController(IOpportunitiesService opportunities)
		{
			mOpportunities = opportunities;
		}

		/// <summary>One page of opportunities for a tab (open, won, lost, all), with their products.</summary>
		[HttpGet("/api/sales/opportunities")]
		[ProducesResponseType(typeof(OpportunityListDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetOpportunities([FromQuery] OpportunityListQuery query, CancellationToken cancellationToken)
		{
			return Ok(await mOpportunities.ListAsync(CompanyId, UserId, query, cancellationToken));
		}

		/// <summary>The KPIs and tab counts over all of the caller's opportunities. <c>WinRate</c> is null until one is closed.</summary>
		[HttpGet("/api/sales/opportunities/summary")]
		[ProducesResponseType(typeof(OpportunitySummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSummary(CancellationToken cancellationToken)
		{
			return Ok(await mOpportunities.SummaryAsync(CompanyId, UserId, cancellationToken));
		}

		/// <summary>Adds an opportunity with its products. Needs an <c>Idempotency-Key</c> header (a GUID). 201 with the opportunity.</summary>
		[Idempotent]
		[HttpPost("/api/sales/opportunities")]
		[ProducesResponseType(typeof(OpportunityDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> CreateOpportunity([FromBody] OpportunityCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mOpportunities.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == SalesOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result);
		}

		/// <summary>Replaces the opportunity and its products. The body carries the <c>Version</c> the client loaded (400 under key Version if missing).</summary>
		[HttpPut("/api/sales/opportunities/{id:int}")]
		[ProducesResponseType(typeof(OpportunityDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateOpportunity([FromRoute] int id, [FromBody] OpportunityPutDto body, CancellationToken cancellationToken)
		{
			var result = await mOpportunities.UpdateAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == SalesOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>The stage select in the table row: no Version, the last change wins. ClosedAt is set on the first closed stage and cleared when reopened.</summary>
		[HttpPut("/api/sales/opportunities/{id:int}/stage")]
		[ProducesResponseType(typeof(OpportunityStageChangedDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> ChangeStage([FromRoute] int id, [FromBody] OpportunityStageChangeDto body, CancellationToken cancellationToken)
		{
			var result = await mOpportunities.ChangeStageAsync(CompanyId, UserId, id, body.StageId, cancellationToken);
			return result.Outcome == SalesOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>Deletes the opportunity and its product links, only while its stage is Qualification (else 409 <c>OpportunityNotDeletable</c>).</summary>
		[HttpDelete("/api/sales/opportunities/{id:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> DeleteOpportunity([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mOpportunities.DeleteAsync(CompanyId, UserId, id, cancellationToken);
			return result.Outcome == SalesOutcome.Done ? NoContent() : Failure(result);
		}

		private ObjectResult Failure<T>(SalesResult<T> result) => result.Outcome switch
		{
			SalesOutcome.NoCompany => Fail(StatusCodes.Status400BadRequest, nameof(SalesOutcome.NoCompany), "You are not in a company."),
			SalesOutcome.OpportunityNotFound => Fail(StatusCodes.Status404NotFound, nameof(SalesOutcome.OpportunityNotFound), "There is no such opportunity."),
			SalesOutcome.CompanyNotFound => FailFields(StatusCodes.Status404NotFound, nameof(SalesOutcome.CompanyNotFound), "That company is not in your Contacts.",
				new Dictionary<string, string[]> { ["CompanyId"] = ["Choose a company from your Contacts."] }),
			SalesOutcome.UserNotFound => FailFields(StatusCodes.Status404NotFound, nameof(SalesOutcome.UserNotFound), "That owner is not a member of your company.",
				new Dictionary<string, string[]> { ["OwnerUserId"] = ["Choose an owner from your company."] }),
			SalesOutcome.ProductNotFound => FailFields(StatusCodes.Status400BadRequest, nameof(SalesOutcome.ProductNotFound), "A product is not available.",
				new Dictionary<string, string[]> { ["ProductIds"] = ["Choose active products from your catalog."] }),
			SalesOutcome.OpportunityChanged => Fail(StatusCodes.Status409Conflict, nameof(SalesOutcome.OpportunityChanged), "Someone else changed this opportunity. Reload it and try again."),
			SalesOutcome.OpportunityNotDeletable => Fail(StatusCodes.Status409Conflict, nameof(SalesOutcome.OpportunityNotDeletable), "Only an opportunity still in Qualification can be deleted. Mark it as Closed Lost instead."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};

		private readonly IOpportunitiesService mOpportunities;
	}
}
