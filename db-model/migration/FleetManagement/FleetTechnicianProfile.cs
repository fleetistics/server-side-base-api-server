namespace db_model.FleetManagement
{
	/// <summary>
	/// What is kept about one technician of one company (Fleet ▸ Technicians). Who is a technician comes from the Organization role, not from this row: a person without
	/// a row is shown with empty values, and a row stays when the role is taken away.
	/// </summary>
	public class FleetTechnicianProfile
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public int UserId { get; set; }

		public string? EmployeeNumber { get; set; }
		public string? JobTitle { get; set; }
		public short? RatingId { get; set; }
		public short[] QualificationIds { get; set; } = [];
		public string? Certifications { get; set; }
		public string? Manager { get; set; }
		public decimal? HourlyRate { get; set; }

		/// <summary>Set by hand. Null is "not recorded".</summary>
		public short? ClockStatusId { get; set; }
		/// <summary>UTC, set by the server when the clock status changes.</summary>
		public DateTime? ClockStatusDate { get; set; }

		// Calendar days in the company's time zone, both or neither.
		public DateOnly? TimeOffFrom { get; set; }
		public DateOnly? TimeOffTo { get; set; }

		public DateTime LatestUpdate { get; set; }
	}

	public static class TechnicianRating
	{
		public const short Beginner = 1;
		public const short Intermediate = 2;
		public const short Advanced = 3;
	}

	/// <summary>In the order of the design.</summary>
	public static class TechnicianQualification
	{
		public const short AllSystems = 1;
		public const short WheelsAndBrakes = 2;
		public const short Engine = 3;
		public const short SafetyAndDiagnostics = 4;
		public const short Cars = 5;
		public const short Trucks = 6;
		public const short SmallEquipment = 7;
		public const short HeavyEquipment = 8;
		public const short AddOns = 9;
		public const short Max = AddOns;
	}

	public static class TechnicianClockStatus
	{
		public const short In = 1;
		public const short Out = 2;
	}

	public static class TechnicianLimits
	{
		public const int EmployeeNumber = 50;
		public const int JobTitle = 100;
		public const int Certifications = 500;
		public const int Manager = 200;
		public const decimal MaxHourlyRate = 99999999.99m;
		public const int MinYear = 2000;
		public const int MaxYear = 2100;
		public const int PageSize = 25;
		public const int Search = 100;
	}
}
