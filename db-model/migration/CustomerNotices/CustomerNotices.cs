namespace db_model.CustomerNotices
{
	/// <summary>What one person of one company gets in the bell or a window, from any source. Title and Body are the finished text for this person.</summary>
	public class UserNotification
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public int UserId { get; set; }
		public short KindId { get; set; }
		/// <summary>The row of the source, by KindId.</summary>
		public int SourceId { get; set; }
		public short SeverityId { get; set; }
		public required string Title { get; set; }
		public required string Body { get; set; }
		public DateTime CreationDate { get; set; }
		/// <summary>From then on it is gone from bell and window. Null: it stays.</summary>
		public DateTime? EndDate { get; set; }
		public bool InBell { get; set; }
		public bool InWindow { get; set; }
		public DateTime? ReadDate { get; set; }
		public DateTime? DismissedDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>What staff sent to customers. Never changed afterwards, except that it can be lifted.</summary>
	public class CustomerNotice
	{
		public int Id { get; set; }
		/// <summary>As written, with its merge fields.</summary>
		public required string Title { get; set; }
		public required string Body { get; set; }
		public short SeverityId { get; set; }
		public string? TemplateName { get; set; }
		public bool AllCompanies { get; set; }
		public int[] CompanyIds { get; set; } = [];
		/// <summary>Empty: all roles.</summary>
		public int[] RoleIds { get; set; } = [];
		public string[] RoleNames { get; set; } = [];
		public bool InBell { get; set; }
		public bool InWindow { get; set; }
		public bool ByEmail { get; set; }
		public DateTime? EndDate { get; set; }
		/// <summary>Address of the portal, for the links of the emails.</summary>
		public string? PortalUrl { get; set; }
		public int CompanyCount { get; set; }
		public int PeopleCount { get; set; }
		public int SentByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime? LiftedDate { get; set; }
		public int? LiftedByUserId { get; set; }
		public Guid RequestKey { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>One person a notice was sent to, fixed at that moment. The address is never kept here.</summary>
	public class CustomerNoticeRecipient
	{
		public int Id { get; set; }
		public int NoticeId { get; set; }
		public int CompanyId { get; set; }
		public int UserId { get; set; }
		public short EmailStatusId { get; set; }
		/// <summary>Reference of the email in the outbox.</summary>
		public string? EmailRef { get; set; }
		/// <summary>A plain reason, without any address.</summary>
		public string? Problem { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A template the staff saved. The built-in ones live in code.</summary>
	public class CustomerNoticeTemplate
	{
		public int Id { get; set; }
		public required string Name { get; set; }
		public short SeverityId { get; set; }
		public required string Title { get; set; }
		public required string Body { get; set; }
		public bool InBell { get; set; }
		public bool InWindow { get; set; }
		public bool ByEmail { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public int UpdatedByUserId { get; set; }
		public DateTime UpdatedDate { get; set; }
		/// <summary>Counts the changes; a change based on an older one is refused.</summary>
		public int Version { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
