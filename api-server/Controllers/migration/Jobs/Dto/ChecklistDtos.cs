namespace api_server.Jobs
{
	public class ChecklistTemplateDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = default!;
		/// <summary>1 manual, 2 on every visit.</summary>
		public short AppliesId { get; set; }
		public List<string> Items { get; set; } = [];
		public bool IsArchived { get; set; }
	}

	public class ChecklistTemplateSaveDto
	{
		public string? Name { get; set; }
		public short AppliesId { get; set; }
		public List<string>? Items { get; set; }
	}

	public class JobChecklistItemDto
	{
		public int Id { get; set; }
		public string Text { get; set; } = default!;
		public bool IsTicked { get; set; }
		public string? TickedBy { get; set; }
		/// <summary>Unix seconds.</summary>
		public long? TickedDate { get; set; }
	}

	public class JobChecklistDto
	{
		public int Id { get; set; }
		public int TemplateId { get; set; }
		public string Name { get; set; } = default!;
		public List<JobChecklistItemDto> Items { get; set; } = [];
	}

	public class JobChecklistsDto
	{
		/// <summary>True for a closed or cancelled job.</summary>
		public bool IsReadOnly { get; set; }
		public List<JobChecklistDto> Checklists { get; set; } = [];
		/// <summary>The manual templates this job does not have yet.</summary>
		public List<ChecklistTemplateDto> CanAdd { get; set; } = [];
	}

	public class JobChecklistAddDto
	{
		public int TemplateId { get; set; }
	}

	public class JobChecklistTickDto
	{
		public bool Ticked { get; set; }
	}
}
