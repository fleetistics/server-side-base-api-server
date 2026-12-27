using db_model.Companies;

namespace db_model.Kiosk
{
	/// <summary>One use of the time clock by a member. Never deleted; only its status changes.</summary>
	public class KioskEntry
	{
		public int Id { get; set; }
		/// <summary>The owning company. Every query filters by it.</summary>
		public int CompanyId { get; set; }
		/// <summary>The person who clocked.</summary>
		public int UserId { get; set; }
		/// <summary><see cref="KioskAction"/>.</summary>
		public short ActionId { get; set; }
		/// <summary>Server time, UTC.</summary>
		public DateTime OccurredDate { get; set; }
		/// <summary>Who is signed in on the device.</summary>
		public int RecordedByUserId { get; set; }
		/// <summary>Made by the device for one tap; unique in the company.</summary>
		public Guid RequestKey { get; set; }
		/// <summary>Out of the usual order, and saved after a warning.</summary>
		public bool IsUnusual { get; set; }
		public string? PhotoFileName { get; set; }
		/// <summary><see cref="KioskNoPhoto"/>; exactly when there is no photo.</summary>
		public short? NoPhotoReasonId { get; set; }
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		public double? AccuracyMeters { get; set; }
		/// <summary>Exactly for PTO: dates, type and status are read from the request.</summary>
		public int? TimeOffRequestId { get; set; }
		/// <summary><see cref="KioskStatus"/>; for PTO the status of the time-off request counts instead.</summary>
		public short StatusId { get; set; }
		public int? StatusByUserId { get; set; }
		public DateTime? StatusDate { get; set; }
		public string? StatusNote { get; set; }
		public DateTime LatestUpdate { get; set; }

		public Company? Company { get; set; }
	}

	/// <summary>One change of the status of an entry.</summary>
	public class KioskEntryChange
	{
		public int Id { get; set; }
		public int EntryId { get; set; }
		public short FromStatusId { get; set; }
		public short ToStatusId { get; set; }
		public string? Note { get; set; }
		public int ChangedByUserId { get; set; }
		public DateTime ChangedDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A visitor who signed in. Kept apart from the entries of members.</summary>
	public class KioskGuestVisit
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public required string GuestName { get; set; }
		/// <summary>Whom or what the visitor came to see, as typed.</summary>
		public required string Visiting { get; set; }
		public DateTime OccurredDate { get; set; }
		public int RecordedByUserId { get; set; }
		public Guid RequestKey { get; set; }
		public string? PhotoFileName { get; set; }
		public short? NoPhotoReasonId { get; set; }
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		public double? AccuracyMeters { get; set; }
		public DateTime LatestUpdate { get; set; }

		public Company? Company { get; set; }
	}
}
