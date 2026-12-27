namespace api_server.Training
{
	/// <summary>States: 1 not started, 2 in progress, 3 overdue, 4 passed.</summary>
	public sealed class AssignmentSummaryDto
	{
		public int CoursesAssigned { get; set; }
		/// <summary>Passed of all counted, rounded down; null when nothing is counted.</summary>
		public int? CompletionRate { get; set; }
		public int Open { get; set; }
		public int PeopleOverdue { get; set; }
	}

	public sealed class AssignmentCourseRowDto
	{
		public required string CourseId { get; set; }
		public required string Title { get; set; }
		/// <summary>Null for a course that left the catalog.</summary>
		public string? Track { get; set; }
		public bool Available { get; set; }
		public int Assigned { get; set; }
		public int Passed { get; set; }
		public int? Rate { get; set; }
		public int Overdue { get; set; }
	}

	public sealed class AssignmentChangeDto
	{
		/// <summary>1 due date changed, 2 cancelled.</summary>
		public short KindId { get; set; }
		public DateOnly FromDate { get; set; }
		public DateOnly? ToDate { get; set; }
		public required string By { get; set; }
		public DateTime Date { get; set; }
	}

	public sealed class AssignmentDto
	{
		public int Id { get; set; }
		public DateOnly DueDate { get; set; }
		/// <summary>1 everyone, 2 people who had not passed, 3 chosen people.</summary>
		public short AudienceId { get; set; }
		public required string CreatedBy { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime? CanceledDate { get; set; }
		public int NotStarted { get; set; }
		public int InProgress { get; set; }
		public int Overdue { get; set; }
		public int Passed { get; set; }
		public required List<AssignmentChangeDto> Changes { get; set; }
		public int Version { get; set; }
	}

	public sealed class AssignmentCourseDto
	{
		public required string CourseId { get; set; }
		public required string Title { get; set; }
		public bool Available { get; set; }
		public required List<AssignmentDto> Assignments { get; set; }
	}

	public sealed class AssignmentPersonCourseDto
	{
		public required string CourseId { get; set; }
		public required string Title { get; set; }
		public short StateId { get; set; }
		public DateOnly DueDate { get; set; }
		public DateTime? PassedAt { get; set; }
		/// <summary>The best score of the attempts finished without passing since the assignment, when that is why it is in progress.</summary>
		public int? BestScore { get; set; }
	}

	public sealed class AssignmentPersonDto
	{
		public int UserId { get; set; }
		public required string Name { get; set; }
		public int Open { get; set; }
		public int Overdue { get; set; }
		public int Passed { get; set; }
		public required List<AssignmentPersonCourseDto> Courses { get; set; }
	}

	public sealed class AssignmentPeoplePageDto
	{
		public required List<AssignmentPersonDto> People { get; set; }
		public int Total { get; set; }
		public int All { get; set; }
	}

	public sealed class AssignmentCourseOptionDto
	{
		public required string CourseId { get; set; }
		public required string Title { get; set; }
		public required string Track { get; set; }
		public int Minutes { get; set; }
	}

	public sealed class AssignmentOptionsDto
	{
		public required List<AssignmentCourseOptionDto> Courses { get; set; }
		public DateOnly Today { get; set; }
		public required string TimeZone { get; set; }
	}

	public sealed class AssignmentMemberDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
	}

	public sealed class CreateAssignmentDto
	{
		public string? CourseId { get; set; }
		public short AudienceId { get; set; }
		/// <summary>Only for chosen people.</summary>
		public List<int>? UserIds { get; set; }
		public DateOnly? DueDate { get; set; }
	}

	public sealed class CreateAssignmentResultDto
	{
		public int Id { get; set; }
		public int Assigned { get; set; }
		/// <summary>People who already had the course open.</summary>
		public int Skipped { get; set; }
	}

	public sealed class ChangeAssignmentDueDateDto
	{
		public DateOnly? DueDate { get; set; }
		public int Version { get; set; }
	}

	public sealed class CancelAssignmentDto
	{
		public int Version { get; set; }
	}

	public sealed class MyAssignmentDto
	{
		public required string CourseId { get; set; }
		public required string Title { get; set; }
		public DateOnly DueDate { get; set; }
		public short StateId { get; set; }
		public int? BestScore { get; set; }
		/// <summary>False for a course of the admins track when the person is no training admin.</summary>
		public bool CanOpen { get; set; }
		public int? ActiveAttemptId { get; set; }
	}
}
