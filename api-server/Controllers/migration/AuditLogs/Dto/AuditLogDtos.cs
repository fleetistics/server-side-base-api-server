using Microsoft.AspNetCore.Mvc;

namespace api_server.AuditLogs
{
	/// <summary>
	/// Filters of the list and the CSV. <c>Search</c>: trimmed, case-insensitive contains on user name, user id, action, summary and the session's IP. <c>DateFrom</c>/<c>DateTo</c>: calendar days in the
	/// company time zone, inclusive; a <c>DateFrom</c> before the 90-day window is moved up to its first day. <c>Page</c> from 1; <c>PageSize</c> 1..100 (default 15); the CSV ignores both.
	/// </summary>
	public class AuditLogQuery
	{
		[FromQuery] public string? Search { get; set; }
		[FromQuery] public short? CategoryId { get; set; }
		[FromQuery] public int? UserId { get; set; }
		[FromQuery] public DateOnly? DateFrom { get; set; }
		[FromQuery] public DateOnly? DateTo { get; set; }
		[FromQuery] public int Page { get; set; } = 1;
		[FromQuery] public int PageSize { get; set; } = 15;
	}

	public class AuditLogPageDto
	{
		public List<AuditLogRowDto> Items { get; set; } = [];

		/// <summary>All rows matching the filters, not only this page.</summary>
		public int Total { get; set; }

		public int Page { get; set; }
		public int PageSize { get; set; }

		/// <summary>The first calendar day shown (company today minus 90 days): the retention note's cutoff.</summary>
		public DateOnly RetentionFrom { get; set; }
	}

	/// <summary>
	/// One event. The login, logout and IP come from the linked session when the row is read (they are not stored on the event): all three are empty when there is no session.
	/// </summary>
	public class AuditLogRowDto
	{
		public long Id { get; set; }
		public DateTime Date { get; set; }

		/// <summary>The session's sign-in time.</summary>
		public DateTime? SessionLoginDate { get; set; }

		/// <summary>The session's last change when it is no longer active; empty while it is active.</summary>
		public DateTime? SessionLogoutDate { get; set; }

		public bool IsSessionActive { get; set; }
		public int UserId { get; set; }
		public string UserName { get; set; } = "";

		/// <summary>True for the System user (UserId 0).</summary>
		public bool IsSystem { get; set; }

		public short CategoryId { get; set; }
		public string CategoryName { get; set; } = "";
		public short ActionTypeId { get; set; }
		public string ActionTypeName { get; set; } = "";
		public string Summary { get; set; } = "";

		/// <summary>Optional metadata as JSON text (for example <c>{"count":2}</c>), or empty.</summary>
		public string? Details { get; set; }

		/// <summary>The IP of the session; empty when there is no session or the session holds no IP.</summary>
		public string? ClientIp { get; set; }
	}

	/// <summary>The five tiles: events of the 90-day window in the caller's scope, whatever the filters are.</summary>
	public class AuditLogSummaryDto
	{
		public int Total { get; set; }
		public int Auth { get; set; }
		public int Settings { get; set; }
		public int UserMgmt { get; set; }
		public int System { get; set; }
	}

	public class AuditLogFiltersDto
	{
		public List<AuditLogCategoryDto> Categories { get; set; } = [];

		/// <summary>The people who have events in the caller's scope; the System user is listed for a SiteOwner.</summary>
		public List<AuditLogUserDto> Users { get; set; } = [];
	}

	public class AuditLogCategoryDto
	{
		public short Id { get; set; }
		public string Name { get; set; } = "";
	}

	public class AuditLogUserDto
	{
		public int UserId { get; set; }
		public string Name { get; set; } = "";
		public bool IsSystem { get; set; }
	}
}
