namespace api_server.CustomerNotices
{
	public class MyNotificationDto
	{
		public int Id { get; set; }
		public short SeverityId { get; set; }
		public required string Title { get; set; }
		public required string Body { get; set; }
		public DateTime CreationDate { get; set; }
		public bool IsRead { get; set; }
	}

	public class MyNotificationStatusDto
	{
		public int Unread { get; set; }
		/// <summary>Active windows not yet dismissed, oldest first.</summary>
		public required List<MyNotificationDto> Windows { get; set; }
	}

	public class MyNotificationPageDto
	{
		public required List<MyNotificationDto> Items { get; set; }
		public bool HasMore { get; set; }
	}

	public class MyNotificationPatchDto
	{
		public bool IsRead { get; set; }
	}

	public class MyNotificationReadAllDto
	{
		/// <summary>The newest Id on the screen.</summary>
		public int UpToId { get; set; }
	}
}
