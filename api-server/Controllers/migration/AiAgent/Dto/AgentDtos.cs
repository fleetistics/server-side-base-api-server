using db_model.AiAssistance;
using System.ComponentModel.DataAnnotations;

namespace api_server.AiAgent
{
	public class AgentAskDto
	{
		/// <summary>The question. For a one-click question also give <see cref="TopicId"/>; the question text is then the preset one.</summary>
		[Required] [StringLength(2000)] public string Question { get; set; } = "";
		/// <summary>An AI Agent topic (<c>AiAgentTopic</c>): runs the built-in skill of that topic instead of routing the text. Null = route the typed question.</summary>
		public short? TopicId { get; set; }
	}

	public class AgentKpiDto { public required string Label { get; set; } public required string Value { get; set; } }
	public class AgentActionDto { public required string Text { get; set; } public string? Impact { get; set; } }
	public class AgentSavingsDto { public required decimal Monthly { get; set; } public required decimal OneTime { get; set; } public required string Label { get; set; } }

	public class AgentAnswerDto
	{
		public required string Summary { get; set; }
		public required List<AgentKpiDto> Kpis { get; set; }
		public required List<string> Findings { get; set; }
		public required List<AgentActionDto> Actions { get; set; }
		public AgentSavingsDto? Savings { get; set; }
	}

	public class AgentSkillRefDto { public required string Key { get; set; } public required string Name { get; set; } }
	public class AgentSourceDto { public required string Label { get; set; } public required int Count { get; set; } }

	public class AgentBalanceDto
	{
		public required int FreeCredits { get; set; }
		public required int Used { get; set; }
		public required int Left { get; set; }
		public required int PerQuestion { get; set; }
		public required int QuestionsLeft { get; set; }
		/// <summary>Unix timestamp (seconds, UTC) when the free credits refill.</summary>
		public required long ResetsOn { get; set; }
	}

	public class AgentResultDto
	{
		/// <summary>The run id (<c>ai_agent_run</c>); null when the question was refused.</summary>
		public long? RunId { get; set; }
		/// <summary><c>model</c> (the model wrote the words; charged), <c>fallback</c> (the calculated facts; free) or <c>refused</c> (not enough credits).</summary>
		public required string Mode { get; set; }
		public required string Label { get; set; }
		/// <summary>The question as asked; absent on a refusal and on answers saved before it was kept.</summary>
		public string? Question { get; set; }
		/// <summary>Credits charged for this answer.</summary>
		public required int Credits { get; set; }
		public AgentAnswerDto? Answer { get; set; }
		public required List<AgentSkillRefDto> Skills { get; set; }
		/// <summary>The "Data read" trace: what was read and how many records.</summary>
		public required List<AgentSourceDto> Sources { get; set; }
		public required List<string> Followups { get; set; }
		public AgentBalanceDto? Balance { get; set; }
		/// <summary>Unix timestamp (seconds, UTC).</summary>
		public required long CreationDate { get; set; }
	}

	public class AgentRunRowDto
	{
		public required long Id { get; set; }
		public required string Label { get; set; }
		public required string Mode { get; set; }
		public required int Credits { get; set; }
		public required List<string> Skills { get; set; }
		public required long CreationDate { get; set; }
	}

	public class AgentSkillDto
	{
		public required string Key { get; set; }
		public required string Name { get; set; }
		public required string Icon { get; set; }
		public required short TopicId { get; set; }
		public required string Topic { get; set; }
		public required List<string> Triggers { get; set; }
		public required List<string> Sources { get; set; }
		public required string SkillMd { get; set; }
		public required bool BuiltIn { get; set; }
		/// <summary>A built-in skill the company changed (Reset removes the change).</summary>
		public required bool Edited { get; set; }
		/// <summary>False: the topic has no data in the portal yet. The skill can be read but not used or edited.</summary>
		public required bool Available { get; set; }
	}

	public class AgentQueryDto
	{
		public required short TopicId { get; set; }
		public required string Label { get; set; }
		public required string Icon { get; set; }
		public required string Prompt { get; set; }
		public required bool Available { get; set; }
	}

	public class AgentStateDto
	{
		public required AgentBalanceDto Balance { get; set; }
		/// <summary>Questions answered this month (charged or free).</summary>
		public required int QuestionsThisMonth { get; set; }
		public required List<AgentSkillDto> Skills { get; set; }
		public required List<AgentQueryDto> Queries { get; set; }
		public required List<string> SavingsPrompts { get; set; }
		public required List<AgentRunRowDto> Recent { get; set; }
		/// <summary>US dollars per US gallon in use for the company.</summary>
		public required decimal FuelPricePerGallon { get; set; }
		public required decimal DefaultFuelPricePerGallon { get; set; }
		/// <summary>May edit skills and settings (the system Administrator role of this company).</summary>
		public required bool CanAdminister { get; set; }
		public required string NewSkillTemplate { get; set; }
		public required int MaxSkillMdLength { get; set; }
	}

	public class AgentSkillPutDto
	{
		[StringLength(AiAgentLimits.SkillName)] public string? Name { get; set; }
		/// <summary>Trigger words, comma separated.</summary>
		[StringLength(AiAgentLimits.SkillTriggers)] public string Triggers { get; set; } = "";
		[Required] [StringLength(AiAgentLimits.SkillMd)] public string SkillMd { get; set; } = "";
		/// <summary>Custom skills only: the topic whose numbers the skill uses.</summary>
		public short? TopicId { get; set; }
	}

	public class AgentSettingsPutDto
	{
		/// <summary>US dollars per US gallon, above 0 and under 100; null = the default.</summary>
		public decimal? FuelPricePerGallon { get; set; }
	}
}
