using api_server.AiCore;
using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.AiAgent
{
	/// <summary>
	/// The AI Agent: analyses the caller's company (vehicles and fuel, the team) and answers with a summary, key numbers, findings and actions. Any signed-in user of the
	/// company asks; editing skills and the settings is for the company's Administrator role (<c>Ai:AdminRoleName</c>): 403 <c>AdministratorOnly</c> otherwise. This is one of
	/// the deliberate exceptions to "no role checks in endpoints". Buying credits is not built: each month the company has <c>Ai:Agent:FreeCreditsPerMonth</c> free credits.
	/// Errors: 400 <c>InvalidQuestion</c>, <c>NotAvailable</c> (the topic has no data yet), <c>InvalidSkill</c>, <c>InvalidSetting</c>; 404 <c>NotFound</c>.
	/// </summary>
	public class AiAgentController : AuthAPIController
	{
		public AiAgentController(IAgentService agent, IAiAccessService access)
		{
			mAgent = agent;
			mAccess = access;
		}

		/// <summary>Everything the page needs: credits, skills, preset questions, recent questions, the fuel price.</summary>
		[HttpGet("/api/ai-agent/state")]
		[ProducesResponseType(typeof(AgentStateDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetState(CancellationToken cancellationToken) =>
			Ok(await mAgent.GetStateAsync(UserId, CompanyId, await mAccess.IsAdministratorAsync(UserId, CompanyId, cancellationToken), cancellationToken));

		/// <summary>Asks a question. Not enough credits is a normal answer with <c>Mode</c> = refused. The model may take up to <c>Ai:Agent:ModelTimeoutSeconds</c> per attempt.</summary>
		[HttpPost("/api/ai-agent/ask")]
		[ProducesResponseType(typeof(AgentResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> Ask([FromBody] AgentAskDto request, CancellationToken cancellationToken)
		{
			var result = await mAgent.AskAsync(UserId, CompanyId, request, cancellationToken);
			return result.Outcome == AgentOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
		}

		/// <summary>A finished question of the caller's company, to open it again from Recent questions (no credits).</summary>
		[HttpGet("/api/ai-agent/runs/{runId:long}")]
		[ProducesResponseType(typeof(AgentResultDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetRun(long runId, CancellationToken cancellationToken)
		{
			var result = await mAgent.GetRunAsync(UserId, CompanyId, runId, cancellationToken);
			return result.Outcome == AgentOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
		}

		/// <summary>Edits a built-in skill (triggers and skill.md) or a custom one (also name and topic) of the caller's company.</summary>
		[HttpPut("/api/ai-agent/skills/{key}")]
		[ProducesResponseType(typeof(AgentSkillDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> PutSkill(string key, [FromBody] AgentSkillPutDto request, CancellationToken cancellationToken) =>
			await AdministratorOnlyAsync(async () =>
			{
				var result = await mAgent.SaveSkillAsync(UserId, CompanyId, key, request, cancellationToken);
				return result.Outcome == AgentOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
			}, cancellationToken);

		/// <summary>Creates a custom skill: instructions and trigger words over the numbers of an existing topic.</summary>
		[HttpPost("/api/ai-agent/skills")]
		[ProducesResponseType(typeof(AgentSkillDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> PostSkill([FromBody] AgentSkillPutDto request, CancellationToken cancellationToken) =>
			await AdministratorOnlyAsync(async () =>
			{
				var result = await mAgent.CreateSkillAsync(CompanyId, request, cancellationToken);
				return result.Outcome == AgentOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
			}, cancellationToken);

		/// <summary>Deletes a custom skill, or resets an edited built-in skill to its original text. 204.</summary>
		[HttpDelete("/api/ai-agent/skills/{key}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		public async Task<IActionResult> DeleteSkill(string key, CancellationToken cancellationToken) =>
			await AdministratorOnlyAsync(async () =>
			{
				var outcome = await mAgent.DeleteSkillAsync(CompanyId, key, cancellationToken);
				return outcome == AgentOutcome.Done ? NoContent() : Failure(outcome);
			}, cancellationToken);

		/// <summary>The company's AI settings (the fuel price). 204.</summary>
		[HttpPut("/api/ai-agent/settings")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		public async Task<IActionResult> PutSettings([FromBody] AgentSettingsPutDto request, CancellationToken cancellationToken) =>
			await AdministratorOnlyAsync(async () =>
			{
				var outcome = await mAgent.SaveSettingsAsync(CompanyId, request, cancellationToken);
				return outcome == AgentOutcome.Done ? NoContent() : Failure(outcome);
			}, cancellationToken);

		private async Task<IActionResult> AdministratorOnlyAsync(Func<Task<IActionResult>> action, CancellationToken cancellationToken) =>
			await mAccess.IsAdministratorAsync(UserId, CompanyId, cancellationToken) ? await action()
				: Fail(StatusCodes.Status403Forbidden, "AdministratorOnly", "Only the company's Administrator can change the AI Agent's skills and settings.");

		private ObjectResult Failure(AgentOutcome outcome) => outcome switch
		{
			AgentOutcome.InvalidQuestion => FailFields(StatusCodes.Status400BadRequest, nameof(AgentOutcome.InvalidQuestion), "Type a question.", new Dictionary<string, string[]> { [nameof(AgentAskDto.Question)] = ["Type a question."] }),
			AgentOutcome.NotAvailable => Fail(StatusCodes.Status400BadRequest, nameof(AgentOutcome.NotAvailable), "There is no data for that skill in the portal yet."),
			AgentOutcome.InvalidSkill => FailFields(StatusCodes.Status400BadRequest, nameof(AgentOutcome.InvalidSkill), "Check the skill's name, text and topic.", new Dictionary<string, string[]> { [nameof(AgentSkillPutDto.SkillMd)] = ["Give the skill a name and instructions (at most 8,000 characters), for a topic that has data."] }),
			AgentOutcome.InvalidSetting => FailFields(StatusCodes.Status400BadRequest, nameof(AgentOutcome.InvalidSetting), "The fuel price must be above 0 and under 100 dollars per gallon.", new Dictionary<string, string[]> { [nameof(AgentSettingsPutDto.FuelPricePerGallon)] = ["Above 0 and under 100."] }),
			AgentOutcome.NotFound => Fail(StatusCodes.Status404NotFound, nameof(AgentOutcome.NotFound), "That does not exist."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private readonly IAgentService mAgent;
		private readonly IAiAccessService mAccess;
	}
}
