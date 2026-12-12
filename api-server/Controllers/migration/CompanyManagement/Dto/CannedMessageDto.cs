namespace api_server.CompanyManagement
{
	/// <summary>One canned message of the caller's company.</summary>
	public class CannedMessageDto
	{
		public required int Id { get; set; }
		public required string Title { get; set; }
		public required string Message { get; set; }
		/// <summary>Unix time, seconds.</summary>
		public required DateTime CreationDate { get; set; }
	}
}
