using api_server.DemoAccounts;
using api_server.CompanySettings;
using api_server.Services.Notifications;
using db_model.Companies;
using db_model.CustomerNotices;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.notifications_service.Sender;
using Microsoft.EntityFrameworkCore;

namespace api_server.CustomerNotices
{
	public enum NoticeOutcome
	{
		Done,
		Invalid,
		NotFound,
		AudienceChanged,
		NoticeEnded,
		EmailNotAvailable,
	}

	public sealed record NoticeResult(NoticeOutcome Outcome, int Id = 0, IDictionary<string, string[]>? Errors = null, NoticeAudienceDto? Audience = null);

	/// <summary>StatusId: 1 active, 2 ended, 3 lifted. Window: only notices with a window.</summary>
	public sealed record NoticeQuery(string? Search, short? StatusId, bool Window);

	/// <summary>
	/// The staff side. It reads and writes across companies, so only a controller that lets the operator alone in may use it. Text, names and addresses are never
	/// logged.
	/// </summary>
	public interface ICustomerNoticesService
	{
		Task<List<NoticeCompanyDto>> CompaniesAsync(int callerCompanyId, string? search, CancellationToken cancellationToken);
		/// <summary>The roles shared by all companies, and those of one chosen company.</summary>
		Task<List<NoticeRoleDto>> RolesAsync(int callerCompanyId, int? companyId, CancellationToken cancellationToken);
		Task<NoticeAudienceDto> AudienceAsync(int callerCompanyId, NoticeAudienceRequestDto request, CancellationToken cancellationToken);
		Task<NoticeResult> SendAsync(int callerCompanyId, int userId, CustomerNoticeCreateDto request, string? portalOrigin, CancellationToken cancellationToken);
		Task<NoticeResult> LiftAsync(int userId, int id, CancellationToken cancellationToken);
		Task<CustomerNoticePageDto> ListAsync(NoticeQuery query, int page, CancellationToken cancellationToken);
		Task<CustomerNoticeDto?> ReadAsync(int id, CancellationToken cancellationToken);
		Task<CustomerNoticeRecipientPageDto?> RecipientsAsync(int id, string? search, short? emailStatusId, int page, CancellationToken cancellationToken);
		Task<CustomerNoticeSummaryDto> SummaryAsync(CancellationToken cancellationToken);
	}

	public sealed class CustomerNoticesService : ICustomerNoticesService
	{
		private const int PickerRows = 20;
		private const int SendLockClass = 102_001;

		public CustomerNoticesService(IRepository repository, ICompanySettingsService settings, IEnumerable<EmailOutboxWriter> email,
			Microsoft.Extensions.Options.IOptions<api_server.Controllers.Join.JoinOptions> portal, TimeProvider time, ILogger<CustomerNoticesService> logger)
		{
			mRepository = repository;
			mSettings = settings;
			// The writer exists only when email is on.
			mEmailOn = email.Any();
			mPortal = portal.Value;
			mTime = time;
			mLogger = logger;
		}

		// Customers: every company that is not archived, without the caller's own. Not the account book: it can leave companies out.
		// Demo companies are no customers: the picker, "All customers" and the counts leave them out.
		private IQueryable<Company> Customers(int callerCompanyId)
		{
			var demos = DemoCompanies.Ids(mRepository);
			return mRepository.GetQueryable<Company>(c => c.StatusId != CompanyStatus.Archived && c.Id != callerCompanyId && !demos.Contains(c.Id)).AsNoTracking();
		}

		public async Task<List<NoticeCompanyDto>> CompaniesAsync(int callerCompanyId, string? search, CancellationToken cancellationToken)
		{
			var companies = Customers(callerCompanyId);
			var term = Term(search);
			if (term != null) companies = companies.Where(c => EF.Functions.Collate(c.Name, "default").ToLower().Contains(term));
			return await companies.OrderBy(c => c.Name).ThenBy(c => c.Id).Take(PickerRows)
				.Select(c => new NoticeCompanyDto { Id = c.Id, Name = c.Name }).ToListAsync(cancellationToken);
		}

