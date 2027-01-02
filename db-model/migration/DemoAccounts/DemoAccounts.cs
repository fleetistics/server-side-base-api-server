namespace db_model.DemoAccounts
{
	public static class DemoLimits
	{
		public const int Industry = 40;
		public const int Organization = 120;
		public const int Place = 120;
		public const int Description = 2000;
		public const int ListEntry = 100;
		public const int SectorOther = 100;
		public const int ListEntries = 20;
		public const int ContactName = 200;
		public const int ContactEmail = 320;
		public const int Note = 500;
		public const int FleetMin = 1;
		public const int FleetMax = 30;
		public const int DaysMin = 1;
		public const int DaysMax = 90;
		public const int DaysDefault = 14;
	}

	public static class DemoState
	{
		public const short Creating = 1;
		public const short Ready = 2;
		public const short Ended = 3;
		public const short Failed = 4;
	}

	public static class DemoEventType
	{
		public const short Created = 1;
		public const short Ready = 2;
		public const short Failed = 3;
		public const short Invited = 4;
		public const short Ended = 5;
		public const short Extended = 6;
	}

	/// <summary>A company with sample data, prepared by the operator's staff for one prospect. The organization's name is the company's.</summary>
	public class DemoAccount
	{
		public int Id { get; set; }
		/// <summary>The demo company.</summary>
		public int CompanyId { get; set; }
		/// <summary>The staff company that made it.</summary>
		public int OwnerCompanyId { get; set; }
		/// <summary>Made by the staff page, so that a repeated request makes no second demo.</summary>
		public Guid RequestKey { get; set; }
		public short StateId { get; set; }
		public string Industry { get; set; } = default!;
		public string? Description { get; set; }
		public string? Place { get; set; }
		public int FleetSize { get; set; }
		public List<string> Customers { get; set; } = [];
		public List<string> Services { get; set; } = [];
		public string ContactName { get; set; } = default!;
		public string? ContactEmail { get; set; }
		/// <summary>The industry staff chose for the prospect (a code of <c>DemoSectors</c>); <see cref="Industry"/> stays the sample data profile.</summary>
		public string? Sector { get; set; }
		/// <summary>The short text of the industry "Other".</summary>
		public string? SectorOther { get; set; }
		/// <summary>The contact and company of Contacts the prospect was picked from.</summary>
		public int? ProspectContactId { get; set; }
		public int? ProspectCompanyId { get; set; }
		/// <summary>The demo ends when this day, in the staff company's time zone, is over.</summary>
		public DateOnly LastDay { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime? EndedDate { get; set; }
		/// <summary>Null when the day ended it.</summary>
		public int? EndedByUserId { get; set; }
		/// <summary>Raised by every change.</summary>
		public int Version { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A person whose access the end of the demo suspended.</summary>
	public class DemoAccountMember
	{
		public int Id { get; set; }
		public int DemoAccountId { get; set; }
		public int UserId { get; set; }
		public DateTime SuspendedDate { get; set; }
		public DateTime? RestoredDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public class DemoAccountEvent
	{
		public int Id { get; set; }
		public int DemoAccountId { get; set; }
		public short TypeId { get; set; }
		/// <summary>Null for the background worker.</summary>
		public int? UserId { get; set; }
		public DateTime Date { get; set; }
		public string? Note { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>The staff company's settings. Without a row a demo lasts <see cref="DemoLimits.DaysDefault"/> days.</summary>
	public class DemoAccountSettings
	{
		public int Id { get; set; }
		public int OwnerCompanyId { get; set; }
		public int Days { get; set; }
		public int Version { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
