namespace api_server.FieldApp
{
	/// <summary>A phone of a user of the company. A hidden one carries its identity only.</summary>
	public class FieldAppDeviceDto
	{
		public int Id { get; set; }
		public string? Name { get; set; }
		public string PersonName { get; set; } = default!;
		public bool IsHidden { get; set; }
		public short? ActivityStatusId { get; set; }
		/// <summary>km/h.</summary>
		public float? Speed { get; set; }
		public short? Dir { get; set; }
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		/// <summary>When the map state changed last; null when the phone has not reported a position yet.</summary>
		public DateTime? LatestUpdate { get; set; }
		public DateTime? LastLocationAt { get; set; }
		public DateTime? LastCommunicationAt { get; set; }
		public double? BatteryPercent { get; set; }
	}

	public class FieldAppTrackPointDto
	{
		public double Latitude { get; set; }
		public double Longitude { get; set; }
		public DateTime Date { get; set; }
	}

	public class FieldAppTrackDto
	{
		public bool IsHidden { get; set; }
		/// <summary>There were more points today than are given.</summary>
		public bool IsLimited { get; set; }
		/// <summary>In the order of the phone's time.</summary>
		public List<FieldAppTrackPointDto> Points { get; set; } = [];
	}

	public class FieldAppAlertDto
	{
		public int Id { get; set; }
		public string PersonName { get; set; } = default!;
		public DateTime CreatedDate { get; set; }
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		public string? AcknowledgedByName { get; set; }
		public DateTime? AcknowledgedAt { get; set; }
		/// <summary>The phone the call for help was sent from, to match it to a vehicle already on the caller's map.</summary>
		public int? GpsDeviceId { get; set; }
	}

	public static class FieldAppRecordType
	{
		public const string Alert = "alert";
		public const string Update = "update";
	}

	public class FieldAppRecordDto
	{
		/// <summary>alert or update.</summary>
		public string Type { get; set; } = default!;
		public int Id { get; set; }
		public DateTime Date { get; set; }
		public string PersonName { get; set; } = default!;
		public string? Text { get; set; }
		/// <summary>For an update sent to one person.</summary>
		public string? RecipientName { get; set; }
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		/// <summary>For an alert: Open or Ended.</summary>
		public string? Status { get; set; }
		public DateTime? EndedDate { get; set; }
		public string? AcknowledgedByName { get; set; }
		public DateTime? AcknowledgedAt { get; set; }
	}

	public class FieldAppRecordPageDto
	{
		public List<FieldAppRecordDto> Items { get; set; } = [];
		public int TotalMatching { get; set; }
		/// <summary>All records the caller may see, whatever the filters.</summary>
		public int All { get; set; }
		public int Page { get; set; }
		public int PageSize { get; set; }
	}

	public class FieldAppFiguresDto
	{
		public int OpenAlerts { get; set; }
		public int NotAcknowledged { get; set; }
		public int RecordsToday { get; set; }
	}

	public sealed record FieldAppRecordQuery(string? Type, string? Q, DateOnly? From, DateOnly? To, string? Status = null)
	{
		public const string ActiveStatus = "active";
	}
}
