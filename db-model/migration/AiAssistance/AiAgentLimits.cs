namespace db_model.AiAssistance
{
	/// <summary>Text limits of <see cref="AiAgentRun"/>, <see cref="AiAgentSkill"/> and <see cref="AiCompanySetting"/>, shared by the DTOs and the DB configuration.</summary>
	public static class AiAgentLimits
	{
		public const int Label = 80;
		public const int SkillKeys = 200;
		public const int Answer = 20000;
		public const int SkillKey = 60;
		public const int SkillName = 60;
		public const int SkillTriggers = 1000;
		public const int SkillMd = 8000;
	}
}
