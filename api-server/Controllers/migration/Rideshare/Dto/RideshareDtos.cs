using Microsoft.AspNetCore.Mvc;

namespace api_server.Rideshare
{
	public class RideshareReservationRowDto
	{
		public int Id { get; set; }
		/// <summary>"RV-1001".</summary>
		public string Number { get; set; } = default!;
		public int CompanyAssetId { get; set; }
		public string AssetCode { get; set; } = default!;
		public string AssetName { get; set; } = default!;
		public int DriverUserId { get; set; }
		public string DriverName { get; set; } = default!;
		public DateTime Start { get; set; }
		public DateTime End { get; set; }
		/// <summary>From when the asset is taken: the start, or the earlier time of an early check out.</summary>
		public DateTime BusyFrom { get; set; }
		public DateTime? ReturnedDate { get; set; }
		/// <summary>1 reserved, 2 checked out, 3 returned, 4 cancelled.</summary>
		public short StatusId { get; set; }
		public bool IsLate { get; set; }
		/// <summary>Checked out and past its return time.</summary>
		public bool IsOverdue { get; set; }
		/// <summary>0 empty to 4 full.</summary>
		public short? FuelOut { get; set; }
		public short? FuelIn { get; set; }
		public int IssueCount { get; set; }
	}

	public sealed class RideshareInspectionDto
	{
		/// <summary>1 check out, 2 check in.</summary>
		public short KindId { get; set; }
		public short Fuel { get; set; }
		public double? OdometerMeters { get; set; }
		public short[] PassedChecks { get; set; } = [];
		public string? Notes { get; set; }
		public string? By { get; set; }
		public DateTime Date { get; set; }
	}

	public sealed class RideshareFileDto
	{
		public int Id { get; set; }
		/// <summary>1 check out, 2 check in.</summary>
		public short StageId { get; set; }
		public string Name { get; set; } = default!;
		public string ContentType { get; set; } = default!;
		public long SizeBytes { get; set; }
	}

	public sealed class RideshareIssueDto
	{
		public int Id { get; set; }
		/// <summary>1 damage, 2 mechanical, 3 cleanliness, 4 fuel, 5 other.</summary>
		public short KindId { get; set; }
		public string Text { get; set; } = default!;
		public int ReservationId { get; set; }
		public string Number { get; set; } = default!;
		public string AssetCode { get; set; } = default!;
		public string DriverName { get; set; } = default!;
		public DateTime Date { get; set; }
	}

	public sealed class RideshareEmailDto
	{
		public int Id { get; set; }
		/// <summary>1 made, 2 pickup, 3 key pickup, 4 drop off, 5 key drop off, 6 fuel.</summary>
		public short ReminderId { get; set; }
		public string DriverName { get; set; } = default!;
		public DateTime DueDate { get; set; }
		/// <summary>1 waiting, 2 sending, 3 accepted, 4 sent, 5 failed, 6 not sent.</summary>
		public short StatusId { get; set; }
		public DateTime? EmailDate { get; set; }
		public string? Problem { get; set; }
	}

	public sealed class RideshareReservationDto : RideshareReservationRowDto
	{
		public string Version { get; set; } = default!;
		public string? Purpose { get; set; }
		/// <summary>The start and end as typed: "yyyy-MM-ddTHH:mm" in the company's zone.</summary>
		public string StartLocal { get; set; } = default!;
		public string EndLocal { get; set; } = default!;
		public string TimeZoneId { get; set; } = default!;
		public string? ParkingSpace { get; set; }
		/// <summary>The serial of the asset's key box, while reserved or out.</summary>
		public string? KeyBoxSerial { get; set; }
		/// <summary>The company's breakdown help, while reserved or out; empty when none is saved.</summary>
		public string? BreakdownWhatToDo { get; set; }
		public List<RideshareBreakdownContactDto> BreakdownContacts { get; set; } = [];
		/// <summary>Out of service by maintenance, by the asset's own status or by the rideshare setting: it cannot be checked out.</summary>
		public bool IsOutOfService { get; set; }
		public string? CreatedBy { get; set; }
		public DateTime CreationDate { get; set; }
		public string? CanceledBy { get; set; }
		public DateTime? CanceledDate { get; set; }
		public DateTime? OutDate { get; set; }
		public List<RideshareInspectionDto> Inspections { get; set; } = [];
		public List<RideshareFileDto> Files { get; set; } = [];
		public List<RideshareIssueDto> Issues { get; set; } = [];
		public List<RideshareEmailDto> Emails { get; set; } = [];
	}

	public sealed class RideshareReservationSaveDto
	{
		public int CompanyAssetId { get; set; }
		public int DriverUserId { get; set; }
		/// <summary>"yyyy-MM-ddTHH:mm" in the company's zone.</summary>
		public string? Start { get; set; }
		public string? End { get; set; }
		public string? Purpose { get; set; }
		/// <summary>The version that was read; not used for a new reservation.</summary>
		public string? Version { get; set; }
	}

	public sealed class RideshareVersionDto
	{
		public string? Version { get; set; }
	}

	public sealed class RideshareCheckDto
	{
		public string? Version { get; set; }
		public short? Fuel { get; set; }
		public double? OdometerMeters { get; set; }
		public short[]? PassedChecks { get; set; }
		public string? Notes { get; set; }
		/// <summary>Check in only: one optional issue.</summary>
		public short? IssueKindId { get; set; }
		public string? IssueText { get; set; }
	}

	public sealed class RideshareReservationQuery
	{
		/// <summary>1 reserved, 2 checked out, 3 returned in time, 4 returned late, 5 cancelled, 6 reserved within seven days, 7 overdue; empty for all.</summary>
		public short? Filter { get; set; }
		public int Page { get; set; } = 1;
	}

