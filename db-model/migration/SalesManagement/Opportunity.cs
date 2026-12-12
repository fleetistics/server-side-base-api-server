namespace db_model.SalesManagement
{
	/// <summary>A sales opportunity of the owner company against a Contacts company.</summary>
	public class Opportunity
	{
		public int Id { get; set; }
		public int OwnerCompanyId { get; set; }
		public int CompanyId { get; set; }
		public string Name { get; set; } = default!;
		public short StageId { get; set; }
		public decimal Amount { get; set; }
		public DateOnly CloseDate { get; set; }
		/// <summary>An active member of the owner company.</summary>
		public int OwnerUserId { get; set; }
		/// <summary>Set when the stage is Closed Won or Closed Lost; null otherwise.</summary>
		public DateTime? ClosedAt { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
