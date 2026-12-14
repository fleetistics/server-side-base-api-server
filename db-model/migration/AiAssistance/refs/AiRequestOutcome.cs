namespace db_model.AiAssistance
{
	/// <summary>How an <see cref="AiRequest"/> was answered. Set once when the request ends; every value is final.</summary>
	public class AiRequestOutcome
	{
		/// <summary>The model's reply was valid and was used.</summary>
		public const short ModelAnswer = 1;
		/// <summary>Answered from a staff correction (Bart's "verified by support"); no model call.</summary>
		public const short Verified = 2;
		/// <summary>Answered by code on purpose, without a model call (Bart's small talk; an Agent question the user may not ask about).</summary>
		public const short BuiltIn = 3;
		/// <summary>The model was called but failed (not configured, unreachable, timed out, or a reply that did not pass validation twice); code answered instead. See <see cref="AiRequest.ErrorCode"/>.</summary>
		public const short Fallback = 4;
		/// <summary>No answer at all: the request failed before one could be made. See <see cref="AiRequest.ErrorCode"/>.</summary>
		public const short Failed = 5;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
