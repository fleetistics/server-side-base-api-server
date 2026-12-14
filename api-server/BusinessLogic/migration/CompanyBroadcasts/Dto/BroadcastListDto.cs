namespace api_server.CompanyBroadcasts
{
	/// <summary>The Communication page: who the next broadcast would reach, and the history.</summary>
	public class BroadcastListDto
	{
		/// <summary>The active colleagues a broadcast sent now by the caller would reach (the caller excluded); 0 for the public company.</summary>
		public required int RecipientCount { get; set; }
		/// <summary>The company's broadcasts, newest first, at most 100.</summary>
		public required List<BroadcastDto> Items { get; set; }
	}
}
