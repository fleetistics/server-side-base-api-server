namespace db_model.AiAssistance
{
	/// <summary>Which AI assistant an <see cref="AiRequest"/> belongs to. One log for every assistant; every query filters on it.</summary>
	public class AiAssistant
	{
		/// <summary>Ask Bart: the portal help chat (how / where do I ...). Free; sees no portal data.</summary>
		public const short Bart = 1;
		/// <summary>The AI Agent add-on: analyses the company's data, paid in credits.</summary>
		public const short Agent = 2;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
