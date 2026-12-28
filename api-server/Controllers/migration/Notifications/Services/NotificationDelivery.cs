using api_server.DemoAccounts;
using db_model.Inventory;
using System.Globalization;
using System.Net;
using api_server.CustomerNotices;
using api_server.FleetManagement;
using api_server.OutboxResults;
using api_server.ScheduledReports;
using api_server.Services.Notifications;
using db_model.Notifications;
using db_model.ScheduledReports;
using db_model.SupportCases;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.notifications_contracts;
using exs.notifications_model.Outbox;
using exs.notifications_service.Interfaces;
using exs.notifications_service.Sender;
using Microsoft.EntityFrameworkCore;

namespace api_server.Notifications
{
	/// <summary>
	/// Sends the emails of event notices and case reminders and copies their results from the outbox, as RoadsideDelivery does. An email is sent again only
	/// when it is certain that nothing was sent; one that could not be sent within an hour is given up. Names, texts and addresses are never logged.
	/// </summary>
	public sealed class NotificationDelivery(IRepository repository, IServiceProvider services, TimeProvider time)
	{
		private const int Batch = 100;
		/// <summary>An email expires some time after it enters the outbox, so only so many of ours wait there.</summary>
		private const int MaxPending = 200;
		private const string RefPrefix = "nt-";
		private static readonly TimeSpan SendLimit = TimeSpan.FromMinutes(60);
		/// <summary>An accepted email whose result never arrives is left as it is after a week.</summary>
		private static readonly TimeSpan ResultLimit = TimeSpan.FromDays(7);

		public async Task RunAsync(CancellationToken cancellationToken)
		{
			await CopyResultsAsync(cancellationToken);
			await GiveUpAsync(cancellationToken);
			// Without the writer email is off: the emails wait, until they are too old.
			if (services.GetService<EmailOutboxWriter>() != null) await SendAsync(services.GetRequiredService<INotificationSender>(), cancellationToken);
		}

		private async Task GiveUpAsync(CancellationToken cancellationToken)
		{
			var before = time.GetUtcNow().UtcDateTime - SendLimit;
			await repository.GetQueryable<NotificationEmail>(e => e.EmailStatusId == ReportEmailStatus.Waiting && e.CreationDate < before)
				.ExecuteUpdateAsync(set => set.SetProperty(e => e.EmailStatusId, ReportEmailStatus.Failed).SetProperty(e => e.Problem, "The email could not be sent in time."),
					cancellationToken);
		}

