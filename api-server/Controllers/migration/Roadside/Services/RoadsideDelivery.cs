using System.Globalization;
using System.Net;
using api_server.AuditLogs;
using api_server.CompanySettings;
using api_server.FleetManagement;
using api_server.ScheduledReports;
using api_server.Services.Notifications;
using db_model.Assets;
using db_model.Companies;
using db_model.Roadside;
using db_model.ScheduledReports;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.notifications_contracts;
using exs.notifications_model.Outbox;
using exs.notifications_service.Interfaces;
using exs.notifications_service.Sender;
using Microsoft.EntityFrameworkCore;

namespace api_server.Roadside
{
	/// <summary>
	/// Sends the emails of the roadside notices and copies their results from the outbox, as ReportDelivery does for scheduled reports. An email is sent
	/// again only when it is certain that nothing was sent; one that could not be sent within an hour after its notice was due is given up.
	/// </summary>
	public sealed class RoadsideDelivery(IRepository repository, IServiceProvider services, ICompanySettingsService companySettings, TimeProvider time)
	{
		private const int Batch = 100;
		/// <summary>An email expires some time after it enters the outbox, so only so many of ours wait there.</summary>
		private const int MaxPending = 200;
		private const string RefPrefix = "rs-";
		private static readonly TimeSpan SendLimit = TimeSpan.FromMinutes(60);
		/// <summary>An accepted email whose result never arrives is left as it is after a week.</summary>
		private static readonly TimeSpan ResultLimit = TimeSpan.FromDays(7);
		private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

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
			var old = repository.GetQueryable<RoadsideNotice>(n => n.DueDate < before);
			await repository.GetQueryable<RoadsideNoticeEmail>(e => e.EmailStatusId == ReportEmailStatus.Waiting && old.Any(n => n.Id == e.NoticeId))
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
					SELECT "Id" AS "Value" FROM roadside_notice_email
					WHERE "EmailStatusId" = {ReportEmailStatus.Waiting} AND ("NextAttempt" IS NULL OR "NextAttempt" <= {now})
					ORDER BY "Id" LIMIT {take} FOR UPDATE SKIP LOCKED
					""").ToListAsync(cancellationToken);
				if (ids.Count == 0) return;

				var emails = await repository.GetQueryable<RoadsideNoticeEmail>(e => ids.Contains(e.Id)).AsTracking().ToListAsync(cancellationToken);
				var noticeIds = emails.Select(e => e.NoticeId).Distinct().ToList();
				var notices = await repository.GetQueryable<RoadsideNotice>(n => noticeIds.Contains(n.Id)).AsNoTracking().ToDictionaryAsync(n => n.Id, cancellationToken);
				var eventIds = notices.Values.Select(n => n.EventId).Distinct().ToList();
				var events = await repository.GetQueryable<RoadsideEvent>(e => eventIds.Contains(e.Id)).AsNoTracking().ToDictionaryAsync(e => e.Id, cancellationToken);
				var assetIds = events.Values.Select(e => e.CompanyAssetId).Distinct().ToList();
				var assets = await repository.GetQueryable<CompanyAsset>(a => assetIds.Contains(a.Id)).AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.AssetCode, cancellationToken);
				var userIds = emails.Select(e => e.UserId).Distinct().ToList();
				var companyIds = notices.Values.Select(n => n.CompanyId).Distinct().ToList();
				var users = await repository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking()
					.Select(u => new { u.Id, u.Email, u.DisplayName, u.StatusId }).ToDictionaryAsync(u => u.Id, cancellationToken);
				var members = (await repository.GetQueryable<User2Company>(m => companyIds.Contains(m.CompanyId) && userIds.Contains(m.UserId)
						&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AsNoTracking()
					.Select(m => new { m.CompanyId, m.UserId }).ToListAsync(cancellationToken)).Select(m => (m.CompanyId, m.UserId)).ToHashSet();
				var portals = await repository.GetQueryable<RoadsideSettings>(s => companyIds.Contains(s.CompanyId)).AsNoTracking()
					.ToDictionaryAsync(s => s.CompanyId, s => s.PortalUrl, cancellationToken);
				var zones = new Dictionary<int, TimeZoneInfo>();
				foreach (var companyId in companyIds) zones[companyId] = AuditLogRules.ZoneOf(await companySettings.GetTimeZoneIdAsync(companyId, cancellationToken));

				foreach (var email in emails)
				{
					var notice = notices[email.NoticeId];
					var user = users[email.UserId];
					var address = user.Email?.Trim();
					email.NextAttempt = null;
					if (user.StatusId != UserStatus.Active || !members.Contains((notice.CompanyId, email.UserId)))
					{
						email.EmailStatusId = ReportEmailStatus.Canceled;
						email.Problem = "No longer a member of the company.";
						continue;
					}
					// A reminder that waited for email, or for another try, must not follow an answered event.
					if (notice.KindId == RoadsideNoticeKind.Reminder && events[notice.EventId].StatusId != RoadsideStatus.Active)
					{
						email.EmailStatusId = ReportEmailStatus.Canceled;
						email.Problem = "The event is no longer waiting.";
						continue;
					}
					if (!UserEmailDestinationResolver.IsBareAddress(address))
					{
						Fail(email, "No email address");
						continue;
					}
					if (portals.GetValueOrDefault(notice.CompanyId) is not { } portal)
					{
						Fail(email, "The portal's address is not known.");
						continue;
					}
					var row = events[notice.EventId];
					var (subject, text, html) = Email(notice.KindId, row, assets.GetValueOrDefault(row.CompanyAssetId, ""), zones[notice.CompanyId], portal, now);
					var emailRef = RefPrefix + Guid.NewGuid().ToString("N");
					try
					{
						sender.CreateEmail(repository, new EmailMessage
						{
							To = address!, ToName = IncidentRules.Line(user.DisplayName), Subject = subject, Text = text, Html = html, Ref = emailRef,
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
						Fail(email, "The address cannot be used.");
					}
				}
				// One save: the emails and the states.
				await repository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
		}

		private static void Fail(RoadsideNoticeEmail email, string reason)
		{
			email.EmailStatusId = ReportEmailStatus.Failed;
			email.Problem = reason;
		}

		/// <summary>Number, asset, type, place, time and a link; no phone number and no notes.</summary>
		internal static (string Subject, string Text, string Html) Email(short kind, RoadsideEvent row, string asset, TimeZoneInfo zone, string portal, DateTime now)
		{
			var number = $"RS-{row.Number}";
			var type = RoadsideType.Names[row.TypeId - 1];
			var minutes = Math.Max(0, (int)(now - row.CreationDate).TotalMinutes);
			var lead = kind == RoadsideNoticeKind.Reminder
				? $"This roadside event has waited {minutes} {(minutes == 1 ? "minute" : "minutes")} and is not acknowledged."
				: "A roadside event was entered.";
			var subject = IncidentRules.Line(kind == RoadsideNoticeKind.Reminder ? $"Reminder: {number} is not acknowledged ({asset}, {type})" : $"Roadside {number}: {type}, {asset}")!;
			var started = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(row.CreationDate, DateTimeKind.Utc), zone).ToString("MMM d, yyyy, h:mm tt", English);
			var link = $"{portal}/roadside/events?event={row.Id.ToString(CultureInfo.InvariantCulture)}";
			(string Name, string Value)[] facts =
				[("Number", number), ("Asset", IncidentRules.Line(asset) ?? ""), ("Type", type), ("Location", IncidentRules.Line(row.Location) ?? ""), ("Time", $"{started} ({zone.Id})")];

			var text = $"{lead}\n\n" + string.Concat(facts.Select(f => $"{f.Name}: {f.Value}\n")) + $"\nSign in to open the event: {link}\n";
			var html = $"<div style=\"font-family:Arial,sans-serif;font-size:14px;line-height:1.6\"><p>{WebUtility.HtmlEncode(lead)}</p><p>"
				+ string.Join("<br>", facts.Select(f => $"<strong>{WebUtility.HtmlEncode(f.Name)}:</strong> {WebUtility.HtmlEncode(f.Value)}"))
				+ $"</p><p><a href=\"{WebUtility.HtmlEncode(link)}\">Sign in to open the event</a></p></div>";
			return (subject, text, html);
		}

		private async Task CopyResultsAsync(CancellationToken cancellationToken)
		{
			var oldest = time.GetUtcNow().UtcDateTime - ResultLimit;
			var unfinished = await repository.GetQueryable<RoadsideNoticeEmail>(e => e.EmailStatusId == ReportEmailStatus.Sending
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
						// Only plain reasons: the mail server's text may hold an address. notSent: certain that nothing went out.
						(status, problem, notSent) = mail.State switch
						{
							OutboxState.Pending => (ReportEmailStatus.Sending, (string?)null, false),
							OutboxState.Submitted => (ReportEmailStatus.Accepted, null, false),
							OutboxState.Completed when mail.ResultStatus == ResultStatuses.Sent => (ReportEmailStatus.Sent, null, false),
							OutboxState.Completed when mail.ErrorKind == ErrorKinds.DestinationInvalid => (ReportEmailStatus.Failed, "The address does not accept email.", false),
							OutboxState.Completed when mail.ResultStatus is ResultStatuses.Failed or ResultStatuses.Expired => (ReportEmailStatus.Failed, "The email could not be delivered.", true),
							OutboxState.Rejected => (ReportEmailStatus.Failed, "The email service refused the message.", true),
							OutboxState.Expired => (ReportEmailStatus.Failed, "The message could not be sent in time.", true),
							_ => (ReportEmailStatus.Failed, "The result is not known.", false),
						};
					}
					if (status == e.EmailStatusId) continue;
					DateTime? next = null;
					if (notSent && e.Attempts <= ScheduledReportLimits.Retries)
					{
						status = ReportEmailStatus.Waiting;
						next = time.GetUtcNow().UtcDateTime + ReportDelivery.RetryAfter(e.Attempts);
					}
					// Only from the email that was read, so two servers cannot set it back.
					await repository.GetQueryable<RoadsideNoticeEmail>(x => x.Id == e.Id && x.EmailStatusId == e.EmailStatusId && x.EmailRef == e.EmailRef)
						.ExecuteUpdateAsync(set => set.SetProperty(x => x.EmailStatusId, status).SetProperty(x => x.Problem, problem).SetProperty(x => x.NextAttempt, next),
							cancellationToken);
				}
			}
		}
	}
}
