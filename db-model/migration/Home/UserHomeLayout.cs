namespace db_model.Home
{
	/// <summary>How one person of a company arranged Home: the order of the sections and the collapsed ones. No row means the default.</summary>
	public class UserHomeLayout
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public int UserId { get; set; }
		public string[] SectionOrder { get; set; } = [];
		public string[] CollapsedSections { get; set; } = [];
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
