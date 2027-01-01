namespace api_server.Jobs
{
	public class JobTaskDto
	{
		public required int Id { get; set; }
		public required int Number { get; set; }
		public required string Title { get; set; }
		/// <summary>1 Prep, 2 Service, 3 Inspection, 4 Follow-up, 5 Admin.</summary>
		public required short TypeId { get; set; }
		public int? AssigneeUserId { get; set; }
		public string? AssigneeName { get; set; }
		public required DateOnly DueDate { get; set; }
		/// <summary>Not done and due before the company's today.</summary>
		public required bool IsOverdue { get; set; }
		/// <summary>1 Low, 2 Medium, 3 High.</summary>
		public required short PriorityId { get; set; }
		/// <summary>1 Open, 2 In Progress, 3 Done.</summary>
		public required short StatusId { get; set; }
		public string? DoneByName { get; set; }
		public DateTime? DoneDate { get; set; }
		public required int Version { get; set; }
		public required int JobId { get; set; }
		public required int JobNumber { get; set; }
		public required string JobTitle { get; set; }
		public required string ContactName { get; set; }
		public string? CompanyName { get; set; }
	}

	public class JobTaskPageDto
	{
		public required List<JobTaskDto> Items { get; set; }
		public required int TotalMatching { get; set; }
		/// <summary>Every task of the company, whatever the filter and search.</summary>
		public required int All { get; set; }
		public required int Page { get; set; }
		public required int PageSize { get; set; }
	}

	public class JobTaskSummaryDto
	{
		public required int Open { get; set; }
		public required int InProgress { get; set; }
		public required int Done { get; set; }
		public required int Overdue { get; set; }
	}

	/// <summary>A job that can get a task.</summary>
	public class OpenJobDto
	{
		public required int Id { get; set; }
		public required int Number { get; set; }
		public required string Title { get; set; }
		public required string ContactName { get; set; }
		public string? CompanyName { get; set; }
		public required short StepId { get; set; }
	}

	public class OpenJobListDto
	{
		public required List<OpenJobDto> Items { get; set; }
		public required bool HasMore { get; set; }
	}

	public class AssetJobListDto
	{
		/// <summary>At most ten.</summary>
		public required List<OpenJobDto> Items { get; set; }
		public required int Total { get; set; }
	}

	public class SaveJobTaskDto
	{
		public int JobId { get; set; }
		public string? Title { get; set; }
		public short TypeId { get; set; }
		/// <summary>Empty: unassigned.</summary>
		public int? AssigneeUserId { get; set; }
		public DateOnly? DueDate { get; set; }
		public short PriorityId { get; set; }
	}

	public class UpdateJobTaskDto : SaveJobTaskDto
	{
		public int Version { get; set; }
	}

	public class JobTaskStatusDto
	{
		public short StatusId { get; set; }
		public int Version { get; set; }
	}

	public class JobTaskVersionDto
	{
		public int Version { get; set; }
	}
}
