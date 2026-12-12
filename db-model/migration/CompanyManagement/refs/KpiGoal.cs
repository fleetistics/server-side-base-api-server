namespace db_model.CompanyManagement
{
	/// <summary>The goal of a <see cref="KpiStandard"/>: which side of the target is good.</summary>
	public class KpiGoal
	{
		/// <summary>Higher is better.</summary>
		public const short AtLeast = 1;
		/// <summary>Lower is better.</summary>
		public const short AtMost = 2;
		/// <summary>Aim near the value.</summary>
		public const short Target = 3;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
