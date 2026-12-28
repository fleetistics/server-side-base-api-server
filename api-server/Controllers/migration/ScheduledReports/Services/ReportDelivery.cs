using api_server.DemoAccounts;
using System.Globalization;
using System.Net;
using api_server.FleetManagement;
using api_server.Services.Notifications;
using db_model.Companies;
using db_model.ScheduledReports;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.notifications_contracts;
using exs.notifications_model.Outbox;
using exs.notifications_service.Interfaces;
using exs.notifications_service.Sender;
using Microsoft.EntityFrameworkCore;

namespace api_server.ScheduledReports
{
	/// <summary>
	/// Delivers finished runs: an email with a link to each recipient, and the results copied from the outbox (as IncidentSharesService.RefreshAsync does). Nothing
	/// else knows about email, so another way of delivery would replace this class alone. An email is sent again only when it is certain that nothing was sent.
	/// </summary>
	public sealed class ReportDelivery(IRepository repository, IServiceProvider services, TimeProvider time)
	{
		private const int Batch = 100;
		/// <summary>An email expires some time after it enters the outbox, so only so many of ours wait there.</summary>
		private const int MaxPending = 200;
		private const string RefPrefix = "sr-";
		private static readonly TimeSpan EmailOffLimit = TimeSpan.FromHours(24);
		/// <summary>An accepted email whose result never arrives is left as it is after a week.</summary>
		private static readonly TimeSpan ResultLimit = TimeSpan.FromDays(7);
		private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

		public static TimeSpan RetryAfter(int attempt) => TimeSpan.FromMinutes(attempt switch { <= 1 => 1, 2 => 5, _ => 15 });

		public async Task RunAsync(CancellationToken cancellationToken)
		{
			await CopyResultsAsync(cancellationToken);
			// Without the writer email is off: the recipients wait, for a day.
			if (services.GetService<EmailOutboxWriter>() != null) await SendAsync(services.GetRequiredService<INotificationSender>(), cancellationToken);
			else await GiveUpAsync(cancellationToken);
			await CloseAsync(cancellationToken);
		}

