using api_server.FleetManagement;
using api_server.Inventory;
using api_server.Services.Notifications;
using api_server.Training;
using db_model.CustomerNotices;
using db_model.FleetManagement;
using db_model.Notifications;
using db_model.ScheduledReports;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.notifications_service.Sender;
using Microsoft.EntityFrameworkCore;

namespace api_server.Notifications
{
	public enum NotificationSettingsOutcome { Done, Invalid, SettingsChanged }

	public sealed record NotificationSettingsResult(NotificationSettingsOutcome Outcome, Dictionary<string, string[]>? Errors = null);

	public interface INotificationSettingsService
	{
		Task<NotificationSettingsDto> GetAsync(int companyId, CancellationToken cancellationToken);
		/// <summary><paramref name="portalUrl"/> is the portal's address as the request shows it, or null.</summary>
		Task<NotificationSettingsResult> SaveAsync(int companyId, int userId, NotificationSettingsSaveDto request, string? portalUrl, CancellationToken cancellationToken);
	}

	public sealed class NotificationSettingsService(IRepository repository, IServiceProvider services, TimeProvider time) : INotificationSettingsService
	{
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): the saving of notification settings. The second key is the company id.</summary>
		private const int LockClass = 0x4E544659; // "NTFY"

		private IQueryable<NotificationSettings> Settings(int companyId) => repository.GetQueryable<NotificationSettings>(s => s.CompanyId == companyId);

		public async Task<NotificationSettingsDto> GetAsync(int companyId, CancellationToken cancellationToken)
		{
			var row = await Settings(companyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			var all = await TrainingMembers.ListAsync(repository, companyId, cancellationToken);
			var active = (await NoticeWriter.PeopleAsync(repository, companyId, all.Select(m => m.UserId).ToList(), cancellationToken)).ToHashSet();
			var rules = await repository.GetQueryable<NotificationRule>(r => r.CompanyId == companyId).AsNoTracking().ToListAsync(cancellationToken);
			var people = await repository.GetQueryable<NotificationRulePerson>(p => p.CompanyId == companyId).AsNoTracking().OrderBy(p => p.UserId)
				.ToListAsync(cancellationToken);
			string? changedBy = null;
			if (row != null)
			{
				var user = await repository.GetQueryable<User>(u => u.Id == row.ChangedByUserId).AsNoTracking().Select(u => new { u.DisplayName, u.FirstName, u.LastName })
					.SingleOrDefaultAsync(cancellationToken);
				changedBy = user == null ? null : TrainingMembers.NameOf(user.DisplayName, user.FirstName, user.LastName);
			}
			return new NotificationSettingsDto
			{
				Version = row == null ? "" : WorkOrderRules.Version(row.LatestUpdate),
				EmailAvailable = services.GetService<EmailOutboxWriter>() != null,
				Channels = Enumerable.Range(1, NotificationEvent.Max).Select(i => (short)i).Select(eventId =>
				{
					var rule = rules.FirstOrDefault(r => r.EventId == eventId);
					return new NotificationChannelDto
					{
						EventId = eventId, BellOn = rule?.BellOn ?? false, EmailOn = rule?.EmailOn ?? false,
						UserIds = people.Where(p => p.EventId == eventId && active.Contains(p.UserId)).Select(p => p.UserId).ToList(),
					};
				}).ToList(),
				Members = all.Where(m => active.Contains(m.UserId))
					.Select(m => new NotificationMemberDto { Id = m.UserId, Name = m.Name, HasEmail = UserEmailDestinationResolver.IsBareAddress(m.Email?.Trim()) })
					.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.Id).ToList(),
				Figures = await FiguresAsync(companyId, rules, cancellationToken),
				ChangedDate = row?.ChangedDate, ChangedByName = changedBy,
			};
		}

		private async Task<NotificationFiguresDto> FiguresAsync(int companyId, List<NotificationRule> rules, CancellationToken cancellationToken)
		{
			var since = time.GetUtcNow().UtcDateTime.AddHours(-24);
			// Check-out reminders are not an event of this page.
			var notices = repository.GetQueryable<CompanyNotice>(n => n.CompanyId == companyId && n.EventId <= NotificationEvent.Max);
			var emails = repository.GetQueryable<NotificationEmail>(e => notices.Any(n => n.Id == e.NoticeId));
			return new NotificationFiguresDto
			{
				ActiveRules = rules.Sum(r => (r.BellOn ? 1 : 0) + (r.EmailOn ? 1 : 0)),
				BellCount = await repository.GetQueryable<UserNotification>(n => n.CompanyId == companyId && n.KindId == UserNotificationKind.Event && n.CreationDate > since
					&& notices.Any(x => x.Id == n.SourceId)).CountAsync(cancellationToken),
				EmailCount = await emails.Where(e => (e.EmailStatusId == ReportEmailStatus.Sent || e.EmailStatusId == ReportEmailStatus.Accepted) && e.EmailDate > since)
					.CountAsync(cancellationToken),
				FailedCount = await emails.Where(e => e.EmailStatusId == ReportEmailStatus.Failed && (e.EmailDate ?? e.CreationDate) > since).CountAsync(cancellationToken),
			};
		}