	public sealed class RideshareReservationPageDto
	{
		public int Total { get; set; }
		public int Page { get; set; }
		public int PageSize { get; set; }
		public string TimeZoneId { get; set; } = default!;
		public List<RideshareReservationRowDto> Items { get; set; } = [];
	}

	public sealed class RideshareFiguresDto
	{
		public int OutNow { get; set; }
		public int Overdue { get; set; }
		public int ReservedWeek { get; set; }
		public int SharedAssets { get; set; }
		public int OutOfService { get; set; }
		public string TimeZoneId { get; set; } = default!;
	}

	public sealed class RideshareDashboardDto
	{
		/// <summary>Reserved with a pickup in the next 2 days.</summary>
		public List<RideshareReservationRowDto> Pickups { get; set; } = [];
		public List<RideshareReservationRowDto> Out { get; set; } = [];
		public List<RideshareIssueDto> Issues { get; set; } = [];
		public string TimeZoneId { get; set; } = default!;
	}

	public sealed class RideshareBoardDayDto
	{
		/// <summary>"yyyy-MM-dd".</summary>
		public string Date { get; set; } = default!;
		/// <summary>When the day starts in the company's zone.</summary>
		public DateTime Start { get; set; }
	}

	public sealed class RideshareBoardAssetDto
	{
		public int Id { get; set; }
		public string Code { get; set; } = default!;
		public string Name { get; set; } = default!;
		/// <summary>1 excluded, 2 included, 3 out of service.</summary>
		public short ModeId { get; set; }
		public string? ParkingSpace { get; set; }
		public bool IsOutOfService { get; set; }
	}

	public sealed class RideshareBoardDto
	{
		public string From { get; set; } = default!;
		public string Today { get; set; } = default!;
		public string TimeZoneId { get; set; } = default!;
		public List<RideshareBoardDayDto> Days { get; set; } = [];
		public DateTime End { get; set; }
		public DateTime Now { get; set; }
		public List<RideshareBoardAssetDto> Assets { get; set; } = [];
		/// <summary>Cancelled ones are left out.</summary>
		public List<RideshareReservationRowDto> Reservations { get; set; } = [];
	}

	public sealed class RideshareAssetDto
	{
		public int Id { get; set; }
		public string Code { get; set; } = default!;
		public string Name { get; set; } = default!;
		public short ModeId { get; set; }
		public string? ParkingSpace { get; set; }
		/// <summary>Empty while the asset has no rideshare setting.</summary>
		public string? Version { get; set; }
		/// <summary>By maintenance or the asset's own status.</summary>
		public bool IsOutOfService { get; set; }
		public bool IsOut { get; set; }
		public DateTime? NextStart { get; set; }
		public string? NextDriver { get; set; }
		public int Reservations { get; set; }
		public string? KeyBoxSerial { get; set; }
	}

	public sealed class RideshareAssetListDto
	{
		public string TimeZoneId { get; set; } = default!;
		public List<RideshareAssetDto> Items { get; set; } = [];
	}

	public sealed class RideshareAssetSaveDto
	{
		public short ModeId { get; set; }
		public string? ParkingSpace { get; set; }
		public string? Version { get; set; }
		/// <summary>Save although the asset has coming reservations; they stay.</summary>
		public bool Confirmed { get; set; }
	}

	/// <summary>409 ComingReservations of an asset save.</summary>
	public sealed class RideshareAssetConflictDto : ProblemDetails
	{
		public List<RideshareReservationRowDto> Reservations { get; set; } = [];
		public string TimeZoneId { get; set; } = default!;
	}

	public sealed class RideshareChoiceDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = default!;
	}

	public sealed class RideshareOptionsDto
	{
		public string TimeZoneId { get; set; } = default!;
		/// <summary>The assets that can be reserved.</summary>
		public List<RideshareChoiceDto> Assets { get; set; } = [];
		public List<RideshareChoiceDto> Drivers { get; set; } = [];
	}

	public sealed class RideshareReminderDto
	{
		public short Id { get; set; }
		public bool IsOn { get; set; }
		public short Amount { get; set; }
		/// <summary>1 hours, 2 days.</summary>
		public short UnitId { get; set; }
	}

	public sealed class RideshareSettingsDto
	{
		public List<RideshareReminderDto> Reminders { get; set; } = [];
		public string? KeyPickupText { get; set; }
		public string? KeyDropoffText { get; set; }
		public string? Version { get; set; }
	}

	public sealed class RideshareKeysSaveDto
	{
		public string? KeyPickupText { get; set; }
		public string? KeyDropoffText { get; set; }
		public string? Version { get; set; }
	}

	public sealed class RideshareUtilizationDto
	{
		public int CompanyAssetId { get; set; }
		public string AssetCode { get; set; } = default!;
		public string AssetName { get; set; } = default!;
		public double Hours { get; set; }
		public int Percent { get; set; }
	}

	public sealed class RideshareMonthDto
	{
		/// <summary>"yyyy-MM".</summary>
		public string Month { get; set; } = default!;
		public int Count { get; set; }
	}

	public sealed class RideshareReportsDto
	{
		public string TimeZoneId { get; set; } = default!;
		public List<RideshareUtilizationDto> Utilization { get; set; } = [];
		public List<RideshareMonthDto> Months { get; set; } = [];
		public int LateTotal { get; set; }
		public List<RideshareReservationRowDto> Late { get; set; } = [];
		public int IssueTotal { get; set; }
		public List<RideshareIssueDto> Issues { get; set; } = [];
	}
}
