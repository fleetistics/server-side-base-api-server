namespace db_model.AiAssistance
{
	/// <summary>The user's thumbs on an answer. No row value (null) = not rated, or the rating was cleared.</summary>
	public class AiBartRating
	{
		public const short Up = 1;
		public const short Down = 2;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
