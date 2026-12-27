using db_model.Companies;
using db_model.Roadside;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Roadside
{
	/// <summary>What is to be told about an event, and the worker's work on it that does not concern email.</summary>
	internal static class RoadsideNotices
	{
		/// <summary>
		/// Adds the notices of a new event as the company's settings are now; the caller saves them in the event's transaction. True when one was added.
		/// </summary>
		public static async Task<bool> AddAsync(IRepository repository, RoadsideEvent row, CancellationToken cancellationToken)
		{
			var settings = await repository.GetQueryable<RoadsideSettings>(s => s.CompanyId == row.CompanyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (settings == null) return false;
			if (settings.NotifyOn) Add(RoadsideNoticeKind.Created, row.CreationDate);
			if (settings.RemindOn) Add(RoadsideNoticeKind.Reminder, row.CreationDate.AddMinutes(settings.RemindMinutes));
			return settings.NotifyOn || settings.RemindOn;

			void Add(short kind, DateTime due) => repository.Create(new RoadsideNotice
			{
				EventId = row.Id, CompanyId = row.CompanyId, KindId = kind, DueDate = due, StatusId = RoadsideNoticeStatus.Waiting,
			});
		}

		public static Task<List<int>> DueAsync(IRepository repository, DateTime now, int take, CancellationToken cancellationToken) =>
			repository.GetQueryable<RoadsideNotice>(n => n.StatusId == RoadsideNoticeStatus.Waiting && n.DueDate <= now)
				.AsNoTracking().OrderBy(n => n.DueDate).ThenBy(n => n.Id).Take(take).Select(n => n.Id).ToListAsync(cancellationToken);

		/// <summary>
		/// One due notice in its own transaction: the event is locked first, as in the steps, then the notice; a row that somebody else holds is left for
		/// the next pass. The emails and the notice's new state are saved together, so there is at most one email per event, kind and person.
		/// </summary>
		public static async Task HandleAsync(IRepository repository, int noticeId, TimeProvider time, CancellationToken cancellationToken)
		{
			var db = repository.DbContext;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var events = await db.Database.SqlQuery<int>($"""
					SELECT e."Id" AS "Value" FROM roadside_event e
					WHERE e."Id" = (SELECT n."EventId" FROM roadside_notice n WHERE n."Id" = {noticeId})
					FOR UPDATE SKIP LOCKED
					""").ToListAsync(cancellationToken);
				if (events.Count == 0) return;
				var locked = await db.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM roadside_notice WHERE "Id" = {noticeId} AND "StatusId" = {RoadsideNoticeStatus.Waiting} FOR UPDATE SKIP LOCKED
					""").ToListAsync(cancellationToken);
				if (locked.Count == 0) return;

				var notice = await repository.GetQueryable<RoadsideNotice>(n => n.Id == noticeId).AsTracking().SingleAsync(cancellationToken);
				if (notice.DueDate > time.GetUtcNow().UtcDateTime) return;
				var eventId = events[0];
				var status = await repository.GetQueryable<RoadsideEvent>(e => e.Id == eventId).AsNoTracking().Select(e => e.StatusId).SingleAsync(cancellationToken);
				var settings = await repository.GetQueryable<RoadsideSettings>(s => s.CompanyId == notice.CompanyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
				var isReminder = notice.KindId == RoadsideNoticeKind.Reminder;
				var wanted = settings != null && (isReminder ? settings.RemindOn && status == RoadsideStatus.Active : settings.NotifyOn);
				if (wanted)
				{
					foreach (var userId in await PeopleAsync(repository, notice.CompanyId, notice.KindId, cancellationToken))
					{
						repository.Create(new RoadsideNoticeEmail { NoticeId = notice.Id, UserId = userId, EmailStatusId = db_model.ScheduledReports.ReportEmailStatus.Waiting });
					}
				}
				notice.StatusId = wanted ? RoadsideNoticeStatus.Handled : RoadsideNoticeStatus.Canceled;
				await repository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
		}

		/// <summary>The chosen people of a kind who are still active members.</summary>
		private static Task<List<int>> PeopleAsync(IRepository repository, int companyId, short kind, CancellationToken cancellationToken)
		{
			var members = repository.GetQueryable<User2Company>(m => m.CompanyId == companyId
				&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany));
			var users = repository.GetQueryable<User>(u => u.StatusId == UserStatus.Active);
			return repository.GetQueryable<RoadsideSettingsPerson>(p => p.CompanyId == companyId && p.KindId == kind
					&& members.Any(m => m.UserId == p.UserId) && users.Any(u => u.Id == p.UserId))
				.AsNoTracking().OrderBy(p => p.UserId).Select(p => p.UserId).ToListAsync(cancellationToken);
		}
	}
}
