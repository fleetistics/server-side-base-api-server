using System.ComponentModel.DataAnnotations;

namespace api_server.Roadside
{
	/// <summary>Which events of the log; the export takes the same.</summary>
	public class RoadsideLogFilter : IValidatableObject
	{
		/// <summary>1 Active, 2 Acknowledged, 3 Dispatched, 4 Resolved, 5 Cancelled; none is every event that is not cancelled.</summary>
		[Range(1, 5)]
		public short? Status { get; set; }
		/// <summary>RS-1001 or 1001, asset code, driver, type, location or provider.</summary>
		[MaxLength(200)]
		public string? Search { get; set; }
		/// <summary>Company days of the start, both included.</summary>
		public DateOnly? From { get; set; }
		public DateOnly? To { get; set; }
		/// <summary>start (default), response, downtime or cost.</summary>
		public string? Sort { get; set; }
		/// <summary>Default true: newest, slowest, longest or most expensive first.</summary>
		public bool? Descending { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (From is { } from && To is { } to && to < from) yield return new ValidationResult("The last day is before the first.", [nameof(To)]);
			if (!string.IsNullOrEmpty(Sort) && Sort is not ("start" or "response" or "downtime" or "cost")) yield return new ValidationResult("Sort by start, response, downtime or cost.", [nameof(Sort)]);
		}
	}

	public class RoadsideLogQuery : RoadsideLogFilter
	{
		[Range(1, 1_000_000)]
		public int Page { get; set; } = 1;
		[Range(1, 100)]
		public int PageSize { get; set; } = 25;
	}

	public class RoadsideLogRowDto
	{
		public int Id { get; set; }
		public int Number { get; set; }
		public string AssetCode { get; set; } = default!;
		public string? DriverName { get; set; }
		public short TypeId { get; set; }
		public string Location { get; set; } = default!;
		public bool WarningLights { get; set; }
		public bool ObjectInRoad { get; set; }
		public bool LaneBlocked { get; set; }
		public DateTime CreationDate { get; set; }
		/// <summary>Start to acknowledged; null when not acknowledged.</summary>
		public int? ResponseMinutes { get; set; }
		public int? DowntimeMinutes { get; set; }
		public decimal? Cost { get; set; }
		public short StatusId { get; set; }
	}

	public class RoadsideLogDto
	{
		public List<RoadsideLogRowDto> Rows { get; set; } = [];
		/// <summary>Matching events of the chosen tab, over all pages.</summary>
		public int Total { get; set; }
		/// <summary>The count of every tab for the same search and days. All does not include cancelled.</summary>
		public int All { get; set; }
		public int Active { get; set; }
		public int Acknowledged { get; set; }
		public int Dispatched { get; set; }
		public int Resolved { get; set; }
		public int Cancelled { get; set; }
	}
}
