using api_server.Services;
using api_server.Controllers.Contacts.Dto;
using db_model.Companies;
using db_model.Contacts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.ContactsDashboard
{
	public enum ContactsDashboardShow
	{
		Logged,
		Upcoming,
		Overdue,
		All,
	}

	/// <summary>
	/// The numbers of the Contacts dashboard. What the caller sees follows <c>ActivitiesService.VisibleActivities</c> for activities and
	/// <c>ContactsService</c> (VisibleCompanyLinksAsync, VisiblePersonLinksAsync) for companies and contact people: a change there belongs here too.
	/// Logged is Completed, upcoming and overdue are Scheduled from now on or before now; cancelled activities count nowhere.
	/// The employee of an activity is the one it is assigned to, else its creator.
	/// </summary>
	public interface IContactsDashboardService
	{
		Task<ContactsDashboardSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<ContactsDashboardCompaniesDto> CompaniesAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<ContactsDashboardEmployeesDto> EmployeesAsync(int companyId, int userId, CancellationToken cancellationToken);
		/// <summary>Null when the company asked for is not one the caller sees.</summary>
		Task<ContactsDashboardActivitiesDto?> ActivitiesAsync(int companyId, int userId, int? aboutCompanyId, short? typeId, int? employeeUserId,
			ContactsDashboardShow show, int page, CancellationToken cancellationToken);
		Task<ContactsDashboardAccountsDto> AccountsAsync(int companyId, int userId, bool active, int page, CancellationToken cancellationToken);
	}

	public sealed class ContactsDashboardService(IRepository repository, TimeProvider time) : IContactsDashboardService
	{
		private const int PageSize = 50;
		private const int TopCompanies = 8;

		public async Task<ContactsDashboardSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var now = Now();
			var companies = Accounts(companyId, userId);
			var companyCount = await companies.CountAsync(cancellationToken);
			var activeCount = await companies.CountAsync(c => c.StatusId == CompanyStatus.Active, cancellationToken);
			var contacts = await ContactLinks(companyId, userId).CountAsync(cancellationToken);
			var employees = await Members(companyId).CountAsync(cancellationToken);
			var groups = await Counted(companyId, userId)
				.GroupBy(a => new { a.TypeId, a.StatusId, Future = a.StartAt >= now })
				.Select(g => new { g.Key.TypeId, g.Key.StatusId, g.Key.Future, Count = g.Count() })
				.ToListAsync(cancellationToken);
			var typeNames = await repository.GetQueryable<ActivityType>().AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, cancellationToken);
			var logged = groups.Where(g => g.StatusId == ActivityStatus.Completed).ToList();
			var scheduled = groups.Where(g => g.StatusId == ActivityStatus.Scheduled).ToList();
			return new ContactsDashboardSummaryDto
			{
				Companies = companyCount,
				ActiveAccounts = activeCount,
				InactiveAccounts = companyCount - activeCount,
				Contacts = contacts,
				Employees = employees,
				Logged = logged.Sum(g => g.Count),
				Upcoming = scheduled.Where(g => g.Future).Sum(g => g.Count),
				Overdue = scheduled.Where(g => !g.Future).Sum(g => g.Count),
				LoggedByType = logged.GroupBy(g => g.TypeId)
					.Select(g => new ContactsDashboardTypeDto { TypeId = g.Key, Name = typeNames.GetValueOrDefault(g.Key) ?? "", Count = g.Sum(x => x.Count) })
					.OrderByDescending(t => t.Count).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.TypeId).ToList(),
			};
		}

		public async Task<ContactsDashboardCompaniesDto> CompaniesAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var accounts = Accounts(companyId, userId);
			var activities = Counted(companyId, userId);
			var contacts = ContactLinks(companyId, userId);

			var byActivity = await accounts
				.Select(c => new { c.Id, c.Name, Value = activities.Count(a => a.CompanyId == c.Id) })
				.Where(c => c.Value > 0)
				.OrderByDescending(c => c.Value).ThenBy(c => c.Name).ThenBy(c => c.Id)
				.Take(TopCompanies).ToListAsync(cancellationToken);
			var byContacts = await accounts
				.Select(c => new { c.Id, c.Name, Value = contacts.Count(l => l.ContactCompanyId == c.Id) })
				.Where(c => c.Value > 0)
				.OrderByDescending(c => c.Value).ThenBy(c => c.Name).ThenBy(c => c.Id)
				.Take(TopCompanies).ToListAsync(cancellationToken);

			return new ContactsDashboardCompaniesDto
			{
				ByActivity = byActivity.Select(c => new ContactsDashboardBarDto { CompanyId = c.Id, Name = c.Name, Value = c.Value }).ToList(),
				ByContacts = byContacts.Select(c => new ContactsDashboardBarDto { CompanyId = c.Id, Name = c.Name, Value = c.Value }).ToList(),
			};
		}

		public async Task<ContactsDashboardEmployeesDto> EmployeesAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var now = Now();
			var memberIds = await Members(companyId).ToListAsync(cancellationToken);
			var names = await UserNamesAsync(memberIds, cancellationToken);
			var activities = Counted(companyId, userId);
			var groups = await activities
				.GroupBy(a => new { EmployeeId = a.AssignedToUserId ?? a.CreatedByUserId, a.TypeId, a.StatusId, Future = a.StartAt >= now })
				.Select(g => new { g.Key.EmployeeId, g.Key.TypeId, g.Key.StatusId, g.Key.Future, Count = g.Count() })
				.ToListAsync(cancellationToken);
			// Without an employee (both users deleted) there is nobody to show it for.
			var last = await Logged(activities)
					.Where(a => (a.AssignedToUserId ?? a.CreatedByUserId) != null)
					.GroupBy(a => a.AssignedToUserId ?? a.CreatedByUserId)
					.Select(g => g.OrderByDescending(a => a.StartAt).ThenByDescending(a => a.Id)
						.Select(a => new { EmployeeId = a.AssignedToUserId ?? a.CreatedByUserId, a.Id, a.Subject, a.StartAt }).First())
					.ToDictionaryAsync(a => a.EmployeeId!.Value, cancellationToken);

			var byEmployee = groups.Where(g => g.EmployeeId != null).ToLookup(g => g.EmployeeId!.Value);
			var rows = memberIds.Select(id =>
			{
				var logged = byEmployee[id].Where(g => g.StatusId == ActivityStatus.Completed).ToList();
				int OfType(params short[] types) => logged.Where(g => types.Contains(g.TypeId)).Sum(g => g.Count);
				last.TryGetValue(id, out var latest);
				return new ContactsDashboardEmployeeDto
				{
					UserId = id,
					Name = names.GetValueOrDefault(id) ?? "",
					Total = logged.Sum(g => g.Count),
					Calls = OfType(ActivityType.CallComplete, ActivityType.CallAttempt, ActivityType.CallVoicemail),
					Meetings = OfType(ActivityType.Meeting),
					Emails = OfType(ActivityType.Email),
					SiteVisits = OfType(ActivityType.SiteVisit),
					Upcoming = byEmployee[id].Where(g => g.StatusId == ActivityStatus.Scheduled && g.Future).Sum(g => g.Count),
					LastActivityId = latest?.Id,
					LastActivitySubject = latest?.Subject,
					LastActivityDate = latest?.StartAt,
				};
			}).OrderByDescending(r => r.Total).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.UserId).ToList();

			return new ContactsDashboardEmployeesDto
			{
				Employees = rows,
				FormerMemberLogged = groups.Where(g => g.StatusId == ActivityStatus.Completed).Sum(g => g.Count) - rows.Sum(r => r.Total),
			};
		}

		public async Task<ContactsDashboardActivitiesDto?> ActivitiesAsync(int companyId, int userId, int? aboutCompanyId, short? typeId, int? employeeUserId,
			ContactsDashboardShow show, int page, CancellationToken cancellationToken)
		{
			var now = Now();
			var activities = Counted(companyId, userId);
			int? companyContacts = null;
			if (aboutCompanyId is int about)
			{
				if (about != companyId && !await CompanyLinks(companyId, userId).AnyAsync(l => l.ContactCompanyId == about, cancellationToken)) return null;
				activities = activities.Where(a => a.CompanyId == about);
				companyContacts = await ContactLinks(companyId, userId).CountAsync(l => l.ContactCompanyId == about, cancellationToken);
			}
			if (typeId is short type) activities = activities.Where(a => a.TypeId == type);
			if (employeeUserId is int employee) activities = activities.Where(a => (a.AssignedToUserId ?? a.CreatedByUserId) == employee);

			var logged = Logged(activities);
			var upcoming = activities.Where(a => a.StatusId == ActivityStatus.Scheduled && a.StartAt >= now);
			var overdue = activities.Where(a => a.StatusId == ActivityStatus.Scheduled && a.StartAt < now);
			var loggedCount = await logged.CountAsync(cancellationToken);
			var upcomingCount = await upcoming.CountAsync(cancellationToken);
			var overdueCount = await overdue.CountAsync(cancellationToken);
			var lastLogged = await logged.MaxAsync(a => (DateTime?)a.StartAt, cancellationToken);

			var (ordered, total) = show switch
			{
				ContactsDashboardShow.Logged => (logged.OrderByDescending(a => a.StartAt).ThenByDescending(a => a.Id), loggedCount),
				ContactsDashboardShow.Upcoming => (upcoming.OrderBy(a => a.StartAt).ThenBy(a => a.Id), upcomingCount),
				ContactsDashboardShow.Overdue => (overdue.OrderBy(a => a.StartAt).ThenBy(a => a.Id), overdueCount),
				_ => (activities.OrderByDescending(a => a.StartAt).ThenByDescending(a => a.Id), loggedCount + upcomingCount + overdueCount),
			};
			var found = await ordered.Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);

			return new ContactsDashboardActivitiesDto
			{
				Activities = await ToDtosAsync(found, cancellationToken),
				Total = total,
				Logged = loggedCount,
				Upcoming = upcomingCount,
				Overdue = overdueCount,
				LastLoggedDate = lastLogged,
				CompanyContacts = companyContacts,
			};
		}

		public async Task<ContactsDashboardAccountsDto> AccountsAsync(int companyId, int userId, bool active, int page, CancellationToken cancellationToken)
		{
			var accounts = Accounts(companyId, userId).Where(c => (c.StatusId == CompanyStatus.Active) == active);
			var logged = Logged(Counted(companyId, userId));
			var contacts = ContactLinks(companyId, userId);
			var total = await accounts.CountAsync(cancellationToken);
			var found = await accounts
				.OrderBy(c => c.Name).ThenBy(c => c.Id)
				.Skip((page - 1) * PageSize).Take(PageSize)
				.Select(c => new { c.Id, c.Name, Contacts = contacts.Count(l => l.ContactCompanyId == c.Id), Logged = logged.Count(a => a.CompanyId == c.Id) })
				.ToListAsync(cancellationToken);
			return new ContactsDashboardAccountsDto
			{
				Total = total,
				Accounts = found.Select(c => new ContactsDashboardAccountDto { CompanyId = c.Id, Name = c.Name, Contacts = c.Contacts, Logged = c.Logged }).ToList(),
			};
		}

		// ---- what the caller sees ----

		/// <summary>The caller's visible activities that count: all but the cancelled ones.</summary>
		private IQueryable<Activity> Counted(int companyId, int userId) =>
			repository.GetQueryable<Activity>(a => a.OwnerCompanyId == companyId && (a.OwnerUserId == null || a.OwnerUserId == userId) && a.StatusId != ActivityStatus.Cancelled).AsNoTracking();

		private static IQueryable<Activity> Logged(IQueryable<Activity> activities) => activities.Where(a => a.StatusId == ActivityStatus.Completed);

		/// <summary>The links to the companies the caller sees; the own company is never one of them.</summary>
		private IQueryable<CompanyContact> CompanyLinks(int companyId, int userId) =>
			repository.GetQueryable<CompanyContact>(c => c.OwnerCompanyId == companyId && c.ContactCompanyId != companyId && (c.OwnerUserId == null || c.OwnerUserId == userId)).AsNoTracking();

		private IQueryable<Company> Accounts(int companyId, int userId)
		{
			var links = CompanyLinks(companyId, userId);
			return repository.GetQueryable<Company>(c => links.Any(l => l.ContactCompanyId == c.Id)).AsNoTracking();
		}

		/// <summary>The links to the contact people the caller sees who are not archived.</summary>
		private IQueryable<CompanyUserContact> ContactLinks(int companyId, int userId)
		{
			var users = repository.GetQueryable<User>(u => u.StatusId != UserStatus.Archived);
			return repository.GetQueryable<CompanyUserContact>(c => c.OwnerCompanyId == companyId && (c.OwnerUserId == null || c.OwnerUserId == userId) && users.Any(u => u.Id == c.ContactUserId)).AsNoTracking();
		}

		private IQueryable<int> Members(int companyId) =>
			repository.GetQueryable<User2Company>(m => m.CompanyId == companyId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany))
				.AsNoTracking().Select(m => m.UserId).Distinct();

		// ---- rows ----

		/// <summary>List rows as <c>ActivitiesService</c> makes them.</summary>
		private async Task<List<ActivityDto>> ToDtosAsync(List<Activity> activities, CancellationToken cancellationToken)
		{
			if (activities.Count == 0) return new();

			var companyIds = activities.Where(a => a.CompanyId != null).Select(a => a.CompanyId!.Value).Distinct().ToList();
			var companyNames = await repository.GetQueryable<Company>(c => companyIds.Contains(c.Id)).AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
			var names = await UserNamesAsync(activities.SelectMany(a => new[] { a.ContactUserId, a.AssignedToUserId, a.CreatedByUserId }).OfType<int>().Distinct().ToList(), cancellationToken);

			// Which occurrence it is, and how many the series has (cancelled ones count).
			var seriesIds = activities.Where(a => a.SeriesId != null).Select(a => a.SeriesId!.Value).Distinct().ToList();
			var numbers = new Dictionary<int, (int Number, int Count)>();
			if (seriesIds.Count > 0)
			{
				var occurrences = await repository.GetQueryable<Activity>(a => a.SeriesId != null && seriesIds.Contains(a.SeriesId.Value)).AsNoTracking()
					.Select(a => new { a.Id, a.SeriesId, a.StartAt }).ToListAsync(cancellationToken);
				foreach (var group in occurrences.GroupBy(m => m.SeriesId))
				{
					var ordered = group.OrderBy(m => m.StartAt).ThenBy(m => m.Id).ToList();
					for (var i = 0; i < ordered.Count; i++) numbers[ordered[i].Id] = (i + 1, ordered.Count);
				}
			}

			string? Name(int? id) => id is int value ? names.GetValueOrDefault(value) : null;
			return activities.Select(a =>
			{
				numbers.TryGetValue(a.Id, out var occurrence);
				return new ActivityDto
				{
					Id = a.Id,
					TypeId = a.TypeId,
					Subject = a.Subject,
					Notes = a.Notes,
					PriorityId = a.PriorityId,
					StatusId = a.StatusId,
					CompanyId = a.CompanyId,
					CompanyName = a.CompanyId is int company ? companyNames.GetValueOrDefault(company) : null,
					ContactUserId = a.ContactUserId,
					ContactName = Name(a.ContactUserId),
					AssignedToUserId = a.AssignedToUserId,
					AssignedToName = Name(a.AssignedToUserId),
					CreatedByUserId = a.CreatedByUserId,
					CreatedByName = Name(a.CreatedByUserId),
					StartAt = a.StartAt,
					DurationMinutes = a.DurationMinutes,
					CompletedAt = a.CompletedAt,
					SeriesId = a.SeriesId,
					OccurrenceNumber = a.SeriesId == null ? null : occurrence.Number,
					OccurrenceCount = a.SeriesId == null ? null : occurrence.Count,
					IsPrivate = a.OwnerUserId != null,
				};
			}).ToList();
		}

		/// <summary>The display names of users; the contact info name comes first.</summary>
		private async Task<Dictionary<int, string>> UserNamesAsync(List<int> ids, CancellationToken cancellationToken)
		{
			if (ids.Count == 0) return new();
			var users = await repository.GetQueryable<User>(u => ids.Contains(u.Id)).AsNoTracking().Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName, u.UserName }).ToListAsync(cancellationToken);
			var infos = await repository.GetQueryable<UserInfo>(i => ids.Contains(i.UserId)).AsNoTracking().ToDictionaryAsync(i => i.UserId, cancellationToken);
			return users.ToDictionary(u => u.Id, u =>
			{
				infos.TryGetValue(u.Id, out var info);
				var fromInfo = $"{info?.FirstName} {info?.LastName}".Trim();
				if (fromInfo.Length > 0) return fromInfo;
				return new[] { u.DisplayName, UserNameHelper.Compose(u.FirstName, u.LastName), u.UserName }.FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "";
			});
		}

		private DateTime Now() => time.GetUtcNow().UtcDateTime;
	}
}
