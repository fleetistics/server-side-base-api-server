using System.ComponentModel.DataAnnotations;

namespace api_server.Messages
{
	public class MessageLookupItemDto
	{
		public required short Id { get; set; }
		public required string Name { get; set; }
	}

	/// <summary>The lists the Messaging page and the message forms pick from.</summary>
	public class UserMessageLookupsDto
	{
		/// <summary>1 work order, 2 alert, 3 general, 4 maintenance, 5 dispatch, 6 safety.</summary>
		public List<MessageLookupItemDto> Categories { get; set; } = new();
		/// <summary>1 Low, 2 Normal, 3 High Priority.</summary>
		public List<MessageLookupItemDto> Priorities { get; set; } = new();
	}

	/// <summary>One message as the caller sees it: a message they received, or one they sent.</summary>
	public class UserMessageRowDto
	{
		public required int Id { get; set; }
		public required int SenderUserId { get; set; }
		public required string SenderName { get; set; }
		public string? SenderEmail { get; set; }
		/// <summary>Who it went to: the group's name or the person's name, or "All employees" for a company-wide message (no person and no group; step 10).</summary>
		public string? ToName { get; set; }
		/// <summary>Null for a message sent without one (the text stands in for it).</summary>
		public string? Subject { get; set; }
		public required string Message { get; set; }
		/// <summary>A UserMessageCategory id; null when not set.</summary>
		public short? CategoryId { get; set; }
		/// <summary>A UserMessagePriority id; null when not set (the same as normal).</summary>
		public short? PriorityId { get; set; }
		public required DateTime Date { get; set; }
		/// <summary>The caller's own state: 1 Read, 2 Unread, 3 Archived.</summary>
		public required short StatusId { get; set; }
		public required bool IsStarred { get; set; }
		/// <summary>The caller sent it (it belongs under Sent); otherwise they received it.</summary>
		public required bool IsSent { get; set; }
	}

	/// <summary>A message to a person, a group or an email address (exactly one of the three).</summary>
	public class SendUserMessageDto
	{
		/// <summary>A colleague or a contact the caller can see.</summary>
		public int? ToUserId { get; set; }
		/// <summary>A user group of the caller's company: its active members each get the message.</summary>
		public int? ToUserGroupId { get; set; }
		/// <summary>The email address of a colleague or contact the caller can see. An address nobody has is refused.</summary>
		[MaxLength(320)] public string? ToEmail { get; set; }
		[MaxLength(200)] public string? Subject { get; set; }
		[Required, MaxLength(5000)] public required string Message { get; set; }
		/// <summary>A UserMessageCategory id.</summary>
		public short? CategoryId { get; set; }
		/// <summary>A UserMessagePriority id; High goes out marked urgent by email.</summary>
		public short? PriorityId { get; set; }
	}

	/// <summary>Changes only the caller's own state of a message: the fields that are sent.</summary>
	public class PatchUserMessageDto
	{
		public bool? IsStarred { get; set; }
		/// <summary>True marks an unread message read; false marks a read one unread. An archived message stays archived.</summary>
		public bool? IsRead { get; set; }
		/// <summary>True puts the message away (Archived); false brings it back (as read).</summary>
		public bool? IsArchived { get; set; }
	}

	/// <summary>Someone, or a group, a message can be sent to.</summary>
	public class MessageRecipientDto
	{
		/// <summary>"person" or "group".</summary>
		public required string Type { get; set; }
		public required int Id { get; set; }
		public required string Name { get; set; }
		public string? Email { get; set; }
		/// <summary>For a person: "Colleague" or "Contact". For a group: how many members it has.</summary>
		public string? Detail { get; set; }
	}
}
