namespace db_model.Training
{
	/// <summary>A course given to a fixed list of people of a company, to be passed by a date. The state of each person is calculated from the attempts, never stored.</summary>
	public class TrainingAssignment
	{
		public int Id { get; set; }

		public int CompanyId { get; set; }

		/// <summary>The catalog course id (the catalog is code, so this is not a foreign key).</summary>
		public required string CourseId { get; set; }

		/// <summary>The title when assigned: a course can leave the catalog.</summary>
		public required string CourseTitle { get; set; }

		/// <summary><see cref="TrainingAudience"/>.</summary>
		public short AudienceId { get; set; }

		public DateOnly DueDate { get; set; }

		public int CreatedByUserId { get; set; }

		public DateTime CreationDate { get; set; }

		public DateTime? CanceledDate { get; set; }

		/// <summary>Counts the changes: a change names the version it was made from.</summary>
		public int Version { get; set; }
	}

	public class TrainingAssignmentPerson
	{
		public int AssignmentId { get; set; }

		public int UserId { get; set; }

		public int CompanyId { get; set; }
	}

	/// <summary>A change of a due date or a cancellation: who and when.</summary>
	public class TrainingAssignmentChange
	{
		public int Id { get; set; }

		public int AssignmentId { get; set; }

		public int CompanyId { get; set; }

		/// <summary><see cref="TrainingAssignmentChangeKind"/>.</summary>
		public short KindId { get; set; }

		/// <summary>The due date before the change.</summary>
		public DateOnly FromDate { get; set; }

		/// <summary>The new due date; null for a cancellation.</summary>
		public DateOnly? ToDate { get; set; }

		public int UserId { get; set; }

		public DateTime Date { get; set; }
	}

	public static class TrainingAudience
	{
		public const short Everyone = 1;
		public const short NotPassed = 2;
		public const short Chosen = 3;
	}

	public static class TrainingAssignmentChangeKind
	{
		public const short DueDate = 1;
		public const short Canceled = 2;
	}

	public static class TrainingAssignmentLimits
	{
		public const int ChosenPeople = 500;
		public const int Title = 200;
		public const int YearsAhead = 5;
		/// <summary>A pass this many months before the assignment was made still counts.</summary>
		public const int PassValidMonths = 12;
	}
}
