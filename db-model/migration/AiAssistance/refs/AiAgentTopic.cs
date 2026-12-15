namespace db_model.AiAssistance
{
	/// <summary>The calculation a skill of the AI Agent runs (the numbers behind its answer). Some topics have no data in new-gen yet: their skills are shown as "Not available yet".</summary>
	public class AiAgentTopic
	{
		/// <summary>All the other topics, ranked by yearly value.</summary>
		public const short Savings = 1;
		/// <summary>Vehicles and fuel, from the device readings.</summary>
		public const short Fleet = 2;
		/// <summary>Team members, suspended users, join requests, last logins.</summary>
		public const short Employees = 3;
		/// <summary>No data in new-gen yet.</summary>
		public const short Inventory = 4;
		/// <summary>No data in new-gen yet (missions are not jobs).</summary>
		public const short Jobs = 5;
		/// <summary>No data in new-gen yet (the case module is not built).</summary>
		public const short Cases = 6;
		/// <summary>No data in new-gen yet.</summary>
		public const short Training = 7;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
