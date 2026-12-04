using System.ComponentModel.DataAnnotations;

namespace api_server.Messages
{
	/// <summary>
	/// Body for POST /api/mission/messages. Sender (UserId) and CompanyId are taken from the caller's token.
	/// ToUserId null means a broadcast to the whole company.
	/// </summary>
	public class SendMessageRequestData
	{
		public int? ToUserId { get; set; }

		[Required(AllowEmptyStrings = false)]
		public string Message { get; set; } = default!;
	}
}
