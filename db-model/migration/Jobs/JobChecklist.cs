namespace db_model.Jobs
{
	public static class ChecklistApplies
	{
		public const short Manual = 1;
		/// <summary>Added to each new customer job when it is created.</summary>
		public const short EveryVisit = 2;
	}

	public static class ChecklistLimits
	{
		public const int Name = 100;
		public const int Item = 200;
		public const int Items = 50;
	}

	/// <summary>A company's checklist. A job gets a copy, so editing or archiving this changes no job.</summary>
	public class ChecklistTemplate
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public string Name { get; set; } = default!;
		public short AppliesId { get; set; }
		public List<string> Items { get; set; } = [];
		public bool IsArchived { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public class JobChecklist
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public int JobId { get; set; }
		public int TemplateId { get; set; }
		public string Name { get; set; } = default!;
		public DateTime CreationDate { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
		public List<JobChecklistItem> Items { get; set; } = [];
	}

	public class JobChecklistItem
	{
		public int Id { get; set; }
		public int JobChecklistId { get; set; }
		public int Position { get; set; }
		public string Text { get; set; } = default!;
		public int? TickedByUserId { get; set; }
		public DateTime? TickedDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
