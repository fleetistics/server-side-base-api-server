namespace db_model.Jobs
{
	public static class JobTaskType
	{
		public const short Prep = 1;
		public const short Service = 2;
		public const short Inspection = 3;
		public const short FollowUp = 4;
		public const short Admin = 5;
	}

	public static class JobTaskPriority
	{
		public const short Low = 1;
		public const short Medium = 2;
		public const short High = 3;
	}

	public static class JobTaskStatus
	{
		public const short Open = 1;
		public const short InProgress = 2;
		public const short Done = 3;
	}

	/// <summary>A small step of a job, with a person and a due date.</summary>
	public class JobTask
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>Per company from 401; never used twice.</summary>
		public int Number { get; set; }
		public int JobId { get; set; }
		public string Title { get; set; } = default!;
		public short TypeId { get; set; }
		/// <summary>Empty: unassigned.</summary>
		public int? AssigneeUserId { get; set; }
		public DateOnly DueDate { get; set; }
		public short PriorityId { get; set; }
		public short StatusId { get; set; }
		/// <summary>Filled, with <see cref="DoneDate"/>, exactly while the task is done.</summary>
		public int? DoneByUserId { get; set; }
		public DateTime? DoneDate { get; set; }
		/// <summary>Hidden from every read. The row stays.</summary>
		public bool IsDeleted { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		/// <summary>Raised by every step, so that a step taken on an old view is refused.</summary>
		public int Version { get; set; }
	}
}
