using api_server.CustomerNotices;
using api_server.FleetManagement;
using api_server.Inventory;
using db_model.Notifications;
using db_model.ScheduledReports;
using db_model.SupportCases;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Notifications
{
	public enum CaseReminderOutcome { Done, Invalid, CaseNotFound, CaseClosed, ReminderChanged }

	public sealed record CaseReminderResult(CaseReminderOutcome Outcome, CaseReminderDto? Reminder = null, Dictionary<string, string[]>? Errors = null);

	/// <summary>
	/// The reminder of a support case: read with the case, stored with a new case and changed later. Changing it does not move the case's last update.
	/// The callers check who may reach the case.
	/// </summary>
	internal static class CaseReminderStore
	{
		public const string NoPortal = "Reminders cannot be turned on: the portal's address, which their links need, is not known.";

		/// <summary>The stored form of what was asked, with the errors added under <paramref name="prefix"/>.</summary>
		public static (bool IsOn, short EveryDays, string Subject, string Text) Read(CaseReminderSaveDto request, Dictionary<string, string[]> errors, string prefix)
		{
			var subject = NoticeText.Line(request.Subject?.Trim() ?? "").Trim();
			var text = (request.Text ?? "").Replace("\0", "").ReplaceLineEndings("\n").Trim();
			var days = request.EveryDays ?? NotificationLimits.DefaultDays;
			if (days < NotificationLimits.MinDays || days > NotificationLimits.MaxDays)
				errors.TryAdd(prefix + "EveryDays", [$"From {NotificationLimits.MinDays} to {NotificationLimits.MaxDays} days."]);
			Check("Subject", subject, NotificationLimits.Subject, "Enter a subject.");
			Check("Text", text, NotificationLimits.Text, "Enter the text.");
			return (request.IsOn, (short)days, subject, text);

			void Check(string field, string value, int max, string missing)
			{
				if (value.Length == 0 && request.IsOn) errors.TryAdd(prefix + field, [missing]);
				else if (value.Length > max) errors.TryAdd(prefix + field, [$"At most {max} characters."]);
				else if (CaseReminders.Problem(value) is { } problem) errors.TryAdd(prefix + field, [problem]);
			}
		}

		public static async Task<CaseReminderDto?> ReadAsync(IRepository repository, int caseId, CancellationToken cancellationToken)
		{
			var row = await repository.GetQueryable<SupportCaseReminder>(r => r.CaseId == caseId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (row == null) return null;
			var emails = repository.GetQueryable<NotificationEmail>(e => e.ReminderId == row.Id).AsNoTracking();
			var latest = await emails.OrderByDescending(e => e.Id).FirstOrDefaultAsync(cancellationToken);
			var sent = await emails.Where(e => e.EmailStatusId == ReportEmailStatus.Sent || e.EmailStatusId == ReportEmailStatus.Accepted)
				.MaxAsync(e => e.EmailDate, cancellationToken);
			var failed = latest?.EmailStatusId == ReportEmailStatus.Failed ? latest : null;
			return new CaseReminderDto
			{
				IsOn = row.IsOn, EveryDays = row.EveryDays, Subject = row.Subject, Text = row.Text, Version = WorkOrderRules.Version(row.LatestUpdate),
				LastSentDate = sent, FailedDate = failed == null ? null : failed.EmailDate ?? failed.CreationDate, Problem = failed?.Problem,
			};
		}

		/// <summary>With the case row locked. <paramref name="companyId"/> limits it to that company's cases; null is the staff side.</summary>
		public static Task<CaseReminderResult> SaveAsync(IRepository repository, int? companyId, int userId, int number, CaseReminderSaveDto request, string? portalUrl,
			TimeProvider time, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var values = Read(request, errors, "");
			if (errors.Count > 0) return Task.FromResult(new CaseReminderResult(CaseReminderOutcome.Invalid, Errors: errors));

			return StockTransactions.RunAsync<CaseReminderResult>(repository, async () =>
			{
				var db = repository.DbContext.Database;
				var locked = await db.SqlQuery<int>($"""SELECT "Id" AS "Value" FROM support_case WHERE "Number" = {number} FOR UPDATE""").ToListAsync(cancellationToken);
				if (locked.Count == 0) return (new(CaseReminderOutcome.CaseNotFound), false);
				var id = locked[0];
				var item = await repository.GetQueryable<SupportCase>(c => c.Id == id).AsNoTracking().SingleAsync(cancellationToken);
				if (companyId != null && item.CompanyId != companyId) return (new(CaseReminderOutcome.CaseNotFound), false);
				if (item.StatusId == SupportCaseStatus.Closed) return (new(CaseReminderOutcome.CaseClosed), false);

				var row = await repository.GetQueryable<SupportCaseReminder>(r => r.CaseId == id).AsTracking().SingleOrDefaultAsync(cancellationToken);
				// The same change sent again after a lost answer.
				var same = row != null && (row.IsOn, row.EveryDays, row.Subject, row.Text) == values;
				if (!same)
				{
					if ((row == null ? "" : WorkOrderRules.Version(row.LatestUpdate)) != (request.Version?.Trim() ?? "")) return (new(CaseReminderOutcome.ReminderChanged), false);
					var url = portalUrl ?? row?.PortalUrl;
					if (values.IsOn && url == null) return (new(CaseReminderOutcome.Invalid, Errors: new() { ["IsOn"] = [NoPortal] }), false);
					var now = time.GetUtcNow().UtcDateTime;
					if (row == null)
					{
						row = new SupportCaseReminder { CaseId = id, Subject = "", Text = "" };
						repository.Create(row);
					}
					(row.IsOn, row.EveryDays, row.Subject, row.Text) = values;
					(row.PortalUrl, row.ChangedDate, row.ChangedByUserId) = (url, now, userId);
					await repository.SaveAsync(cancellationToken);
				}
				return (new(CaseReminderOutcome.Done, await ReadAsync(repository, id, cancellationToken)), true);
			}, cancellationToken);
		}
	}
}
