namespace db_model.SignupReview
{
	/// <summary>The decision about a person who registered in the portal. No row means pending. Entries belong to no company.</summary>
	public class SignupReviewEntry
	{
		public int Id { get; set; }
		public int UserId { get; set; }
		/// <summary><see cref="SignupReviewStatus"/>.</summary>
		public short StatusId { get; set; }
		/// <summary>The user status a block replaced, set again by unblock.</summary>
		public short? PreviousUserStatusId { get; set; }
		public string? Reason { get; set; }
		public int? DecidedByUserId { get; set; }
		public DateTime? DecidedAt { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>One action on an entry. Append only.</summary>
	public class SignupReviewEvent
	{
		public int Id { get; set; }
		public int UserId { get; set; }
		/// <summary><see cref="SignupReviewEventKind"/>.</summary>
		public short KindId { get; set; }
		public string? Text { get; set; }
		public int ByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>An email domain whose signups are flagged; sub-domains count.</summary>
	public class SignupCompetitorDomain
	{
		public int Id { get; set; }
		/// <summary>Lower case.</summary>
		public string Domain { get; set; } = default!;
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>One row with Id 1, written by the migration that made the tables and never by code: entries are the registrations after it.</summary>
	public class SignupReviewStart
	{
		public const int RowId = 1;
		public int Id { get; set; }
		public int LastUserId { get; set; }
		public DateTime StartDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public static class SignupReviewStatus
	{
		public const short Pending = 0;
		public const short Approved = 1;
		public const short Blocked = 2;
	}

	public static class SignupReviewEventKind
	{
		public const short Approved = 1;
		public const short Blocked = 2;
		public const short Unblocked = 3;
		public const short Note = 4;
		public const short SessionsEnded = 5;
	}

	public static class SignupReviewLimits
	{
		public const int Reason = 500;
		public const int Note = 1000;
		public const int Domain = 253;
	}
}
