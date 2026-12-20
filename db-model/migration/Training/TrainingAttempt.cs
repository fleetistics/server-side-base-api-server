namespace db_model.Training
{
	/// <summary>One person taking one course once (a retake is a new attempt). Scoped to a company: the same person in two companies has separate attempts.</summary>
	public class TrainingAttempt
	{
		public int Id { get; set; }

		public int CompanyId { get; set; }

		public int UserId { get; set; }

		/// <summary>The catalog course id (the catalog is code, so this is not a foreign key).</summary>
		public required string CourseId { get; set; }

		/// <summary>The course version when the attempt started.</summary>
		public int CourseVersion { get; set; }

		/// <summary><see cref="TrainingTrack"/>.</summary>
		public required string Track { get; set; }

		/// <summary>Client-made key: sending the same key again returns this attempt instead of starting another.</summary>
		public required string RequestId { get; set; }

		/// <summary>The number of questions of the course, fixed when the attempt starts.</summary>
		public int TotalQuestions { get; set; }

		public int CorrectCount { get; set; }

		/// <summary>The score once the attempt is finished, rounded half away from zero; null while open.</summary>
		public int? ScorePercent { get; set; }

		public bool Passed { get; set; }

		public DateTime StartedAt { get; set; }

		public DateTime LastActivityAt { get; set; }

		/// <summary>Null while the attempt is open.</summary>
		public DateTime? FinishedAt { get; set; }

		/// <summary>Version stamp (concurrency token). Set by the database; code never sets it.</summary>
		public DateTime LatestUpdate { get; set; }
	}
}