		public async Task<List<NoticeRoleDto>> RolesAsync(int callerCompanyId, int? companyId, CancellationToken cancellationToken)
		{
			if (companyId is { } id && !await Customers(callerCompanyId).AnyAsync(c => c.Id == id, cancellationToken)) companyId = null;
			return await mRepository.GetQueryable<PermissionRole>(r => r.CompanyId == null || (companyId != null && r.CompanyId == companyId)).AsNoTracking()
				.OrderBy(r => r.Name).ThenBy(r => r.Id).Select(r => new NoticeRoleDto { Id = r.Id, Name = r.Name }).ToListAsync(cancellationToken);
		}

		private sealed record Person(int CompanyId, string CompanyName, int UserId, string Name, string? Email);

		// The people of KioskPeople.Members, for many companies at once, and only users of kind User.
		private async Task<List<Person>> PeopleAsync(int callerCompanyId, bool allCompanies, int[] companyIds, int[] roleIds, CancellationToken cancellationToken)
		{
			var companies = Customers(callerCompanyId);
			if (!allCompanies) companies = companies.Where(c => companyIds.Contains(c.Id));
			var memberships = mRepository.GetQueryable<User2Company>(m => m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)
				.AsNoTracking();
			if (roleIds.Length > 0) memberships = memberships.Where(m => roleIds.Contains(m.PermissionRoleId));
			var users = mRepository.GetQueryable<User>(u => u.StatusId == UserStatus.Active && u.KindId == UserKind.User).AsNoTracking();
			var rows = await (from m in memberships
				join c in companies on m.CompanyId equals c.Id
				join u in users on m.UserId equals u.Id
				select new { m.CompanyId, CompanyName = c.Name, m.UserId, u.DisplayName, u.Email }).ToListAsync(cancellationToken);
			return rows.Select(r => new Person(r.CompanyId, r.CompanyName, r.UserId, r.DisplayName, r.Email)).ToList();
		}

		private static NoticeAudienceDto Count(List<Person> people) => new()
		{
			Companies = people.Select(p => p.CompanyId).Distinct().Count(),
			People = people.Count,
			WithEmail = people.Count(p => UserEmailDestinationResolver.IsBareAddress(p.Email?.Trim())),
		};

		private static int[] Ids(int[]? ids) => (ids ?? []).Distinct().Order().ToArray();

		public async Task<NoticeAudienceDto> AudienceAsync(int callerCompanyId, NoticeAudienceRequestDto request, CancellationToken cancellationToken)
		{
			var companyIds = Ids(request.CompanyIds);
			if (!request.AllCompanies && (companyIds.Length == 0 || companyIds.Length > CustomerNoticeLimits.Companies)) return new NoticeAudienceDto();
			return Count(await PeopleAsync(callerCompanyId, request.AllCompanies, companyIds, Ids(request.RoleIds), cancellationToken));
		}

