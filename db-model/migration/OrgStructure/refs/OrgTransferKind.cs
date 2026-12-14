namespace db_model.OrgStructure
{
	/// <summary>What an <see cref="OrgTransfer"/> row records. The Id is the constant, never renumbered.</summary>
	public class OrgTransferKind
	{
		/// <summary>The asset's branch, or the user's main unit, was moved for good.</summary>
		public const short Transfer = 1;
		/// <summary>An asset was lent to another branch until a date. The asset stays on its home branch; the row holds the borrowing branch until it is returned.</summary>
		public const short Loan = 2;
		public const short MinId = 1;
		public const short MaxId = 2;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