		private async Task GiveUpAsync(CancellationToken cancellationToken)
		{
			var before = time.GetUtcNow().UtcDateTime - EmailOffLimit;
			var old = repository.GetQueryable<ReportRun>(r => r.StatusId == ReportRunStatus.Delivering && r.FinishedDate < before);
			await repository.GetQueryable<ReportRunRecipient>(r => r.EmailStatusId == ReportEmailStatus.Waiting && old.Any(run => run.Id == r.RunId))
				.ExecuteUpdateAsync(set => set.SetProperty(r => r.EmailStatusId, ReportEmailStatus.Failed).SetProperty(r => r.Problem, "Email is turned off."), cancellationToken);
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
					SELECT p."Id" AS "Value" FROM report_run_recipient p JOIN report_run r ON r."Id" = p."RunId"
					WHERE p."EmailStatusId" = {ReportEmailStatus.Waiting} AND (p."NextAttempt" IS NULL OR p."NextAttempt" <= {now}) AND r."StatusId" = {ReportRunStatus.Delivering}
					ORDER BY p."Id" LIMIT {take} FOR UPDATE OF p SKIP LOCKED
					""").ToListAsync(cancellationToken);
				if (ids.Count == 0) return;

				var recipients = await repository.GetQueryable<ReportRunRecipient>(r => ids.Contains(r.Id)).ToListAsync(cancellationToken);
				var runIds = recipients.Select(r => r.RunId).Distinct().ToList();
				var userIds = recipients.Select(r => r.UserId).Distinct().ToList();
				var companyIds = recipients.Select(r => r.CompanyId).Distinct().ToList();
				var runs = await repository.GetQueryable<ReportRun>(r => runIds.Contains(r.Id)).AsNoTracking().ToDictionaryAsync(r => r.Id, cancellationToken);
				var users = await repository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking()
					.Select(u => new { u.Id, u.Email, u.DisplayName, u.StatusId }).ToDictionaryAsync(u => u.Id, cancellationToken);
				var companies = await repository.GetQueryable<Company>(c => companyIds.Contains(c.Id)).AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
				var members = (await repository.GetQueryable<User2Company>(m => companyIds.Contains(m.CompanyId) && userIds.Contains(m.UserId)
						&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AsNoTracking()
					.Select(m => new { m.CompanyId, m.UserId }).ToListAsync(cancellationToken)).Select(m => (m.CompanyId, m.UserId)).ToHashSet();

				var demos = await DemoCompanies.AmongAsync(repository, companyIds, cancellationToken);
				foreach (var recipient in recipients)
				{
					var user = users[recipient.UserId];
					var address = user.Email?.Trim();
					recipient.NextAttempt = null;
					if (demos.Contains(recipient.CompanyId))
					{
						recipient.EmailStatusId = ReportEmailStatus.Canceled;
						recipient.Problem = DemoCompanies.NothingSent;
						continue;
					}
					if (user.StatusId != UserStatus.Active || !members.Contains((recipient.CompanyId, recipient.UserId)))
					{
						recipient.EmailStatusId = ReportEmailStatus.Canceled;
						recipient.Problem = "No longer a member of the company.";
						continue;
					}
					if (!UserEmailDestinationResolver.IsBareAddress(address))
					{
						Fail(recipient, "No email address");
						continue;
					}
					var run = runs[recipient.RunId];
					var (subject, text, html) = Email(run, companies.GetValueOrDefault(recipient.CompanyId, ""));
					var emailRef = RefPrefix + Guid.NewGuid().ToString("N");
					try
					{
						sender.CreateEmail(repository, new EmailMessage
						{
							To = address!, ToName = IncidentRules.Line(user.DisplayName), Subject = subject, Text = text, Html = html, Ref = emailRef,
						});
						recipient.EmailStatusId = ReportEmailStatus.Sending;
						recipient.EmailRef = emailRef;
						recipient.EmailDate = now;
						recipient.Attempts++;
						recipient.Problem = null;
					}
					// One bad address fails that person only. Refused before anything was added.
					catch (ArgumentException)
					{
						Fail(recipient, "The address cannot be used.");
					}
				}
				// One save: the emails and the states.
				await repository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
		}

		private static void Fail(ReportRunRecipient recipient, string reason)
		{
			recipient.EmailStatusId = ReportEmailStatus.Failed;
			recipient.Problem = reason;
		}

		/// <summary>No report data: what, for whom, which days, how many rows and where to get it.</summary>
		private static (string Subject, string Text, string Html) Email(ReportRun run, string company)
		{
			var zone = ReportTimes.Zone(run.ZoneId);
			var period = run.FromDate is { } from && run.ToDate is { } to && run.PeriodId is { } id
				? $"{ReportPeriod.Names[id - 1]}: {Days(from, to)}"
				: $"As of {ReportTimes.LocalOf(run.PlannedTime, zone).ToString("MMM d, yyyy, h:mm tt", English)} ({run.ZoneId})";
			var subject = IncidentRules.Line($"{run.ReportName}: {period}")!;
			var rows = (run.RowCount ?? 0).ToString("N0", English);
			var link = $"{run.PortalUrl}/reports/scheduled?run={run.Id.ToString(CultureInfo.InvariantCulture)}";
			(string Name, string Value)[] facts = [("Report", run.ReportName), ("Company", IncidentRules.Line(company) ?? ""), ("Period", period), ("Rows", rows)];

			var text = string.Concat(facts.Select(f => $"{f.Name}: {f.Value}\n")) + $"\nSign in to download the report: {link}\n";
			var html = "<div style=\"font-family:Arial,sans-serif;font-size:14px;line-height:1.6\"><p>"
				+ string.Join("<br>", facts.Select(f => $"<strong>{WebUtility.HtmlEncode(f.Name)}:</strong> {WebUtility.HtmlEncode(f.Value)}"))
				+ $"</p><p><a href=\"{WebUtility.HtmlEncode(link)}\">Sign in to download the report</a></p></div>";
			return (subject, text, html);
		}

		private static string Days(DateOnly from, DateOnly to)
		{
			if (from == to) return to.ToString("MMM d, yyyy", English);
			return $"{from.ToString(from.Year == to.Year ? "MMM d" : "MMM d, yyyy", English)} to {to.ToString("MMM d, yyyy", English)}";
		}

		private async Task CopyResultsAsync(CancellationToken cancellationToken)
		{
			var oldest = time.GetUtcNow().UtcDateTime - ResultLimit;
			var unfinished = await repository.GetQueryable<ReportRunRecipient>(r => r.EmailStatusId == ReportEmailStatus.Sending
					|| (r.EmailStatusId == ReportEmailStatus.Accepted && r.EmailDate > oldest))
				.AsNoTracking().OrderBy(r => r.Id).Select(r => new { r.Id, r.EmailStatusId, r.EmailRef, r.Attempts }).ToListAsync(cancellationToken);

			foreach (var part in unfinished.Chunk(500))
			{
				var refs = part.Select(r => r.EmailRef).ToList();
				var mails = await repository.GetQueryable<OutboxMessage>(o => o.Channel == Channels.Email && refs.Contains(o.Ref)).AsNoTracking()
					.Select(o => new { o.Ref, o.State, o.ResultStatus, o.ErrorKind }).ToListAsync(cancellationToken);
				var byRef = mails.ToDictionary(m => m.Ref!);
				foreach (var r in part)
				{
					short status;
					string? problem = null;
					var notSent = false;
					if (!byRef.TryGetValue(r.EmailRef!, out var mail))
					{
						// Finished rows are pruned after a while. Unknown is never sent again.
						if (r.EmailStatusId == ReportEmailStatus.Accepted) continue;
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
					if (status == r.EmailStatusId) continue;
					DateTime? next = null;
					if (notSent && r.Attempts <= ScheduledReportLimits.Retries)
					{
						status = ReportEmailStatus.Waiting;
						next = time.GetUtcNow().UtcDateTime + RetryAfter(r.Attempts);
					}
					// Only from the email that was read, so two servers cannot set it back.
					await repository.GetQueryable<ReportRunRecipient>(x => x.Id == r.Id && x.EmailStatusId == r.EmailStatusId && x.EmailRef == r.EmailRef)
						.ExecuteUpdateAsync(set => set.SetProperty(x => x.EmailStatusId, status).SetProperty(x => x.Problem, problem).SetProperty(x => x.NextAttempt, next),
							cancellationToken);
				}
			}
		}

		/// <summary>A run is done when none of its emails is open.</summary>
		private async Task CloseAsync(CancellationToken cancellationToken)
		{
			var oldest = time.GetUtcNow().UtcDateTime - ResultLimit;
			var open = repository.GetQueryable<ReportRunRecipient>(r => r.EmailStatusId == ReportEmailStatus.Waiting || r.EmailStatusId == ReportEmailStatus.Sending
				|| (r.EmailStatusId == ReportEmailStatus.Accepted && r.EmailDate > oldest));
			await repository.GetQueryable<ReportRun>(r => r.StatusId == ReportRunStatus.Delivering && !open.Any(p => p.RunId == r.Id))
				.ExecuteUpdateAsync(set => set.SetProperty(r => r.StatusId, ReportRunStatus.Done), cancellationToken);
		}
	}
}