		public async Task<NotificationSettingsResult> SaveAsync(int companyId, int userId, NotificationSettingsSaveDto request, string? portalUrl,
			CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var channels = request.Channels ?? [];
			if (channels.Any(c => c == null || c.EventId < 1 || c.EventId > NotificationEvent.Max) || channels.Select(c => c.EventId).Distinct().Count() != channels.Count)
				errors["Channels"] = ["Give each event once."];
			if (errors.Count > 0) return new(NotificationSettingsOutcome.Invalid, errors);
			var chosen = channels.ToDictionary(c => c.EventId, c => c.EventId == NotificationEvent.Order ? [] : (c.UserIds ?? []).Distinct().ToList());
			var everyone = chosen.Values.SelectMany(v => v).Distinct().ToList();
			var members = (await NoticeWriter.PeopleAsync(repository, companyId, everyone, cancellationToken)).ToHashSet();
			foreach (var c in channels.Where(c => c.EventId != NotificationEvent.Order))
			{
				if (chosen[c.EventId].Any(id => !members.Contains(id))) errors[$"Channels.{c.EventId}.UserIds"] = ["Choose members of your company."];
				else if ((c.BellOn || c.EmailOn) && chosen[c.EventId].Count == 0) errors[$"Channels.{c.EventId}.UserIds"] = ["Choose who is told."];
			}
			if (errors.Count > 0) return new(NotificationSettingsOutcome.Invalid, errors);

			return await StockTransactions.RunAsync<NotificationSettingsResult>(repository, async () =>
			{
				var db = repository.DbContext.Database;
				await db.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);
				// The worker holds a rule's row while it checks it.
				await db.SqlQuery<int>($"""SELECT "Id" AS "Value" FROM notification_rule WHERE "CompanyId" = {companyId} ORDER BY "Id" FOR UPDATE""")
					.ToListAsync(cancellationToken);
				var row = await Settings(companyId).AsTracking().SingleOrDefaultAsync(cancellationToken);
				if ((row == null ? "" : WorkOrderRules.Version(row.LatestUpdate)) != (request.Version?.Trim() ?? "")) return (new(NotificationSettingsOutcome.SettingsChanged), false);
				var url = portalUrl ?? row?.PortalUrl;
				if (url == null)
				{
					var refused = channels.Where(c => c.EmailOn).ToDictionary(c => $"Channels.{c.EventId}.EmailOn",
						_ => new[] { "Email cannot be turned on: the portal's address, which its links need, is not known." });
					if (refused.Count > 0) return (new(NotificationSettingsOutcome.Invalid, refused), false);
				}
				if (row == null)
				{
					row = new NotificationSettings { CompanyId = companyId };
					repository.Create(row);
				}
				row.PortalUrl = url;
				// Always changed, so that a change of the people alone also gives a new version.
				row.ChangedDate = time.GetUtcNow().UtcDateTime;
				row.ChangedByUserId = userId;

				var rules = await repository.GetQueryable<NotificationRule>(r => r.CompanyId == companyId).AsTracking().ToListAsync(cancellationToken);
				foreach (var eventId in Enumerable.Range(1, NotificationEvent.Max).Select(i => (short)i))
				{
					var channel = channels.FirstOrDefault(c => c.EventId == eventId);
					var bell = channel?.BellOn ?? false;
					var email = channel?.EmailOn ?? false;
					var rule = rules.FirstOrDefault(r => r.EventId == eventId);
					if (rule == null)
					{
						if (!bell && !email) continue;
						rule = new NotificationRule { CompanyId = companyId, EventId = eventId };
						repository.Create(rule);
					}
					var turnedOn = !rule.BellOn && !rule.EmailOn && (bell || email);
					rule.BellOn = bell;
					rule.EmailOn = email;
					if (!turnedOn) continue;
					rule.NextCheckDate = null;
					// What is due or silent now is told once more, together.
					if (eventId is NotificationEvent.Maintenance or NotificationEvent.Silent)
						await repository.GetQueryable<NotificationState>(s => s.CompanyId == companyId && s.EventId == eventId).ExecuteDeleteAsync(cancellationToken);
					// No older crossing is told.
					if (eventId == NotificationEvent.Geofence)
						rule.LastGeofenceEventId = await repository.GetQueryable<FleetGeofenceEvent>(e => e.CompanyId == companyId).MaxAsync(e => (int?)e.Id, cancellationToken) ?? 0;
				}

				await repository.GetQueryable<NotificationRulePerson>(p => p.CompanyId == companyId).ExecuteDeleteAsync(cancellationToken);
				foreach (var (eventId, ids) in chosen)
				{
					foreach (var id in ids) repository.Create(new NotificationRulePerson { CompanyId = companyId, EventId = eventId, UserId = id });
				}
				await repository.SaveAsync(cancellationToken);
				return (new(NotificationSettingsOutcome.Done), true);
			}, cancellationToken);
		}
	}
}
