namespace db_model.SalesManagement
{
	/// <summary>The stage of an opportunity, with its probability (0..100).</summary>
	public class OpportunityStage
	{
		public const short Qualification = 1;
		public const short Proposal = 2;
		public const short Negotiation = 3;
		public const short ClosedWon = 4;
		public const short ClosedLost = 5;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public short Probability { get; set; }
		public bool IsClosed { get; set; }
		public bool IsWon { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
