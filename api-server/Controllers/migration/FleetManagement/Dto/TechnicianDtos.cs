namespace api_server.FleetManagement
{
	public class TechnicianRowDto
	{
		public int UserId { get; set; }
		public string Name { get; set; } = "";
		public string? EmployeeNumber { get; set; }
		public string? JobTitle { get; set; }
		public short? RatingId { get; set; }
		public short[] QualificationIds { get; set; } = [];
		/// <summary>ClockedIn, ClockedOut, OnPto or NotRecorded.</summary>
		public string Status { get; set; } = "";
		public DateTime? StatusSince { get; set; }
		public DateOnly? StatusUntil { get; set; }
		public int? DepotId { get; set; }
		public string? DepotName { get; set; }
		public int Open { get; set; }
		/// <summary>All completed orders ever credited to the person.</summary>
		public int Done { get; set; }
	}

	public class TechnicianListDto
	{
		public List<TechnicianRowDto> Items { get; set; } = [];
	}

	/// <summary>One technician for the window: the only answer with the hourly rate.</summary>
	public class TechnicianDto
	{
		public int UserId { get; set; }
		public string Name { get; set; } = "";
		public string? Email { get; set; }
		public string? Phone { get; set; }
		public int? DepotId { get; set; }
		public string? DepotName { get; set; }
		/// <summary>Null while nothing was saved for the person.</summary>
		public string? Version { get; set; }
		public string? EmployeeNumber { get; set; }
		public string? JobTitle { get; set; }
		public short? RatingId { get; set; }
		public short[] QualificationIds { get; set; } = [];
		public string? Certifications { get; set; }
		public string? Manager { get; set; }
		public decimal? HourlyRate { get; set; }
		public string Status { get; set; } = "";
		public DateTime? StatusSince { get; set; }
		public DateOnly? StatusUntil { get; set; }
		public DateOnly? TimeOffFrom { get; set; }
		public DateOnly? TimeOffTo { get; set; }
	}

	public class TechnicianSaveDto
	{
		public string? Version { get; set; }
		public string? EmployeeNumber { get; set; }
		public string? JobTitle { get; set; }
		public short? RatingId { get; set; }
		public short[]? QualificationIds { get; set; }
		public string? Certifications { get; set; }
		public string? Manager { get; set; }
		public decimal? HourlyRate { get; set; }
		/// <summary>ClockedIn, ClockedOut, OnPto or NotRecorded.</summary>
		public string? Status { get; set; }
		public DateOnly? TimeOffFrom { get; set; }
		public DateOnly? TimeOffTo { get; set; }
	}

	public class ProductivityRowDto
	{
		/// <summary>Null for Unassigned and for the total.</summary>
		public int? UserId { get; set; }
		public string Name { get; set; } = "";
		public int Completed { get; set; }
		/// <summary>Open now, whatever the period.</summary>
		public int Incomplete { get; set; }
		public double? AvgDays { get; set; }
		public decimal? RepairCost { get; set; }
		public decimal? LaborHours { get; set; }
		public int Comebacks { get; set; }
		public double? FirstTimeFix { get; set; }
	}

	public class ProductivityReportDto
	{
		public string PeriodLabel { get; set; } = "";
		public int ComebackDays { get; set; }
		public List<ProductivityRowDto> Rows { get; set; } = [];
		public ProductivityRowDto Total { get; set; } = new();
		public int OrdersWithoutCost { get; set; }
		public int OrdersWithoutHours { get; set; }
	}

	public class OwnershipRowDto
	{
		public int AssetId { get; set; }
		public string AssetCode { get; set; } = "";
		public string? Description { get; set; }
		public decimal? Purchase { get; set; }
		public decimal? Maintenance { get; set; }
		public int OrdersWithoutCost { get; set; }
		public decimal? Total { get; set; }
		public double? DistanceMeters { get; set; }
		public double? EngineSeconds { get; set; }
		public double? CostPerKm { get; set; }
		public double? CostPerHour { get; set; }
	}

	public class OwnershipReportDto
	{
		public List<OwnershipRowDto> Rows { get; set; } = [];
		public decimal? Purchase { get; set; }
		public decimal? Maintenance { get; set; }
		public decimal? Total { get; set; }
		public double? CostPerKm { get; set; }
		public double? CostPerHour { get; set; }
		public int AssetsWithoutPrice { get; set; }
		public int AssetsWithoutMaintenance { get; set; }
		public int AssetsWithoutDistance { get; set; }
		public int AssetsWithoutHours { get; set; }
	}

	public class OutOfServiceOrderDto
	{
		public int Id { get; set; }
		public int Number { get; set; }
		public string Title { get; set; } = "";
		public short PriorityId { get; set; }
	}

	public class OutOfServiceRowDto
	{
		public int AssetId { get; set; }
		public string AssetCode { get; set; } = "";
		public string? Description { get; set; }
		public DateTime Since { get; set; }
		public int DaysOut { get; set; }
		public short PriorityId { get; set; }
		public List<OutOfServiceOrderDto> Orders { get; set; } = [];
	}

	public class OutOfServiceReportDto
	{
		public List<OutOfServiceRowDto> Rows { get; set; } = [];
	}

	public class RepairMonthDto
	{
		/// <summary>The first day of the month.</summary>
		public DateOnly Month { get; set; }
		public int Completed { get; set; }
	}

	public class RepairRowDto
	{
		/// <summary>Null is "No category", and the total.</summary>
		public short? CategoryId { get; set; }
		public int Repairs { get; set; }
		public decimal? ActualCost { get; set; }
		public int WithoutCost { get; set; }
		public decimal? EstimatedHours { get; set; }
		public int WithoutEstimate { get; set; }
		public bool IsMostCommon { get; set; }
		/// <summary>Completed orders in each of the six months up to the end of the period, whatever the period's length.</summary>
		public List<RepairMonthDto> Months { get; set; } = [];
	}

	public class RepairSummaryDto
	{
		public string PeriodLabel { get; set; } = "";
		public List<RepairRowDto> Rows { get; set; } = [];
		public RepairRowDto Total { get; set; } = new();
	}

	public class MaintenanceStatusDto
	{
		public string PeriodLabel { get; set; } = "";
		public int OpenNow { get; set; }
		public int Closed { get; set; }
		public double? AverageDaysOpen { get; set; }
	}

	public class OpenOrderRowDto
	{
		public int Id { get; set; }
		public int Number { get; set; }
		public string AssetCode { get; set; } = "";
		public string Title { get; set; } = "";
		public int? AssigneeUserId { get; set; }
		public string? Technician { get; set; }
		public short StatusId { get; set; }
		public short PriorityId { get; set; }
		public int DaysOpen { get; set; }
	}

	public class TechnicianNameDto
	{
		public int UserId { get; set; }
		public string Name { get; set; } = "";
	}

	public class OpenOrderPageDto
	{
		public List<OpenOrderRowDto> Items { get; set; } = [];
		public int TotalMatching { get; set; }
		public int PageSize { get; set; }
		/// <summary>The people who have an open order, for the filter.</summary>
		public List<TechnicianNameDto> Assignees { get; set; } = [];
	}

	public class FreeTimeDto
	{
		public DateOnly Date { get; set; }
		public TimeOnly Time { get; set; }
	}

	public class ScheduleTechnicianDto
	{
		public int UserId { get; set; }
		public string Name { get; set; } = "";
		public string? DepotName { get; set; }
		public short? RatingId { get; set; }
		public string Status { get; set; } = "";
		public DateOnly? StatusUntil { get; set; }
		public List<FreeTimeDto> Times { get; set; } = [];
	}

	public class ScheduleDto
	{
		/// <summary>Whether the company has any technician, qualified or not.</summary>
		public bool AnyTechnician { get; set; }
		public List<ScheduleTechnicianDto> Technicians { get; set; } = [];
	}
}
