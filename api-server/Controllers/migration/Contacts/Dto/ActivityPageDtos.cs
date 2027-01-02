using api_server.Controllers.Contacts.Dto;

namespace api_server.Controllers.migration.Contacts.Dto
{
	/// <summary>The filters of the Activities page. From and To are Unix seconds (From included, To excluded); the lists take several values each.</summary>
	public class ActivityFilterQuery
	{
		public long? From { get; set; }
		public long? To { get; set; }
		public List<short> Types { get; set; } = new();
		public List<int> Creators { get; set; } = new();
		public List<int> Companies { get; set; } = new();
		public List<short> Priorities { get; set; } = new();
		public List<short> Statuses { get; set; } = new();
		/// <summary>In the subject, the notes, and the names of the company, the contact and the creator.</summary>
		public string? Search { get; set; }
	}

	/// <summary>The filters and the order of the table and of the export.</summary>
	public class ActivitySortQuery : ActivityFilterQuery
	{
		/// <summary>date (default), type, subject, company, contact, creator, priority or status.</summary>
		public string? Sort { get; set; }
		/// <summary>Not sent: newest first for the date, ascending for the others.</summary>
		public bool? Descending { get; set; }
	}

	public class ActivityPageQuery : ActivitySortQuery
	{
		/// <summary>From 1.</summary>
		public int Page { get; set; } = 1;
		/// <summary>25 (default), 50 or 100.</summary>
		public int PageSize { get; set; } = 25;
	}

	public class ActivitySummaryQuery : ActivityFilterQuery
	{
		/// <summary>The period just before, for the trend (Unix seconds). Send both or neither.</summary>
		public long? PreviousFrom { get; set; }
		public long? PreviousTo { get; set; }
	}

	public class ActivityPageDto
	{
		public required List<ActivityDto> Items { get; set; }
		/// <summary>How many the filters match, on all pages.</summary>
		public required int Total { get; set; }
	}

	/// <summary>How many activities one creator, company or type has. Id is null for those without one.</summary>
	public class ActivityCountDto
	{
		public int? Id { get; set; }
		public string? Name { get; set; }
		public required int Count { get; set; }
	}

	/// <summary>The figures above the table. Each leaves out its own filter, so its number is the table's after a click on it.</summary>
	public class ActivitySummaryDto
	{
		/// <summary>Everything in the period.</summary>
		public required int Total { get; set; }
		public int? PreviousTotal { get; set; }
		public required int HighPriority { get; set; }
		public required List<ActivityCountDto> ByType { get; set; }
		public required List<ActivityCountDto> ByCreator { get; set; }
		public required List<ActivityCountDto> ByCompany { get; set; }
	}

	/// <summary>The creators and companies that occur in the activities the caller can see.</summary>
	public class ActivityFilterOptionsDto
	{
		public required List<ActivityCountDto> Creators { get; set; }
		public required List<ActivityCountDto> Companies { get; set; }
	}

	public class ActivityExportDto
	{
		public required List<ActivityDto> Items { get; set; }
		/// <summary>True when the filters match more than were returned (10,000).</summary>
		public required bool HasMore { get; set; }
	}
}
