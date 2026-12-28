using api_server.DemoAccounts;
using api_server.Services.Notifications;
using db_model.CustomerNotices;
using db_model.UserManagement;
using db_model.Companies;
using exs.Database.Commons.Interfaces;
using exs.notifications_contracts;
using exs.notifications_model.Outbox;
using exs.notifications_service.Interfaces;
using exs.notifications_service.Sender;
using Microsoft.EntityFrameworkCore;

namespace api_server.CustomerNotices
{
	/// <summary>
	/// Sends the emails of customer notices in the background and copies their results from the outbox, whose finished rows are deleted after a while. A scope per
	/// run; a failed run logs and tries again. Text, names and addresses are never logged.
	/// </summary>
	public sealed class CustomerNoticeEmailService(IServiceScopeFactory scopeFactory, TimeProvider time, ILogger<CustomerNoticeEmailService> logger) : BackgroundService
	{
		private static readonly TimeSpan RunInterval = TimeSpan.FromSeconds(15);
		private const int Batch = 100;
		/// <summary>An email expires some time after it enters the outbox, so only so many of ours wait there.</summary>
		private const int MaxPending = 200;
		private const string RefPrefix = "cn-";

		protected override async Task ExecuteAsync(CancellationToken stoppingToken)
		{
			while (!stoppingToken.IsCancellationRequested)
			{
				await Task.Delay(RunInterval, stoppingToken).ContinueWith(_ => { }, CancellationToken.None);
				if (stoppingToken.IsCancellationRequested) return;
				try
				{
					using var scope = scopeFactory.CreateScope();
					var services = scope.ServiceProvider;
					var repository = services.GetRequiredService<IRepository>();
					await CopyResultsAsync(repository, stoppingToken);
					// Without the writer email is off: the recipients keep waiting.
					if (services.GetService<EmailOutboxWriter>() != null) await SendAsync(repository, services.GetRequiredService<INotificationSender>(), stoppingToken);
				}
				catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
				{
					return;
				}
				catch (Exception ex)
				{
					logger.LogError("Customer notice emails: a run failed with {Error}", ex.GetType().Name);
				}
			}
		}

