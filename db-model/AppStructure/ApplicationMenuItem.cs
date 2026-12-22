namespace db_model.AppStructure
{
	public class ApplicationMenuItem
	{
		public int Id { get; set; }
		public int MenuId { get; set; }
		public required string Title { get; set; }
		public string? Description { get; set; }
		public string? Icon { get; set; }
		public int? ParentId { get; set; }
		public bool? DividerBefore { get; set; }
		public bool? DividerAfter { get; set; }
		public short? StatusId { get; set; }
		public short? OrderBy { get; set; }
		public string? Path { get; set; }
		public int? ApplicationPageId { get; set; }

		/// <summary>On an item of a company's own menu copy: the item of the standard menu it was copied from. Null in the standard menu and for items the company added.</summary>
		public int? SourceItemId { get; set; }


        public DateTime LatestUpdate { get; set; }
	}
}
