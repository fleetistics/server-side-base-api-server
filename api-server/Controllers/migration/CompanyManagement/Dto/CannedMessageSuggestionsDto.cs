namespace api_server.CompanyManagement
{
	/// <summary>The answer of "Add suggested messages".</summary>
	public class CannedMessageSuggestionsDto
	{
		/// <summary>How many of the six were added (0..6).</summary>
		public required int Added { get; set; }
		/// <summary>The company's full list after the call, in creation order.</summary>
		public required List<CannedMessageDto> Items { get; set; }
	}
}