		public async Task<NoticeResult> SendAsync(int callerCompanyId, int userId, CustomerNoticeCreateDto request, string? portalOrigin, CancellationToken cancellationToken)
		{
			if (request.RequestKey == Guid.Empty) return Invalid("RequestKey", "A request key is required.");
			// Sent before, for example when the answer was lost: the same notice, whatever has changed since.
			if (await StoredAsync(request.RequestKey, cancellationToken) is { } stored) return new(NoticeOutcome.Done, stored);

			var errors = new Dictionary<string, string[]>();
			var title = NoticeText.Line(request.Title?.Trim() ?? "").Trim();
			var body = (request.Body ?? "").Replace("\0", "").ReplaceLineEndings("\n").Trim();
			Required(errors, "Title", title, CustomerNoticeLimits.Title, "Enter a title.");
			Required(errors, "Body", body, CustomerNoticeLimits.Body, "Enter a message.");
			if (NoticeText.Problem(title, links: false) is { } titleProblem) errors.TryAdd("Title", [titleProblem]);
			if (NoticeText.Problem(body, links: true) is { } bodyProblem) errors.TryAdd("Body", [bodyProblem]);
			if (request.SeverityId is < 1 or > NoticeSeverity.Max) errors.TryAdd("SeverityId", ["Select a severity."]);
			if (!request.InBell && !request.InWindow && !request.ByEmail) errors.TryAdd("Delivery", ["Choose at least one way of delivery."]);
			var templateName = string.IsNullOrWhiteSpace(request.TemplateName) ? null : NoticeText.Line(request.TemplateName.Trim());
			if (templateName?.Length > CustomerNoticeLimits.TemplateName) errors.TryAdd("TemplateName", ["The template name is too long."]);

			var companyIds = request.AllCompanies ? [] : Ids(request.CompanyIds);
			if (!request.AllCompanies && companyIds.Length == 0) errors.TryAdd("CompanyIds", ["Choose at least one customer."]);
			if (companyIds.Length > CustomerNoticeLimits.Companies) errors.TryAdd("CompanyIds", [$"Choose at most {CustomerNoticeLimits.Companies} customers."]);
			var roleIds = Ids(request.RoleIds);
			var offered = roleIds.Length == 0 ? [] : await RolesAsync(callerCompanyId, companyIds.Length == 1 ? companyIds[0] : null, cancellationToken);
			var roles = offered.Where(r => roleIds.Contains(r.Id)).ToList();
			if (roles.Count != roleIds.Length) errors.TryAdd("RoleIds", ["Choose the roles again."]);

			var now = mTime.GetUtcNow();
			DateTime? end = null;
			if (request.EndDate is { } day)
			{
				var zoneId = await mSettings.GetTimeZoneIdAsync(callerCompanyId, cancellationToken);
				var today = CompanyToday.In(zoneId, now, out var known);
				if (day < today || day.Year > 9000) errors.TryAdd("EndDate", ["The end date cannot be in the past."]);
				else end = StartOf(day.AddDays(1), known ? TimeZoneInfo.FindSystemTimeZoneById(zoneId) : TimeZoneInfo.Utc);
			}
			if (errors.Count > 0) return new(NoticeOutcome.Invalid, Errors: errors);

			if (request.ByEmail && !mEmailOn) return new(NoticeOutcome.EmailNotAvailable);
			var portalUrl = PortalUrl(portalOrigin);
			if (request.ByEmail && portalUrl == null && NoticeText.HasPortalLink(body))
			{
				return Invalid("Body", "The address of the portal is not known, so links to its pages cannot be sent by email.");
			}

			var db = mRepository.DbContext;
			return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				// Two requests with one key wait for each other, so the second finds the notice of the first.
				await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({SendLockClass}, hashtext({request.RequestKey.ToString()}))", cancellationToken);
				if (await StoredAsync(request.RequestKey, cancellationToken) is { } first) return new NoticeResult(NoticeOutcome.Done, first);

				var people = await PeopleAsync(callerCompanyId, request.AllCompanies, companyIds, roleIds, cancellationToken);
				var audience = Count(people);
				if (audience.Companies != request.CompanyCount || audience.People != request.PeopleCount) return new(NoticeOutcome.AudienceChanged, Audience: audience);
				if (people.Count == 0) return Invalid("CompanyIds", "Nobody would get this notice.");

				var created = now.UtcDateTime;
				var notice = new CustomerNotice
				{
					Title = title, Body = body, SeverityId = request.SeverityId, TemplateName = templateName, AllCompanies = request.AllCompanies, CompanyIds = companyIds,
					RoleIds = roleIds, RoleNames = roles.Select(r => r.Name).ToArray(), InBell = request.InBell, InWindow = request.InWindow, ByEmail = request.ByEmail,
					EndDate = end, PortalUrl = portalUrl, CompanyCount = audience.Companies, PeopleCount = audience.People, SentByUserId = userId, CreationDate = created,
					RequestKey = request.RequestKey,
				};
				mRepository.Create(notice);
				await mRepository.SaveAsync(cancellationToken);
				foreach (var p in people)
				{
					mRepository.Create(new CustomerNoticeRecipient
					{
						NoticeId = notice.Id, CompanyId = p.CompanyId, UserId = p.UserId,
						EmailStatusId = request.ByEmail ? NoticeEmailStatus.Waiting : NoticeEmailStatus.NotByEmail,
					});
					if (!request.InBell && !request.InWindow) continue;
					mRepository.Create(new UserNotification
					{
						CompanyId = p.CompanyId, UserId = p.UserId, KindId = UserNotificationKind.CustomerNotice, SourceId = notice.Id, SeverityId = request.SeverityId,
						Title = NoticeText.Fill(title, p.CompanyName, p.Name), Body = NoticeText.Fill(body, p.CompanyName, p.Name), CreationDate = created, EndDate = end,
						InBell = request.InBell, InWindow = request.InWindow,
					});
				}
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				mLogger.LogInformation("Customer notice {NoticeId} was sent to {People} people", notice.Id, people.Count);
				return new NoticeResult(NoticeOutcome.Done, notice.Id);
			});
		}

		public async Task<NoticeResult> LiftAsync(int userId, int id, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var locked = await db.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM customer_notice WHERE "Id" = {id} FOR UPDATE
					""").ToListAsync(cancellationToken);
				if (locked.Count == 0) return new NoticeResult(NoticeOutcome.NotFound);
				var notice = await mRepository.GetQueryable<CustomerNotice>(n => n.Id == id).SingleAsync(cancellationToken);
				// Again after a lost answer, or by someone else: nothing changes.
				if (notice.LiftedDate != null) return new(NoticeOutcome.Done, id);
				var now = mTime.GetUtcNow().UtcDateTime;
				if (notice.EndDate <= now) return new(NoticeOutcome.NoticeEnded, id);
				notice.LiftedDate = now;
				notice.LiftedByUserId = userId;
				await mRepository.SaveAsync(cancellationToken);
				await mRepository.GetQueryable<UserNotification>(u => u.KindId == UserNotificationKind.CustomerNotice && u.SourceId == id && (u.EndDate == null || u.EndDate > now))
					.ExecuteUpdateAsync(set => set.SetProperty(u => u.EndDate, now), cancellationToken);
				await mRepository.GetQueryable<CustomerNoticeRecipient>(r => r.NoticeId == id && r.EmailStatusId == NoticeEmailStatus.Waiting)
					.ExecuteUpdateAsync(set => set.SetProperty(r => r.EmailStatusId, NoticeEmailStatus.Canceled), cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				mLogger.LogInformation("Customer notice {NoticeId} was lifted", id);
				return new NoticeResult(NoticeOutcome.Done, id);
			});
		}

		public async Task<CustomerNoticePageDto> ListAsync(NoticeQuery query, int page, CancellationToken cancellationToken)
		{
			var now = mTime.GetUtcNow().UtcDateTime;
			var notices = mRepository.GetQueryable<CustomerNotice>().AsNoTracking();
			if (query.Window) notices = notices.Where(n => n.InWindow);
			if (query.StatusId == 1) notices = notices.Where(n => n.LiftedDate == null && (n.EndDate == null || n.EndDate > now));
			if (query.StatusId == 2) notices = notices.Where(n => n.LiftedDate == null && n.EndDate <= now);
			if (query.StatusId == 3) notices = notices.Where(n => n.LiftedDate != null);
			var term = Term(query.Search);
			if (term != null)
			{
				var users = mRepository.GetQueryable<User>().AsNoTracking();
				var recipients = mRepository.GetQueryable<CustomerNoticeRecipient>().AsNoTracking();
				var companies = mRepository.GetQueryable<Company>(c => EF.Functions.Collate(c.Name, "default").ToLower().Contains(term)).AsNoTracking();
				notices = notices.Where(n => n.Title.ToLower().Contains(term) || n.Body.ToLower().Contains(term)
					|| (n.TemplateName != null && n.TemplateName.ToLower().Contains(term))
					|| users.Any(u => u.Id == n.SentByUserId && EF.Functions.Collate(u.DisplayName, "default").ToLower().Contains(term))
					|| recipients.Any(r => r.NoticeId == n.Id && companies.Any(c => c.Id == r.CompanyId)));
			}
			var total = await notices.CountAsync(cancellationToken);
			var found = await notices.OrderByDescending(n => n.Id).Skip((page - 1) * CustomerNoticeLimits.PageSize).Take(CustomerNoticeLimits.PageSize)
				.ToListAsync(cancellationToken);
			return new CustomerNoticePageDto { Notices = await RowsAsync(found, now, cancellationToken), Total = total };
		}

		private async Task<List<CustomerNoticeRowDto>> RowsAsync(List<CustomerNotice> notices, DateTime now, CancellationToken cancellationToken)
		{
			var rows = new List<CustomerNoticeRowDto>();
			foreach (var n in notices) rows.Add(await FillAsync(new CustomerNoticeRowDto { Title = n.Title, RoleNames = [] }, n, now, cancellationToken));
			return rows;
		}

		// At most a page of notices, so a few small queries per row are enough.
		private async Task<T> FillAsync<T>(T row, CustomerNotice n, DateTime now, CancellationToken cancellationToken) where T : CustomerNoticeRowDto
		{
			var emails = await mRepository.GetQueryable<CustomerNoticeRecipient>(r => r.NoticeId == n.Id).AsNoTracking()
				.GroupBy(r => r.EmailStatusId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
			int Emails(params short[] states) => emails.Where(e => states.Contains(e.Key)).Sum(e => e.Count);
			var names = await NamesAsync([n.SentByUserId, n.LiftedByUserId ?? 0], cancellationToken);

			row.Id = n.Id;
			row.SeverityId = n.SeverityId;
			row.TemplateName = n.TemplateName;
			row.AllCompanies = n.AllCompanies;
			row.CompanyName = !n.AllCompanies && n.CompanyIds.Length == 1
				? await mRepository.GetQueryable<Company>(c => c.Id == n.CompanyIds[0]).AsNoTracking().Select(c => c.Name).FirstOrDefaultAsync(cancellationToken)
				: null;
			row.CompanyCount = n.CompanyCount;
			row.PeopleCount = n.PeopleCount;
			row.RoleNames = [.. n.RoleNames];
			row.InBell = n.InBell;
			row.InWindow = n.InWindow;
			row.ByEmail = n.ByEmail;
			row.EmailSent = Emails(NoticeEmailStatus.Sent);
			row.EmailFailed = Emails(NoticeEmailStatus.Failed);
			row.EmailOpen = Emails(NoticeEmailStatus.Waiting, NoticeEmailStatus.Sending, NoticeEmailStatus.Accepted);
			row.StatusId = (short)(n.LiftedDate != null ? 3 : n.EndDate <= now ? 2 : 1);
			row.EndDate = n.EndDate;
			row.LiftedDate = n.LiftedDate;
			row.LiftedBy = n.LiftedByUserId is { } by ? names.GetValueOrDefault(by) : null;
			row.SentBy = names.GetValueOrDefault(n.SentByUserId);
			row.CreationDate = n.CreationDate;
			return row;
		}

		public async Task<CustomerNoticeDto?> ReadAsync(int id, CancellationToken cancellationToken)
		{
			var n = await mRepository.GetQueryable<CustomerNotice>(x => x.Id == id).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (n == null) return null;
			var recipients = mRepository.GetQueryable<CustomerNoticeRecipient>(r => r.NoticeId == id).AsNoTracking();
			var users = mRepository.GetQueryable<User>().AsNoTracking();
			var companies = mRepository.GetQueryable<Company>().AsNoTracking();
			var first = await (from r in recipients
				join u in users on r.UserId equals u.Id
				join c in companies on r.CompanyId equals c.Id
				orderby r.Id
				select new { u.DisplayName, c.Name }).FirstOrDefaultAsync(cancellationToken);
			var companyNames = n.AllCompanies
				? []
				: await companies.Where(c => recipients.Any(r => r.CompanyId == c.Id)).OrderBy(c => c.Name).Select(c => c.Name).ToListAsync(cancellationToken);
			var item = new CustomerNoticeDto
			{
				Title = n.Title, RoleNames = [],
				ShownTitle = NoticeText.Fill(n.Title, first?.Name ?? "", first?.DisplayName ?? ""),
				ShownBody = NoticeText.Fill(n.Body, first?.Name ?? "", first?.DisplayName ?? ""),
				ShownName = first?.DisplayName, ShownCompany = first?.Name, CompanyNames = companyNames,
			};
			return await FillAsync(item, n, mTime.GetUtcNow().UtcDateTime, cancellationToken);
		}

		public async Task<CustomerNoticeRecipientPageDto?> RecipientsAsync(int id, string? search, short? emailStatusId, int page, CancellationToken cancellationToken)
		{
			if (!await mRepository.GetQueryable<CustomerNotice>(n => n.Id == id).AsNoTracking().AnyAsync(cancellationToken)) return null;
			var recipients = mRepository.GetQueryable<CustomerNoticeRecipient>(r => r.NoticeId == id).AsNoTracking();
			if (emailStatusId is { } status) recipients = recipients.Where(r => r.EmailStatusId == status);
			var rows = from r in recipients
				join u in mRepository.GetQueryable<User>().AsNoTracking() on r.UserId equals u.Id
				join c in mRepository.GetQueryable<Company>().AsNoTracking() on r.CompanyId equals c.Id
				select new { r.Id, r.CompanyId, r.UserId, r.EmailStatusId, r.Problem, u.DisplayName, CompanyName = c.Name };
			var term = Term(search);
			if (term != null)
			{
				rows = rows.Where(r => EF.Functions.Collate(r.DisplayName, "default").ToLower().Contains(term)
					|| EF.Functions.Collate(r.CompanyName, "default").ToLower().Contains(term));
			}
			var total = await rows.CountAsync(cancellationToken);
			var found = await rows.OrderBy(r => r.CompanyName).ThenBy(r => r.DisplayName).ThenBy(r => r.Id)
				.Skip((page - 1) * CustomerNoticeLimits.RecipientPageSize).Take(CustomerNoticeLimits.RecipientPageSize).ToListAsync(cancellationToken);
			var userIds = found.Select(f => f.UserId).ToList();
			var seen = (await mRepository.GetQueryable<UserNotification>(u => u.KindId == UserNotificationKind.CustomerNotice && u.SourceId == id && userIds.Contains(u.UserId))
				.AsNoTracking().Select(u => new { u.CompanyId, u.UserId, u.ReadDate, u.DismissedDate }).ToListAsync(cancellationToken))
				.ToDictionary(u => (u.CompanyId, u.UserId));
			return new CustomerNoticeRecipientPageDto
			{
				People = found.Select(f => new CustomerNoticeRecipientDto
				{
					Id = f.Id, CompanyName = f.CompanyName, Name = f.DisplayName, EmailStatusId = f.EmailStatusId, Problem = f.Problem,
					ReadDate = seen.GetValueOrDefault((f.CompanyId, f.UserId))?.ReadDate, DismissedDate = seen.GetValueOrDefault((f.CompanyId, f.UserId))?.DismissedDate,
				}).ToList(),
				Total = total,
			};
		}

		public async Task<CustomerNoticeSummaryDto> SummaryAsync(CancellationToken cancellationToken)
		{
			var now = mTime.GetUtcNow().UtcDateTime;
			var notices = mRepository.GetQueryable<CustomerNotice>().AsNoTracking();
			return new CustomerNoticeSummaryDto
			{
				Sent = await notices.CountAsync(cancellationToken),
				ActiveWindows = await notices.CountAsync(n => n.InWindow && n.LiftedDate == null && (n.EndDate == null || n.EndDate > now), cancellationToken),
			};
		}

		private Task<int?> StoredAsync(Guid requestKey, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<CustomerNotice>(n => n.RequestKey == requestKey).AsNoTracking().Select(n => (int?)n.Id).FirstOrDefaultAsync(cancellationToken);

		private async Task<Dictionary<int, string>> NamesAsync(int[] userIds, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking()
				.Select(u => new { u.Id, u.DisplayName }).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

		private string? PortalUrl(string? origin)
		{
			var url = (string.IsNullOrWhiteSpace(mPortal.PortalBaseUrl) ? origin : mPortal.PortalBaseUrl)?.Trim().TrimEnd('/');
			return url != null && url.Length <= CustomerNoticeLimits.Url && Uri.TryCreate(url, UriKind.Absolute, out var uri)
				&& (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? url : null;
		}

		private static DateTime StartOf(DateOnly day, TimeZoneInfo zone)
		{
			var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
			// Some zones change the clock at midnight.
			if (zone.IsInvalidTime(local)) local = local.AddHours(1);
			return TimeZoneInfo.ConvertTimeToUtc(local, zone);
		}

		private static NoticeResult Invalid(string field, string text) => new(NoticeOutcome.Invalid, Errors: new Dictionary<string, string[]> { [field] = [text] });

		private static void Required(Dictionary<string, string[]> errors, string field, string value, int max, string missing)
		{
			if (value.Length == 0) errors.TryAdd(field, [missing]);
			else if (value.Length > max) errors.TryAdd(field, [$"At most {max} characters."]);
		}

		private static string? Term(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim().ToLower();

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly bool mEmailOn;
		private readonly api_server.Controllers.Join.JoinOptions mPortal;
		private readonly TimeProvider mTime;
		private readonly ILogger<CustomerNoticesService> mLogger;
	}
}
