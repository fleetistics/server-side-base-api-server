namespace db_model.AiAssistance
{
	/// <summary>
	/// A company's own version of an AI Agent skill: an edited built-in skill (the row replaces the built-in text and triggers; deleting the row resets it) or a custom skill.
	/// A skill is instructions to the model and trigger words; it cannot add a calculation, so a custom skill names the <see cref="TopicId"/> whose numbers it uses.
	/// The built-in skills themselves live in code, versioned with the calculations they describe.
	/// </summary>
	public class AiAgentSkill
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>The built-in skill's id ("fleet-savings") or a custom skill's id ("custom-3"). Unique per company.</summary>
		public string SkillKey { get; set; } = default!;
		public string Name { get; set; } = default!;
		/// <summary><see cref="AiAgentTopic"/>.</summary>
		public short TopicId { get; set; }
		/// <summary>Lower case trigger words, comma separated.</summary>
		public string Triggers { get; set; } = default!;
		public string SkillMd { get; set; } = default!;
		/// <summary>False = an edit of a built-in skill; true = a skill the company made.</summary>
		public bool IsCustom { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
