using db_model.Companies;
using api_server.CustomerNotices;
using db_model.CustomerNotices;
using db_model.Notifications;
using db_model.ScheduledReports;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Notifications
{
	/// <summary>Makes one notice of an event for its people: the notice, its bell rows and its email rows, inside the caller's transaction.</summary>
	internal static class NoticeWriter
	{
		/// <summary>A notice text lists at most this many lines.</summary>
		public const int Lines = 10;

		/// <summary>Those of <paramref name="userIds"/> who are active members and active users now.</summary>
		public static Task<List<int>> PeopleAsync(IRepository repository, int companyId, IReadOnlyCollection<int> userIds, CancellationToken cancellationToken)
		{
			var members = repository.GetQueryable<User2Company>(m => m.CompanyId == companyId
				&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany));
			return repository.GetQueryable<User>(u => userIds.Contains(u.Id) && u.StatusId == UserStatus.Active && members.Any(m => m.UserId == u.Id))
				.AsNoTracking().OrderBy(u => u.Id).Select(u => u.Id).ToListAsync(cancellationToken);
		}

		public static Task<NotificationRule?> RuleAsync(IRepository repository, int companyId, short eventId, CancellationToken cancellationToken) =>
			repository.GetQueryable<NotificationRule>(r => r.CompanyId == companyId && r.EventId == eventId && (r.BellOn || r.EmailOn))
				.AsNoTracking().SingleOrDefaultAsync(cancellationToken);

		/// <summary>The people chosen for an event of a company.</summary>
		public static async Task<List<int>> ChosenAsync(IRepository repository, int companyId, short eventId, CancellationToken cancellationToken)
		{
			var chosen = await repository.GetQueryable<NotificationRulePerson>(p => p.CompanyId == companyId && p.EventId == eventId)
				.AsNoTracking().Select(p => p.UserId).ToListAsync(cancellationToken);
			return await PeopleAsync(repository, companyId, chosen, cancellationToken);
		}

		/// <summary>Saves. Without a person nothing is made.</summary>
		public static Task AddAsync(IRepository repository, NotificationRule rule, string title, string body, short severity, IReadOnlyCollection<int> userIds,
			DateTime now, CancellationToken cancellationToken) =>
			userIds.Count == 0 ? Task.CompletedTask
				: AddAsync(repository, rule.CompanyId, rule.EventId, rule.BellOn, rule.EmailOn, title, body, severity, userIds, now, cancellationToken);

		/// <summary>Saves the notice with its bell rows and email rows, and gives the notice's id.</summary>
		public static async Task<int> AddAsync(IRepository repository, int companyId, short eventId, bool bellOn, bool emailOn, string title, string body, short severity,
			IReadOnlyCollection<int> userIds, DateTime now, CancellationToken cancellationToken)
		{
			title = NoticeText.Line(title);
			if (title.Length > NotificationLimits.Title) title = title[..(NotificationLimits.Title - 1)] + "…";
			var notice = new CompanyNotice { CompanyId = companyId, EventId = eventId, Title = title, Body = body, CreationDate = now };
			repository.Create(notice);
			await repository.SaveAsync(cancellationToken);
			foreach (var userId in userIds)
			{
				if (bellOn)
				{
					repository.Create(new UserNotification
					{
						CompanyId = companyId, UserId = userId, KindId = UserNotificationKind.Event, SourceId = notice.Id, SeverityId = severity,
						Title = title, Body = body, CreationDate = now, InBell = true,
					});
				}
				if (emailOn)
				{
					repository.Create(new NotificationEmail { NoticeId = notice.Id, UserId = userId, EmailStatusId = ReportEmailStatus.Waiting, CreationDate = now });
				}
			}
			await repository.SaveAsync(cancellationToken);
			return notice.Id;
		}

		/// <summary>A value inside a notice body: it cannot add a line, a link or bold.</summary>
		public static string Value(string? value) =>
			new((value ?? "").Where(c => !char.IsControl(c) && c is not ('*' or '[' or ']' or '\u2028' or '\u2029')).ToArray());

		/// <summary>At most ten lines, then "and N more", then a link to the page concerned.</summary>
		public static string Body(IReadOnlyList<string> lines, int total, string linkText, string target)
		{
			var listed = lines.Take(Lines).ToList();
			if (total > listed.Count) listed.Add($"and {total - listed.Count} more");
			return string.Join('\n', listed) + $"\n\n[{linkText}]({target})";
		}
	}
}
