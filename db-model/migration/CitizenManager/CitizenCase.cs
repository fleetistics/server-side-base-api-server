using NetTopologySuite.Geometries;

namespace db_model.CitizenManager
{
	public static class CitizenPriority
	{
		public const short Low = 1;
		public const short Medium = 2;
		public const short High = 3;
		public const short Urgent = 4;
	}

	public static class CitizenStatus
	{
		public const short New = 1;
		public const short Triaged = 2;
		public const short Assigned = 3;
		public const short InProgress = 4;
		public const short Resolved = 5;
		public const short Closed = 6;
	}

	public static class CitizenSource
	{
		/// <summary>The public form.</summary>
		public const short Web = 1;
		/// <summary>Entered by a user of the company.</summary>
		public const short Staff = 2;
	}

	public static class CitizenEventType
	{
		public const short Created = 1;
		public const short Status = 2;
		public const short Priority = 3;
		public const short Department = 4;
		public const short Note = 5;
		public const short File = 6;
		public const short Job = 7;
	}

	public static class CitizenLimits
	{
		public const int Code = 60;
		public const int Description = 4000;
		public const int Location = 300;
		public const int Name = 200;
		public const int Email = 254;
		public const int Phone = 40;
		public const int Note = 2000;
	}

	/// <summary>A problem a resident reported. Nothing is removed.</summary>
	public class CitizenCase
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>The year of the creation day in the company's time zone. With the number shown as CM-2026-0001.</summary>
		public short Year { get; set; }
		public int Number { get; set; }
		public string CategoryCode { get; set; } = default!;
		public string SubCode { get; set; } = default!;
		public string Description { get; set; } = default!;
		public string Location { get; set; } = default!;
		public Point? Point { get; set; }
		/// <summary>Without name, email and phone.</summary>
		public bool IsAnonymous { get; set; }
		public string? ReporterName { get; set; }
		public string? ReporterEmail { get; set; }
		public string? ReporterPhone { get; set; }
		/// <summary>See <see cref="CitizenPriority"/>.</summary>
		public short PriorityId { get; set; }
		/// <summary>See <see cref="CitizenStatus"/>.</summary>
		public short StatusId { get; set; }
		public string? DepartmentCode { get; set; }
		/// <summary>See <see cref="CitizenSource"/>.</summary>
		public short SourceId { get; set; }
		public int? JobId { get; set; }
		public int? CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		/// <summary>The version of the row.</summary>
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>One line of a case's history.</summary>
	public class CitizenCaseEvent
	{
		public int Id { get; set; }
		public int CaseId { get; set; }
		/// <summary>See <see cref="CitizenEventType"/>.</summary>
		public short TypeId { get; set; }
		/// <summary>The status or priority number, or the department code.</summary>
		public string? OldCode { get; set; }
		public string? NewCode { get; set; }
		/// <summary>The note, the file's name or the job's number.</summary>
		public string? Note { get; set; }
		public int? UserId { get; set; }
		public DateTime Date { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A photo, video or PDF of a case, in the store of the incident files.</summary>
	public class CitizenCaseFile
	{
		public int Id { get; set; }
		public int CaseId { get; set; }
		/// <summary>See <c>IncidentFileKind</c>.</summary>
		public short KindId { get; set; }
		public string FileName { get; set; } = default!;
		public string OriginalName { get; set; } = default!;
		public string ContentType { get; set; } = default!;
		public long SizeBytes { get; set; }
		/// <summary>Null for a file of the public form.</summary>
		public int? UploadedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
