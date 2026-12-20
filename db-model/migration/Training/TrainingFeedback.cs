namespace db_model.Training
{
	/// <summary>A report about a course slide: from a person (an error or a suggestion) or filed automatically when a slide's screen target is missing.</summary>
	public class TrainingFeedback
	{
		public int Id { get; set; }

		public int CompanyId { get; set; }

		public int UserId { get; set; }

		public required string CourseId { get; set; }

		public int CourseVersion { get; set; }

		public required string SlideId { get; set; }

		/// <summary><see cref="TrainingFeedbackKind"/>.</summary>
		public required string Kind { get; set; }

		public required string Message { get; set; }

		/// <summary><see cref="TrainingFeedbackStatus"/>.</summary>
		public string Status { get; set; } = TrainingFeedbackStatus.New;

		public string? AdminNote { get; set; }

		/// <summary>Client-made key: the same key from the same person returns the same report.</summary>
		public required string RequestId { get; set; }

		public DateTime CreatedAt { get; set; }

		public DateTime UpdatedAt { get; set; }

		/// <summary>The staff user who last changed the status or note. Null until changed, or when that user was deleted.</summary>
		public int? UpdatedByUserId { get; set; }

		/// <summary>Version stamp (concurrency token). Set by the database; code never sets it.</summary>
		public DateTime LatestUpdate { get; set; }
	}
}
