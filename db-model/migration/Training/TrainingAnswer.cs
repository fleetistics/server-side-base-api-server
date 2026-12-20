namespace db_model.Training
{
	/// <summary>One answered question of an attempt. Final once saved: there is one row per (attempt, slide, question).</summary>
	public class TrainingAnswer
	{
		public int Id { get; set; }

		public int AttemptId { get; set; }

		public required string SlideId { get; set; }

		public required string QuestionId { get; set; }

		/// <summary>The option the person chose (0-based).</summary>
		public int ChoiceIndex { get; set; }

		/// <summary>Graded on the server when saved.</summary>
		public bool Correct { get; set; }

		public DateTime AnsweredAt { get; set; }
	}
}