		private async Task SendAsync(INotificationSender sender, CancellationToken cancellationToken)
		{
			var pending = await repository.GetQueryable<OutboxMessage>(o => o.Channel == Channels.Email && o.State == OutboxState.Pending && o.Ref!.StartsWith(RefPrefix))
				.AsNoTracking().CountAsync(cancellationToken);
			var take = Math.Min(Batch, MaxPending - pending);
			if (take <= 0) return;

			var db = repository.DbContext;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var now = time.GetUtcNow().UtcDateTime;
				var ids = await db.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM notification_email
					WHERE "EmailStatusId" = {ReportEmailStatus.Waiting} AND ("NextAttempt" IS NULL OR "NextAttempt" <= {now})
					ORDER BY "Id" LIMIT {take} FOR UPDATE SKIP LOCKED
					""").ToListAsync(cancellationToken);
				if (ids.Count == 0) return;

				var emails = await repository.GetQueryable<NotificationEmail>(e => ids.Contains(e.Id)).AsTracking().ToListAsync(cancellationToken);
				// The companies of the batch that are demos: of the notices, and of the cases of the reminders.
				var sentNotices = emails.Where(e => e.NoticeId != null).Select(e => e.NoticeId!.Value).ToList();
				var sentReminders = emails.Where(e => e.NoticeId == null).Select(e => e.ReminderId!.Value).ToList();
				var reminders = repository.GetQueryable<SupportCaseReminder>(r => sentReminders.Contains(r.Id));
				var batchCompanies = await repository.GetQueryable<CompanyNotice>(n => sentNotices.Contains(n.Id)).Select(n => n.CompanyId)
					.Union(repository.GetQueryable<SupportCase>(c => reminders.Any(r => r.CaseId == c.Id)).Select(c => c.CompanyId)).ToListAsync(cancellationToken);
				var demos = await DemoCompanies.AmongAsync(repository, batchCompanies, cancellationToken);
				foreach (var email in emails)
				{
					email.NextAttempt = null;
					var message = email.NoticeId is { } noticeId
						? await NoticeAsync(noticeId, email.UserId!.Value, demos, cancellationToken)
						: await ReminderAsync(email.ReminderId!.Value, now, demos, cancellationToken);
					if (message.Status is { } status)
					{
						email.EmailStatusId = status;
						email.Problem = message.Problem;
						continue;
					}
					var emailRef = RefPrefix + Guid.NewGuid().ToString("N");
					try
					{
						sender.CreateEmail(repository, new EmailMessage
						{
							To = message.To!, ToName = IncidentRules.Line(message.Name), Subject = NoticeText.Line(message.Subject!), Text = message.Text!, Html = message.Html!,
							Ref = emailRef,
						});
						email.EmailStatusId = ReportEmailStatus.Sending;
						email.EmailRef = emailRef;
						email.EmailDate = now;
						email.Attempts++;
						email.Problem = null;
					}
					// One bad address fails that person only. Refused before anything was added.
					catch (ArgumentException)
					{
						email.EmailStatusId = ReportEmailStatus.Failed;
						email.Problem = "The address cannot be used.";
					}
				}
				// One save: the emails and the states.
				await repository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
		}

		/// <summary>What to send, or with <see cref="Status"/> why nothing is sent.</summary>
		private sealed record Message(string? To = null, string? Name = null, string? Subject = null, string? Text = null, string? Html = null, short? Status = null,
			string? Problem = null);

		private static Message Canceled(string why) => new(Status: ReportEmailStatus.Canceled, Problem: why);
		private static Message Failed(string why) => new(Status: ReportEmailStatus.Failed, Problem: why);

		/// <summary>Checked again now: the person is still an active member and the event's email is still on.</summary>
		private async Task<Message> NoticeAsync(int noticeId, int userId, HashSet<int> demos, CancellationToken cancellationToken)
		{
			var notice = await repository.GetQueryable<CompanyNotice>(n => n.Id == noticeId).AsNoTracking().SingleAsync(cancellationToken);
			if (demos.Contains(notice.CompanyId)) return Canceled(DemoCompanies.NothingSent);
			if ((await NoticeWriter.PeopleAsync(repository, notice.CompanyId, [userId], cancellationToken)).Count == 0)
				return Canceled("No longer a member of the company.");
			string? linkBase = null;
			if (notice.EventId == NotificationEvent.CheckoutReminder)
			{
				// A check-out reminder has no rule: it goes while something of it is still out.
				var linked = repository.GetQueryable<StockCheckoutNotice>(l => l.NoticeId == noticeId);
				var open = repository.GetQueryable<StockCheckout>(c => c.CompanyId == notice.CompanyId && c.ReturnedDate == null && linked.Any(l => l.CheckoutId == c.Id));
				if (!await open.AnyAsync(cancellationToken)) return Canceled("Everything of this reminder was returned.");
				linkBase = await repository.GetQueryable<StockCheckoutReminder>(r => r.CompanyId == notice.CompanyId && r.PortalUrl != null && linked.Any(l => l.CheckoutId == r.CheckoutId))
					.AsNoTracking().OrderByDescending(r => r.LatestUpdate).Select(r => r.PortalUrl).FirstOrDefaultAsync(cancellationToken);
			}
			else if ((await NoticeWriter.RuleAsync(repository, notice.CompanyId, notice.EventId, cancellationToken))?.EmailOn != true)
				return Canceled("Email for this event is off.");
			var user = await repository.GetQueryable<User>(u => u.Id == userId).AsNoTracking().Select(u => new { u.Email, u.DisplayName }).SingleAsync(cancellationToken);
			var address = user.Email?.Trim();
			if (!UserEmailDestinationResolver.IsBareAddress(address)) return Failed("No email address");
			var portal = notice.EventId == NotificationEvent.CheckoutReminder ? linkBase
				: await repository.GetQueryable<NotificationSettings>(s => s.CompanyId == notice.CompanyId).AsNoTracking().Select(s => s.PortalUrl)
					.SingleOrDefaultAsync(cancellationToken);
			if (portal == null) return Failed("The portal's address is not known.");
			var (text, html) = NoticeText.Email(notice.Title, notice.Body, portal);
			return new Message(address, user.DisplayName, notice.Title, text, html);
		}

		/// <summary>Checked again now: the reminder is on and the case still waits for the customer. Only the case's contact gets it.</summary>
		private async Task<Message> ReminderAsync(int reminderId, DateTime now, HashSet<int> demos, CancellationToken cancellationToken)
		{
			if ((await CaseReminders.WaitingAsync(repository, reminderId, cancellationToken)).Count == 0) return Canceled("The case no longer waits for the customer.");
			var reminder = await repository.GetQueryable<SupportCaseReminder>(r => r.Id == reminderId).AsNoTracking().SingleAsync(cancellationToken);
			var item = await repository.GetQueryable<SupportCase>(c => c.Id == reminder.CaseId).AsNoTracking().SingleAsync(cancellationToken);
			if (demos.Contains(item.CompanyId)) return Canceled(DemoCompanies.NothingSent);
			var address = item.Email.Trim();
			if (!UserEmailDestinationResolver.IsBareAddress(address)) return Failed("No email address");
			if (reminder.PortalUrl == null) return Failed("The portal's address is not known.");

			var values = await CaseReminders.ValuesAsync(repository, item, now, cancellationToken);
			var subject = NoticeText.Line(CaseReminders.Fill(reminder.Subject, values));
			var body = CaseReminders.Fill(reminder.Text, values);
			var link = $"{reminder.PortalUrl}/support-training/cases?case={item.Number.ToString(CultureInfo.InvariantCulture)}";
			var text = $"{body}\n\nOpen the case: {link}\n";
			var html = "<div style=\"font-family:Arial,sans-serif;font-size:14px;line-height:1.6\"><p>" + WebUtility.HtmlEncode(body).Replace("\n", "<br>")
				+ $"</p><p><a href=\"{WebUtility.HtmlEncode(link)}\">Open the case</a></p></div>";
			return new Message(address, item.ContactName, subject, text, html);
		}

		private async Task CopyResultsAsync(CancellationToken cancellationToken)
		{
			var oldest = time.GetUtcNow().UtcDateTime - ResultLimit;
			var unfinished = await repository.GetQueryable<NotificationEmail>(e => e.EmailStatusId == ReportEmailStatus.Sending
					|| (e.EmailStatusId == ReportEmailStatus.Accepted && e.EmailDate > oldest))
				.AsNoTracking().OrderBy(e => e.Id).Select(e => new { e.Id, e.EmailStatusId, e.EmailRef, e.Attempts }).ToListAsync(cancellationToken);

			foreach (var part in unfinished.Chunk(500))
			{
				var refs = part.Select(e => e.EmailRef).ToList();
				var mails = await repository.GetQueryable<OutboxMessage>(o => o.Channel == Channels.Email && refs.Contains(o.Ref)).AsNoTracking()
					.Select(o => new { o.Ref, o.State, o.ResultStatus, o.ErrorKind }).ToListAsync(cancellationToken);
				var byRef = mails.ToDictionary(m => m.Ref!);
				foreach (var e in part)
				{
					short status;
					string? problem = null;
					var notSent = false;
					if (!byRef.TryGetValue(e.EmailRef!, out var mail))
					{
						// Finished rows are pruned after a while. Unknown is never sent again.
						if (e.EmailStatusId == ReportEmailStatus.Accepted) continue;
						(status, problem) = (ReportEmailStatus.Failed, "The result is not known.");
					}
					else
					{
						(status, problem, notSent) = OutboxResultMapping.Of(mail.State, mail.ResultStatus, mail.ErrorKind);
					}
					if (status == e.EmailStatusId) continue;
					DateTime? next = null;
					if (notSent && e.Attempts <= ScheduledReportLimits.Retries)
					{
						status = ReportEmailStatus.Waiting;
						next = time.GetUtcNow().UtcDateTime + ReportDelivery.RetryAfter(e.Attempts);
					}
					// Only from the email that was read, so two servers cannot set it back.
					await repository.GetQueryable<NotificationEmail>(x => x.Id == e.Id && x.EmailStatusId == e.EmailStatusId && x.EmailRef == e.EmailRef)
						.ExecuteUpdateAsync(set => set.SetProperty(x => x.EmailStatusId, status).SetProperty(x => x.Problem, problem).SetProperty(x => x.NextAttempt, next),
							cancellationToken);
				}
			}
		}
	}
}
