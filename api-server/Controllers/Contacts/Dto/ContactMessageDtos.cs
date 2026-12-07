using System.ComponentModel.DataAnnotations;

namespace api_server.Controllers.Contacts.Dto
{
	/// <summary>A message to a contact, sent by email.</summary>
	public class SendContactMessageDto
	{
		/// <summary>Optional; "Message from {sender}" when left empty.</summary>
		[MaxLength(200)] public string? Subject { get; set; }

		/// <summary>Plain text, required.</summary>
		[Required, MaxLength(5000)] public required string Body { get; set; }

		/// <summary>A UserMessageCategory id (work order, alert, general, maintenance, dispatch, safety). Optional.</summary>
		public short? CategoryId { get; set; }

		/// <summary>A UserMessagePriority id (1 Low, 2 Normal, 3 High); High is sent marked urgent. Optional.</summary>
		public short? PriorityId { get; set; }
	}

	/// <summary>What came of sending a message: the email is queued, the message is kept for Messaging and a Message activity is logged.</summary>
	public class ContactMessageResultDto
	{
		/// <summary>The Message activity made for the message.</summary>
		public required int ActivityId { get; set; }
	}
}
