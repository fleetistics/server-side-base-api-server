namespace db_model.Rideshare
{
	public static class RideshareMode
	{
		/// <summary>Not shared; the same as no row.</summary>
		public const short Exclude = 1;
		public const short Include = 2;
		public const short OutOfService = 3;
	}

	public static class RideshareStatus
	{
		public const short Reserved = 1;
		public const short CheckedOut = 2;
		public const short Returned = 3;
		public const short Canceled = 4;
	}

	/// <summary>The inspection a row or a file belongs to.</summary>
	public static class RideshareStage
	{
		public const short Out = 1;
		public const short In = 2;
	}

	public static class RideshareIssueKind
	{
		public const short Damage = 1;
		public const short Mechanical = 2;
		public const short Cleanliness = 3;
		public const short Fuel = 4;
		public const short Other = 5;
	}

	public static class RideshareReminder
	{
		public const short Made = 1;
		public const short Pickup = 2;
		public const short KeyPickup = 3;
		public const short DropOff = 4;
		public const short KeyDropOff = 5;
		public const short Fuel = 6;
	}

	public static class RideshareUnit
	{
		public const short Hours = 1;
		public const short Days = 2;
	}

	public static class RideshareLimits
	{
		public const int FirstNumber = 1001;
		public const int Parking = 200;
		public const int Purpose = 500;
		public const int Notes = 2000;
		public const int Issue = 500;
		public const int KeyText = 1000;
		/// <summary>Photos per reservation and stage.</summary>
		public const int Photos = 20;
		/// <summary>Empty, a quarter, a half, three quarters, full.</summary>
		public const short FullFuel = 4;
		public const short Checks = 6;
		public const short MaxAmount = 720;
	}

	/// <summary>How an asset of a company takes part.</summary>
	public class RideshareAsset
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public int CompanyAssetId { get; set; }
		/// <summary>See <see cref="RideshareMode"/>.</summary>
		public short ModeId { get; set; }
		public string? ParkingSpace { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>
	/// One reservation of a shared asset. Nothing is removed. The database keeps two reserved or checked out reservations of an asset from
	/// overlapping between <see cref="BusyFrom"/> and <see cref="EndDate"/>.
	/// </summary>
	public class RideshareReservation
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>Per company from 1001, shown as RV-1001.</summary>
		public int Number { get; set; }
		public int CompanyAssetId { get; set; }
		public int DriverUserId { get; set; }
		public DateTime StartDate { get; set; }
		public DateTime EndDate { get; set; }
		/// <summary>The start, or the earlier time of an early check out.</summary>
		public DateTime BusyFrom { get; set; }
		public string? Purpose { get; set; }
		/// <summary>See <see cref="RideshareStatus"/>.</summary>
		public short StatusId { get; set; }
		public DateTime? OutDate { get; set; }
		public DateTime? ReturnedDate { get; set; }
		public bool IsLate { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public int? CanceledByUserId { get; set; }
		public DateTime? CanceledDate { get; set; }
		/// <summary>The version of the row.</summary>
		public DateTime LatestUpdate { get; set; }
	}

	public class RideshareInspection
	{
		public int Id { get; set; }
		public int ReservationId { get; set; }
		/// <summary>See <see cref="RideshareStage"/>.</summary>
		public short KindId { get; set; }
		/// <summary>0 empty to 4 full.</summary>
		public short Fuel { get; set; }
		public double? OdometerMeters { get; set; }
		/// <summary>The numbers, from 1, of the checklist's passed points.</summary>
		public short[] PassedChecks { get; set; } = [];
		public string? Notes { get; set; }
		public int UserId { get; set; }
		public DateTime Date { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A photo of an inspection, in the store of the incident files.</summary>
	public class RideshareFile
	{
		public int Id { get; set; }
		public int ReservationId { get; set; }
		/// <summary>See <see cref="RideshareStage"/>.</summary>
		public short StageId { get; set; }
		/// <summary>See <c>IncidentFileKind</c>.</summary>
		public short KindId { get; set; }
		public string FileName { get; set; } = default!;
		public string OriginalName { get; set; } = default!;
		public string ContentType { get; set; } = default!;
		public long SizeBytes { get; set; }
		public int UploadedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public class RideshareIssue
	{
		public int Id { get; set; }
		public int ReservationId { get; set; }
		/// <summary>See <see cref="RideshareIssueKind"/>.</summary>
		public short KindId { get; set; }
		public string Text { get; set; } = default!;
		public int UserId { get; set; }
		public DateTime Date { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public class RideshareSettings
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public string? KeyPickupText { get; set; }
		public string? KeyDropoffText { get; set; }
		/// <summary>The portal's address for the links of the emails.</summary>
		public string? PortalUrl { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A changed reminder of a company; without a row the default holds.</summary>
	public class RideshareReminderSetting
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>See <see cref="RideshareReminder"/>.</summary>
		public short ReminderId { get; set; }
		public bool IsOn { get; set; }
		public short Amount { get; set; }
		/// <summary>See <see cref="RideshareUnit"/>.</summary>
		public short UnitId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>One reminder email to a reservation's driver; the email fields mean what they mean for a scheduled report's recipient.</summary>
	public class RideshareNotice
	{
		public int Id { get; set; }
		public int ReservationId { get; set; }
		public int CompanyId { get; set; }
		/// <summary>See <see cref="RideshareReminder"/>.</summary>
		public short ReminderId { get; set; }
		public int DriverUserId { get; set; }
		public DateTime DueDate { get; set; }
		/// <summary>The values of <c>ReportEmailStatus</c>.</summary>
		public short EmailStatusId { get; set; }
		public string? EmailRef { get; set; }
		public DateTime? EmailDate { get; set; }
		public short Attempts { get; set; }
		public DateTime? NextAttempt { get; set; }
		public string? Problem { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