		private async Task SendAsync(IRepository repository, INotificationSender sender, CancellationToken cancellationToken)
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
				var ids = await db.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM customer_notice_recipient WHERE "EmailStatusId" = {NoticeEmailStatus.Waiting}
					ORDER BY "Id" LIMIT {take} FOR UPDATE SKIP LOCKED
					""").ToListAsync(cancellationToken);
				if (ids.Count == 0) return;

				var recipients = await repository.GetQueryable<CustomerNoticeRecipient>(r => ids.Contains(r.Id)).ToListAsync(cancellationToken);
				var noticeIds = recipients.Select(r => r.NoticeId).Distinct().ToList();
				var userIds = recipients.Select(r => r.UserId).Distinct().ToList();
				var companyIds = recipients.Select(r => r.CompanyId).Distinct().ToList();
				var notices = await repository.GetQueryable<CustomerNotice>(n => noticeIds.Contains(n.Id)).AsNoTracking().ToDictionaryAsync(n => n.Id, cancellationToken);
				var users = await repository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking()
					.Select(u => new { u.Id, u.Email, u.DisplayName, u.StatusId }).ToDictionaryAsync(u => u.Id, cancellationToken);
				var companies = await repository.GetQueryable<Company>(c => companyIds.Contains(c.Id)).AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
				var now = time.GetUtcNow().UtcDateTime;

				var demos = await DemoCompanies.AmongAsync(repository, companyIds, cancellationToken);
				foreach (var recipient in recipients)
				{
					var notice = notices[recipient.NoticeId];
					if (notice.LiftedDate != null || notice.EndDate <= now || demos.Contains(recipient.CompanyId))
					{
						recipient.EmailStatusId = NoticeEmailStatus.Canceled;
						continue;
					}
					var user = users[recipient.UserId];
					var address = user.Email?.Trim();
					if (user.StatusId != UserStatus.Active) Fail(recipient, "The account is no longer active.");
					else if (!UserEmailDestinationResolver.IsBareAddress(address)) Fail(recipient, "No email address");
					else
					{
						var company = companies.GetValueOrDefault(recipient.CompanyId, "");
						var title = NoticeText.Fill(notice.Title, company, user.DisplayName);
						var (text, html) = NoticeText.Email(title, NoticeText.Fill(notice.Body, company, user.DisplayName), notice.PortalUrl);
						var emailRef = RefPrefix + Guid.NewGuid().ToString("N");
						try
						{
							sender.CreateEmail(repository, new EmailMessage
							{
								To = address!, ToName = NoticeText.Line(user.DisplayName), Subject = NoticeText.Line(title), Text = text, Html = html, Ref = emailRef,
							});
							recipient.EmailStatusId = NoticeEmailStatus.Sending;
							recipient.EmailRef = emailRef;
						}
						// One bad address fails that person only. Refused before anything was added.
						catch (ArgumentException)
						{
							Fail(recipient, "The address cannot be used.");
						}
					}
				}
				// One save: the emails and the states.
				await repository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
		}

		private static void Fail(CustomerNoticeRecipient recipient, string reason)
		{
			recipient.EmailStatusId = NoticeEmailStatus.Failed;
			recipient.Problem = reason;
		}

		// As IncidentSharesService.RefreshAsync.
		private async Task CopyResultsAsync(IRepository repository, CancellationToken cancellationToken)
		{
			// An accepted email whose result never arrives is left as it is after a week.
			var oldest = time.GetUtcNow().UtcDateTime.AddDays(-7);
			var notices = repository.GetQueryable<CustomerNotice>(n => n.CreationDate > oldest).AsNoTracking();
			var unfinished = await repository.GetQueryable<CustomerNoticeRecipient>(r => r.EmailStatusId == NoticeEmailStatus.Sending
					|| (r.EmailStatusId == NoticeEmailStatus.Accepted && notices.Any(n => n.Id == r.NoticeId)))
				.AsNoTracking().OrderBy(r => r.Id).Select(r => new { r.Id, r.EmailStatusId, r.EmailRef }).ToListAsync(cancellationToken);

			foreach (var part in unfinished.Chunk(500))
			{
				var refs = part.Select(r => r.EmailRef).ToList();
				var mails = await repository.GetQueryable<OutboxMessage>(o => o.Channel == Channels.Email && refs.Contains(o.Ref)).AsNoTracking()
					.Select(o => new { o.Ref, o.State, o.ResultStatus, o.ErrorKind }).ToListAsync(cancellationToken);
				var byRef = mails.ToDictionary(m => m.Ref!);
				var changes = new List<(int Id, short From, short To, string? Problem)>();
				foreach (var r in part)
				{
					short status;
					string? problem = null;
					if (!byRef.TryGetValue(r.EmailRef!, out var mail))
					{
						if (r.EmailStatusId == NoticeEmailStatus.Accepted) continue;
						(status, problem) = (NoticeEmailStatus.Failed, "The result is not known.");
					}
					else
					{
						// Only plain reasons: the mail server's text may hold an address.
						(status, problem) = mail.State switch
						{
							OutboxState.Pending => (NoticeEmailStatus.Sending, (string?)null),
							OutboxState.Submitted => (NoticeEmailStatus.Accepted, null),
							OutboxState.Completed when mail.ResultStatus == ResultStatuses.Sent => (NoticeEmailStatus.Sent, null),
							OutboxState.Completed when mail.ErrorKind == ErrorKinds.DestinationInvalid => (NoticeEmailStatus.Failed, "The address does not accept email."),
							OutboxState.Rejected => (NoticeEmailStatus.Failed, "The email service refused the message."),
							OutboxState.Expired => (NoticeEmailStatus.Failed, "The message could not be sent in time."),
							_ => (NoticeEmailStatus.Failed, "The email could not be delivered."),
						};
					}
					if (status != r.EmailStatusId) changes.Add((r.Id, r.EmailStatusId, status, problem));
				}
				// Only from the state that was read, and alike changes together.
				foreach (var group in changes.GroupBy(c => (c.From, c.To, c.Problem)))
				{
					var ids = group.Select(c => c.Id).ToList();
					var (from, to, problem) = group.Key;
					await repository.GetQueryable<CustomerNoticeRecipient>(r => ids.Contains(r.Id) && r.EmailStatusId == from)
						.ExecuteUpdateAsync(set => set.SetProperty(r => r.EmailStatusId, to).SetProperty(r => r.Problem, problem), cancellationToken);
				}
			}
		}
	}
}
