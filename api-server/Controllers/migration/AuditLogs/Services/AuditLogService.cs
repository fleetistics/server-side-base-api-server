using System.Text;
using System.Text.RegularExpressions;
using api_server.CompanySettings;
using db_model.AuditLogs;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace api_server.AuditLogs
{
	public interface IAuditLogService
	{
		/// <summary>InvalidDateRange, then ValidationFailed (Page, PageSize) on failure.</summary>
		Task<AuditLogResult<AuditLogPageDto>> ListAsync(int companyId, AuditLogQuery query, CancellationToken cancellationToken);

		Task<AuditLogSummaryDto> SummaryAsync(int companyId, CancellationToken cancellationToken);

		Task<AuditLogFiltersDto> FiltersAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>Every row the filters match (at most 10,000) as CSV. InvalidDateRange on failure; the page parameters are ignored.</summary>
		Task<AuditLogResult<AuditLogFile>> ExportAsync(int companyId, AuditLogQuery query, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The Audit Log viewer. One scope for every read: a SiteOwner company sees its own events and the System events (company 0); any other company sees only its own. Everything is cut to the
	/// 90-day window in the company time zone. Read-only: nothing here writes. The session's login, logout and IP are read from <c>user_session</c> and the IP JSON is parsed in C# after the
	/// page is loaded, never in SQL.
	/// </summary>
	public sealed class AuditLogService : IAuditLogService
	{
		public AuditLogService(IRepository repository, ICompanySettingsService settings, TimeProvider time)
		{
			mRepository = repository;
			mSettings = settings;
			mTime = time;
		}

		public async Task<AuditLogResult<AuditLogPageDto>> ListAsync(int companyId, AuditLogQuery query, CancellationToken cancellationToken)
		{
			if (query.DateFrom > query.DateTo) return AuditLogResult<AuditLogPageDto>.Fail(AuditLogOutcome.InvalidDateRange);
			var errors = new Dictionary<string, string[]>();
			if (query.Page < 1) errors["Page"] = ["Page must be 1 or more."];
			if (query.PageSize < 1 || query.PageSize > AuditLogRules.MaxPageSize) errors["PageSize"] = [$"PageSize must be between 1 and {AuditLogRules.MaxPageSize}."];
			if (errors.Count > 0) return AuditLogResult<AuditLogPageDto>.Fail(AuditLogOutcome.ValidationFailed, errors);

			var window = await WindowAsync(companyId, cancellationToken);
			var rows = Filtered((await ScopeAsync(companyId, cancellationToken)).Logs, window, query);
			var total = await rows.CountAsync(cancellationToken);
			var page = await rows.OrderByDescending(r => r.Date).ThenByDescending(r => r.Id).Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(cancellationToken);
			return AuditLogResult<AuditLogPageDto>.Ok(new AuditLogPageDto { Items = page.Select(ToDto).ToList(), Total = total, Page = query.Page, PageSize = query.PageSize, RetentionFrom = window.FloorDay });
		}

		public async Task<AuditLogSummaryDto> SummaryAsync(int companyId, CancellationToken cancellationToken)
		{
			var window = await WindowAsync(companyId, cancellationToken);
			var scope = await ScopeAsync(companyId, cancellationToken);
			var byCategory = await (from l in scope.Logs
									join t in mRepository.GetQueryable<AuditActionType>() on l.AuditActionTypeId equals t.Id
									where l.Date >= window.FloorUtc
									group t by t.CategoryId into g
									select new { CategoryId = g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
			int Of(short category) => byCategory.Where(c => c.CategoryId == category).Sum(c => c.Count);
			return new AuditLogSummaryDto
			{
				Total = byCategory.Sum(c => c.Count),
				Auth = Of(AuditActionTypeCategory.Authentication),
				Settings = Of(AuditActionTypeCategory.Settings),
				UserMgmt = Of(AuditActionTypeCategory.UserManagement),
				System = Of(AuditActionTypeCategory.System),
			};
		}

		public async Task<AuditLogFiltersDto> FiltersAsync(int companyId, CancellationToken cancellationToken)
		{
			var window = await WindowAsync(companyId, cancellationToken);
			var scope = await ScopeAsync(companyId, cancellationToken);
			var categories = await mRepository.GetQueryable<AuditActionTypeCategory>().AsNoTracking().OrderBy(c => c.Id).Select(c => new AuditLogCategoryDto { Id = c.Id, Name = c.Name }).ToListAsync(cancellationToken);
			var users = await (from id in scope.Logs.Where(l => l.Date >= window.FloorUtc).Select(l => l.UserId).Distinct()
							   join u in mRepository.GetQueryable<User>() on id equals u.Id
							   select new AuditLogUserDto { UserId = u.Id, Name = u.DisplayName, IsSystem = u.Id == AuditLogsConstants.SystemUserId }).ToListAsync(cancellationToken);
			if (scope.IsSiteOwner && users.All(u => u.UserId != AuditLogsConstants.SystemUserId))
				users.Add(new AuditLogUserDto { UserId = AuditLogsConstants.SystemUserId, Name = "System", IsSystem = true });
			return new AuditLogFiltersDto { Categories = categories, Users = users.OrderBy(u => u.IsSystem ? 0 : 1).ThenBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase).ToList() };
		}

		public async Task<AuditLogResult<AuditLogFile>> ExportAsync(int companyId, AuditLogQuery query, CancellationToken cancellationToken)
		{
			if (query.DateFrom > query.DateTo) return AuditLogResult<AuditLogFile>.Fail(AuditLogOutcome.InvalidDateRange);
			var window = await WindowAsync(companyId, cancellationToken);
			var rows = Filtered((await ScopeAsync(companyId, cancellationToken)).Logs, window, query);
			var items = (await rows.OrderByDescending(r => r.Date).ThenByDescending(r => r.Id).Take(AuditLogRules.ExportMaxRows).ToListAsync(cancellationToken)).Select(ToDto).ToList();
			var text = new StringBuilder("\uFEFF").Append(AuditLogRules.CsvHeader).Append("\r\n");
			foreach (var item in items) text.Append(AuditLogRules.CsvRow(item)).Append("\r\n");
			return AuditLogResult<AuditLogFile>.Ok(new AuditLogFile(Encoding.UTF8.GetBytes(text.ToString()), AuditLogRules.CsvFileName, items.Count));
		}

		// ---- scope and window ----

		/// <summary>The events the caller may see: the one place the tenancy rule lives.</summary>
		private sealed class VisibleLogs
		{
			public required IQueryable<AuditLog> Logs { get; init; }
			public required bool IsSiteOwner { get; init; }
		}

		private async Task<VisibleLogs> ScopeAsync(int companyId, CancellationToken cancellationToken)
		{
			var siteOwner = await mRepository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.PermissionLevelId).FirstOrDefaultAsync(cancellationToken) == CompanyPermissionLevel.SiteOwner;
			var logs = mRepository.GetQueryable<AuditLog>().AsNoTracking();
			return new VisibleLogs
			{
				IsSiteOwner = siteOwner,
				Logs = siteOwner ? logs.Where(l => l.CompanyId == companyId || l.CompanyId == AuditLogsConstants.SystemCompanyId) : logs.Where(l => l.CompanyId == companyId),
			};
		}

		private sealed record Window(TimeZoneInfo Zone, DateOnly FloorDay, DateTime FloorUtc);

		private async Task<Window> WindowAsync(int companyId, CancellationToken cancellationToken)
		{
			var zoneId = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var zone = AuditLogRules.ZoneOf(zoneId);
			var floorDay = CompanyToday.In(zoneId, mTime.GetUtcNow(), out _).AddDays(-AuditLogsConstants.RetentionDays);
			return new Window(zone, floorDay, AuditLogRules.StartOfDayUtc(floorDay, zone));
		}

		// ---- the joined rows ----

		/// <summary>An event with what the page shows from other tables. The session columns are null without a session.</summary>
		private sealed class JoinedRow
		{
			public long Id { get; init; }
			public DateTime Date { get; init; }
			public int UserId { get; init; }
			public string UserName { get; init; } = "";
			public short CategoryId { get; init; }
			public string CategoryName { get; init; } = "";
			public short ActionTypeId { get; init; }
			public string ActionTypeName { get; init; } = "";
			public string Summary { get; init; } = "";
			public string? Details { get; init; }
			public short? SessionStatusId { get; init; }
			public DateTime? SessionLoginDate { get; init; }
			public DateTime? SessionLatestUpdate { get; init; }
			public string? PlatformDetails { get; init; }
		}

		private IQueryable<JoinedRow> Filtered(IQueryable<AuditLog> scope, Window window, AuditLogQuery query)
		{
			var from = query.DateFrom is { } f && f > window.FloorDay ? f : window.FloorDay;
			var fromUtc = AuditLogRules.StartOfDayUtc(from, window.Zone);
			var rows = from l in scope.Where(l => l.Date >= fromUtc)
					   join u in mRepository.GetQueryable<User>() on l.UserId equals u.Id
					   join t in mRepository.GetQueryable<AuditActionType>() on l.AuditActionTypeId equals t.Id
					   join c in mRepository.GetQueryable<AuditActionTypeCategory>() on t.CategoryId equals c.Id
					   join s0 in mRepository.GetQueryable<UserSession>() on l.UserSessionId equals s0.Id into sessions
					   from s in sessions.DefaultIfEmpty()
					   select new JoinedRow
					   {
						   Id = l.Id, Date = l.Date, UserId = l.UserId, UserName = u.DisplayName, CategoryId = c.Id, CategoryName = c.Name, ActionTypeId = t.Id, ActionTypeName = t.Name,
						   Summary = l.Summary, Details = l.Details,
						   SessionStatusId = s == null ? null : s.StatusId, SessionLoginDate = s == null ? null : s.Token.CreationTime,
						   SessionLatestUpdate = s == null ? null : s.LatestUpdate, PlatformDetails = s == null ? null : s.ClientInfo.PlatformDetails,
					   };

			if (query.DateTo is { } to)
			{
				var toUtc = AuditLogRules.StartOfDayUtc(to.AddDays(1), window.Zone);
				rows = rows.Where(r => r.Date < toUtc);
			}
			if (query.CategoryId is { } category) rows = rows.Where(r => r.CategoryId == category);
			if (query.UserId is { } userId) rows = rows.Where(r => r.UserId == userId);
			if (AuditLogRules.SearchTerm(query.Search) is { } term)
			{
				var lower = term.ToLower();
				// The IP is matched on the raw JSON text (the property's value contains the term); the JSON is never cast in SQL.
				var ipPattern = "\"ClientIp\"\\s*:\\s*\"[^\"]*" + Regex.Escape(term);
				rows = rows.Where(r => EF.Functions.Collate(r.UserName, "default").ToLower().Contains(lower)
					|| r.UserId.ToString().Contains(term)
					|| EF.Functions.Collate(r.ActionTypeName, "default").ToLower().Contains(lower)
					|| EF.Functions.Collate(r.Summary, "default").ToLower().Contains(lower)
					|| (r.PlatformDetails != null && Regex.IsMatch(r.PlatformDetails, ipPattern, RegexOptions.IgnoreCase)));
			}
			return rows;
		}

		private static AuditLogRowDto ToDto(JoinedRow r)
		{
			var hasSession = r.SessionStatusId != null;
			var active = r.SessionStatusId == UserSessionStatus.Active;
			return new AuditLogRowDto
			{
				Id = r.Id, Date = r.Date,
				SessionLoginDate = r.SessionLoginDate,
				SessionLogoutDate = hasSession && !active ? r.SessionLatestUpdate : null,
				IsSessionActive = active,
				UserId = r.UserId, UserName = r.UserId == AuditLogsConstants.SystemUserId ? "System" : r.UserName, IsSystem = r.UserId == AuditLogsConstants.SystemUserId,
				CategoryId = r.CategoryId, CategoryName = r.CategoryName, ActionTypeId = r.ActionTypeId, ActionTypeName = r.ActionTypeName,
				Summary = r.Summary, Details = r.Details,
				ClientIp = hasSession ? AuditLogRules.ClientIpOf(r.PlatformDetails) : null,
			};
		}

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
	}
}
