namespace api_server.CitizenManager
{
	public sealed class CitizenListsDto
	{
		public required IReadOnlyList<CitizenArea> Areas { get; init; }
		public required IReadOnlyList<CitizenCategory> Categories { get; init; }
		public required IReadOnlyList<CitizenDepartment> Departments { get; init; }
	}

	public class CitizenCaseFilter
	{
		public string? Search { get; set; }
		/// <summary>A service area code.</summary>
		public string? Area { get; set; }
		/// <summary>1 New to 6 Closed.</summary>
		public short? Status { get; set; }
		/// <summary>What a summary figure counts: open, urgent (open and urgent) or resolved (Resolved and later).</summary>
		public string? Show { get; set; }
	}

	public sealed class CitizenCaseQuery : CitizenCaseFilter
	{
		public int Page { get; set; } = 1;
		public int PageSize { get; set; } = 25;
	}

	/// <summary>A row never has the reporter's email or phone.</summary>
	public sealed class CitizenCaseRowDto
	{
		public int Id { get; set; }
		public string Number { get; set; } = default!;
		public string CategoryCode { get; set; } = default!;
		public string CategoryName { get; set; } = default!;
		public string SubName { get; set; } = default!;
		public string Location { get; set; } = default!;
		public bool IsAnonymous { get; set; }
		public string? ReporterName { get; set; }
		public short PriorityId { get; set; }
		public short StatusId { get; set; }
		public string? DepartmentName { get; set; }
		public DateTime CreationDate { get; set; }
	}

	public sealed class CitizenCasePageDto
	{
		public int Total { get; set; }
		public int Page { get; set; }
		public int PageSize { get; set; }
		public List<CitizenCaseRowDto> Items { get; set; } = [];
	}

	public sealed class CitizenAreaFigureDto
	{
		public string Code { get; set; } = default!;
		public string Name { get; set; } = default!;
		public int Open { get; set; }
	}

	/// <summary>Of the whole company, whatever the list's filters. Open is every status except Resolved and Closed.</summary>
	public sealed class CitizenFiguresDto
	{
		public int Open { get; set; }
		public int New { get; set; }
		public int UrgentOpen { get; set; }
		public int Resolved { get; set; }
		public int Total { get; set; }
		/// <summary>The areas with open cases, the most first.</summary>
		public List<CitizenAreaFigureDto> Areas { get; set; } = [];
	}

	public sealed class CitizenCaseFileDto
	{
		public int Id { get; set; }
		public short KindId { get; set; }
		public string Name { get; set; } = default!;
		public string ContentType { get; set; } = default!;
		public long SizeBytes { get; set; }
	}

	public sealed class CitizenCaseHistoryDto
	{
		/// <summary>1 created, 2 status, 3 priority, 4 department, 5 note, 6 file, 7 job.</summary>
		public short TypeId { get; set; }
		public string? OldName { get; set; }
		public string? NewName { get; set; }
		public string? Note { get; set; }
		public string? By { get; set; }
		public DateTime Date { get; set; }
	}

	public sealed class CitizenCaseDto
	{
		public int Id { get; set; }
		public string Number { get; set; } = default!;
		public string AreaName { get; set; } = default!;
		public string CategoryCode { get; set; } = default!;
		public string CategoryName { get; set; } = default!;
		public string SubName { get; set; } = default!;
		public string Description { get; set; } = default!;
		public string Location { get; set; } = default!;
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		public bool IsAnonymous { get; set; }
		public string? ReporterName { get; set; }
		public string? ReporterEmail { get; set; }
		public string? ReporterPhone { get; set; }
		public short PriorityId { get; set; }
		public short StatusId { get; set; }
		public string? DepartmentCode { get; set; }
		public string? SuggestedDepartmentCode { get; set; }
		/// <summary>1 Web, 2 Staff.</summary>
		public short SourceId { get; set; }
		public DateTime CreationDate { get; set; }
		public int? JobId { get; set; }
		public int? JobNumber { get; set; }
		public string? JobStepName { get; set; }
		public string Version { get; set; } = default!;
		public List<CitizenCaseFileDto> Files { get; set; } = [];
		/// <summary>Oldest first.</summary>
		public List<CitizenCaseHistoryDto> History { get; set; } = [];
	}

	public sealed class CitizenCaseCreateDto
	{
		public string? CategoryCode { get; set; }
		public string? SubCode { get; set; }
		public string? Description { get; set; }
		public string? Location { get; set; }
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		/// <summary>Medium when left out.</summary>
		public short? PriorityId { get; set; }
		public bool IsAnonymous { get; set; }
		public string? ReporterName { get; set; }
		public string? ReporterEmail { get; set; }
		public string? ReporterPhone { get; set; }
	}

	public sealed class CitizenStatusDto
	{
		public string? Version { get; set; }
		public short StatusId { get; set; }
	}

	public sealed class CitizenPriorityDto
	{
		public string? Version { get; set; }
		public short PriorityId { get; set; }
	}

	public sealed class CitizenDepartmentDto
	{
		public string? Version { get; set; }
		/// <summary>Null for no department.</summary>
		public string? DepartmentCode { get; set; }
	}

	public sealed class CitizenNoteDto
	{
		public string? Text { get; set; }
	}

	public sealed class CitizenJobDto
	{
		public string? Version { get; set; }
		public DateOnly? PlannedDate { get; set; }
		public TimeOnly? PlannedTime { get; set; }
		public int? AssigneeUserId { get; set; }
	}
}
