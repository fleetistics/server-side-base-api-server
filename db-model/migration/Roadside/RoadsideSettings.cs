namespace db_model.Roadside
{
	/// <summary>A company's roadside settings; a company without a row has the defaults of <see cref="RoadsideSettingsDefaults"/>.</summary>
	public class RoadsideSettings
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>Email the chosen people when an event is created.</summary>
		public bool NotifyOn { get; set; }
		/// <summary>Email the chosen people when an event is not acknowledged in time.</summary>
		public bool RemindOn { get; set; }
		public short RemindMinutes { get; set; }
		/// <summary>How the check box "Create a maintenance order" of the dispatch window starts.</summary>
		public bool CreateWorkOrder { get; set; }
		/// <summary>The portal's address, for the links of the emails.</summary>
		public string? PortalUrl { get; set; }
		public DateTime ChangedDate { get; set; }
		public int ChangedByUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public static class RoadsideSettingsDefaults
	{
		public const short RemindMinutes = 10;
		public const short MaxRemindMinutes = 240;
		public const bool CreateWorkOrder = true;
	}

	/// <summary>Who gets an email: one row per person and kind (<see cref="RoadsideNoticeKind"/>).</summary>
	public class RoadsideSettingsPerson
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public int UserId { get; set; }
		public short KindId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A company's own provider of roadside help. None is removed: it is made inactive.</summary>
	public class RoadsideProvider
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>Unique in the company without regard to case. An event keeps the name as text.</summary>
		public string Name { get; set; } = default!;
		public string? Phone { get; set; }
		public bool IsActive { get; set; }
		/// <summary>At most one per company, and an active one.</summary>
		public bool IsDefault { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
