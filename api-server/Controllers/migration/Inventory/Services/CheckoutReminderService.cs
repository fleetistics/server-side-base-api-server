using System.Globalization;
using api_server.AuditLogs;
using api_server.CompanySettings;
using api_server.Notifications;
using db_model.CustomerNotices;
using db_model.Inventory;
using db_model.Notifications;
using exs.Database.Commons.Interfaces;
using exs.notifications_service.Sender;
using Microsoft.EntityFrameworkCore;

namespace api_server.Inventory
{
	/// <summary>
	/// Reminders to return what is checked out: a notice in the bell, and by email while email is on. The notice, its rows, the links to the check-outs and
	/// the reminder day are saved in one transaction with the check-outs locked, so a day is reminded once, also with two servers.
	/// <paramref name="portalUrl"/> is the portal's address as a request shows it, or null.
	/// </summary>
	public interface ICheckoutReminderService
	{
		/// <summary>The companies with a check-out that is out and has its reminder on.</summary>
		Task<List<int>> CompaniesAsync(CancellationToken cancellationToken);
		/// <summary>The automatic run of one company: from 8:00 of its day; a locked check-out is left to whoever holds it.</summary>
		Task RunAsync(int companyId, CancellationToken cancellationToken);
		Task<CheckoutRemindResultDto> RemindDueAsync(int companyId, int userId, string? portalUrl, CancellationToken cancellationToken);
		Task<StockResult<bool>> RemindAsync(int companyId, int userId, int id, string? portalUrl, CancellationToken cancellationToken);
		Task<StockResult<bool>> SetAsync(int companyId, int userId, int id, CheckoutReminderDto request, string? portalUrl, CancellationToken cancellationToken);
	}

	public sealed class CheckoutReminderService(IRepository repository, ICompanySettingsService settings, IServiceProvider services, api_server.OrgAccess.IOrgAccessService access, TimeProvider time) : ICheckoutReminderService
	{
		private const int FirstHour = 8;
		private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _);

		public Task<List<int>> CompaniesAsync(CancellationToken cancellationToken)
		{
			var open = repository.GetQueryable<StockCheckout>(c => c.ReturnedDate == null);
			return repository.GetQueryable<StockCheckoutReminder>(r => r.IsOn && open.Any(c => c.Id == r.CheckoutId))
				.AsNoTracking().Select(r => r.CompanyId).Distinct().OrderBy(id => id).ToListAsync(cancellationToken);
		}

		public async Task RunAsync(int companyId, CancellationToken cancellationToken)
		{
			var zoneId = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var utc = time.GetUtcNow();
			if (TimeZoneInfo.ConvertTime(utc, AuditLogRules.ZoneOf(zoneId)).Hour < FirstHour) return;
			var today = CompanyToday.In(zoneId, utc, out _);
			await StockTransactions.RunAsync(repository, async () =>
			{
				// A row that another server or a button holds is skipped; a changed one is judged again by the database.
				var ids = await repository.DbContext.Database.SqlQuery<int>($"""
					SELECT c."Id" AS "Value" FROM stock_checkout c JOIN stock_checkout_reminder r ON r."CheckoutId" = c."Id"
					WHERE c."CompanyId" = {companyId} AND r."CompanyId" = {companyId} AND c."ReturnedDate" IS NULL AND r."IsOn"
						AND c."DueDate" - r."DaysBefore" <= {today} AND (r."LastDay" IS NULL OR r."LastDay" < {today})
					ORDER BY c."Id" FOR UPDATE OF c, r SKIP LOCKED
					""").ToListAsync(cancellationToken);
				var sent = await SendDueAsync(companyId, ids, today, null, cancellationToken);
				return (sent, sent.Checkouts > 0);
			}, cancellationToken);
		}

		public async Task<CheckoutRemindResultDto> RemindDueAsync(int companyId, int userId, string? portalUrl, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			return await StockTransactions.RunAsync(repository, async () =>
			{
				// Waits for what others hold; what they reminded meanwhile is counted as reminded today.
				var ids = await repository.DbContext.Database.SqlQuery<int>($"""
					SELECT c."Id" AS "Value" FROM stock_checkout c JOIN stock_checkout_reminder r ON r."CheckoutId" = c."Id"
					WHERE c."CompanyId" = {companyId} AND r."CompanyId" = {companyId} AND c."ReturnedDate" IS NULL AND r."IsOn"
						AND c."DueDate" - r."DaysBefore" <= {today}
					ORDER BY c."Id" FOR UPDATE OF c, r
					""").ToListAsync(cancellationToken);
				// A person reminds about the check-outs of their level only; the worker's run above is the company's.
				var seen = await CheckoutStock.Seen(repository, access, await access.ReachAsync(companyId, userId, cancellationToken))
					.Where(c => ids.Contains(c.Id)).Select(c => c.Id).ToListAsync(cancellationToken);
				var sent = await SendDueAsync(companyId, seen, today, portalUrl, cancellationToken);
				return (sent, sent.Checkouts > 0);
			}, cancellationToken);
		}

		/// <summary>One notice per person for those of the locked check-outs that are due for a reminder now.</summary>
		private async Task<CheckoutRemindResultDto> SendDueAsync(int companyId, List<int> ids, DateOnly today, string? portalUrl, CancellationToken cancellationToken)
		{
			var result = new CheckoutRemindResultDto();
			if (ids.Count == 0) return result;
			var checkouts = await repository.GetQueryable<StockCheckout>(c => c.CompanyId == companyId && ids.Contains(c.Id) && c.ReturnedDate == null)
				.AsNoTracking().ToListAsync(cancellationToken);
			var reminders = await repository.GetQueryable<StockCheckoutReminder>(r => r.CompanyId == companyId && ids.Contains(r.CheckoutId) && r.IsOn)
				.AsTracking().ToDictionaryAsync(r => r.CheckoutId, cancellationToken);
			var inWindow = checkouts.Where(c => reminders.TryGetValue(c.Id, out var r) && today >= c.DueDate.AddDays(-r.DaysBefore)).ToList();
			var due = inWindow.Where(c => reminders[c.Id].LastDay is not { } last || last < today).ToList();
			result.AlreadyReminded = inWindow.Count - due.Count;
			var members = (await NoticeWriter.PeopleAsync(repository, companyId, due.Select(c => c.PersonUserId).Distinct().ToList(), cancellationToken)).ToHashSet();
			// Who left gets nothing, and the day stays as it is.
			foreach (var person in due.Where(c => members.Contains(c.PersonUserId)).GroupBy(c => c.PersonUserId).OrderBy(g => g.Key))
			{
				await NotifyAsync(companyId, person.Key, person.ToList(), person.Select(c => reminders[c.Id]).ToList(), today, portalUrl, cancellationToken);
				result.People++;
				result.Checkouts += person.Count();
			}
			return result;
		}

		/// <summary>The notice of one person about their check-outs, inside the caller's transaction. <paramref name="reminders"/> are tracked or new.</summary>
		private async Task NotifyAsync(int companyId, int userId, List<StockCheckout> checkouts, List<StockCheckoutReminder> reminders, DateOnly today, string? portalUrl,
			CancellationToken cancellationToken)
		{
			var ordered = checkouts.OrderBy(c => c.DueDate).ThenBy(c => c.Id).ToList();
			var lines = ordered.Take(NoticeWriter.Lines).Select(c => $"**{NoticeWriter.Value(c.Name)}** ({NoticeWriter.Value(c.Code)})"
				+ (c.Quantity > 1 ? $" × {c.Quantity.ToString("N0", English)}" : "") + $": {When(c.DueDate, today)}").ToList();
			var one = ordered.Count == 1;
			var title = one ? $"Please return {ordered[0].Name}" : $"Please return {ordered.Count} check-outs";
			var target = one ? $"/inventory/checkouts?view={ordered[0].Id}" : $"/inventory/checkouts?person={userId}";
			var noticeId = await NoticeWriter.AddAsync(repository, companyId, NotificationEvent.CheckoutReminder, bellOn: true,
				emailOn: services.GetService<EmailOutboxWriter>() != null, title, NoticeWriter.Body(lines, ordered.Count, "Open check-outs", target),
				ordered[0].DueDate < today ? NoticeSeverity.Warning : NoticeSeverity.Info, [userId], time.GetUtcNow().UtcDateTime, cancellationToken);
			foreach (var checkout in ordered) repository.Create(new StockCheckoutNotice { NoticeId = noticeId, CheckoutId = checkout.Id });
			foreach (var reminder in reminders)
			{
				reminder.LastDay = today;
				if (portalUrl != null) reminder.PortalUrl = portalUrl;
			}
			await repository.SaveAsync(cancellationToken);
		}

		private static string When(DateOnly due, DateOnly today)
		{
			var late = today.DayNumber - due.DayNumber;
			return late > 0 ? $"{late.ToString("N0", English)} {(late == 1 ? "day" : "days")} overdue" : late == 0 ? "due today" : $"due {due.ToString("MMM d, yyyy", English)}";
		}

		/// <summary>The check-out of the company with its row locked, as a return locks it, or null.</summary>
		private async Task<StockCheckout?> LockAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			await repository.DbContext.Database.SqlQuery<int>($"""
				SELECT "Id" AS "Value" FROM stock_checkout WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE
				""").ToListAsync(cancellationToken);
			return await CheckoutStock.Seen(repository, access, await access.ReachAsync(companyId, userId, cancellationToken)).Where(c => c.Id == id).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
		}

		private Task<StockCheckoutReminder?> ReminderAsync(int checkoutId, CancellationToken cancellationToken) =>
			repository.GetQueryable<StockCheckoutReminder>(r => r.CheckoutId == checkoutId).AsTracking().SingleOrDefaultAsync(cancellationToken);

		public async Task<StockResult<bool>> RemindAsync(int companyId, int userId, int id, string? portalUrl, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			return await StockTransactions.RunAsync<StockResult<bool>>(repository, async () =>
			{
				var checkout = await LockAsync(companyId, userId, id, cancellationToken);
				if (checkout == null) return (StockOutcome.CheckoutNotFound, false);
				if (checkout.ReturnedDate != null) return (StockOutcome.AlreadyReturned, false);
				if ((await NoticeWriter.PeopleAsync(repository, companyId, [checkout.PersonUserId], cancellationToken)).Count == 0) return (StockOutcome.PersonLeft, false);
				var reminder = await ReminderAsync(id, cancellationToken);
				if (reminder == null)
				{
					reminder = new StockCheckoutReminder
					{
						CheckoutId = id, CompanyId = companyId, IsOn = false, DaysBefore = CheckoutReminderLimits.DefaultDaysBefore, PortalUrl = portalUrl,
						ChangedByUserId = userId, ChangedDate = time.GetUtcNow().UtcDateTime,
					};
					reminder.LastDay = today;
					repository.Create(reminder);
				}
				await NotifyAsync(companyId, checkout.PersonUserId, [checkout], [reminder], today, portalUrl, cancellationToken);
				return (new StockResult<bool>(StockOutcome.Done, true), true);
			}, cancellationToken);
		}

		public Task<StockResult<bool>> SetAsync(int companyId, int userId, int id, CheckoutReminderDto request, string? portalUrl, CancellationToken cancellationToken)
		{
			if (!CheckoutReminderLimits.DaysBefore.Contains(request.DaysBefore))
				return Task.FromResult(StockResult<bool>.Field("DaysBefore", "Choose 1, 2, 3 or 7 days."));
			return StockTransactions.RunAsync<StockResult<bool>>(repository, async () =>
			{
				var checkout = await LockAsync(companyId, userId, id, cancellationToken);
				if (checkout == null) return (StockOutcome.CheckoutNotFound, false);
				if (checkout.ReturnedDate != null) return (StockOutcome.AlreadyReturned, false);
				var reminder = await ReminderAsync(id, cancellationToken);
				if (reminder == null)
				{
					reminder = new StockCheckoutReminder { CheckoutId = id, CompanyId = companyId };
					repository.Create(reminder);
				}
				(reminder.IsOn, reminder.DaysBefore, reminder.ChangedByUserId, reminder.ChangedDate) = (request.IsOn, request.DaysBefore, userId, time.GetUtcNow().UtcDateTime);
				reminder.PortalUrl = portalUrl ?? reminder.PortalUrl;
				await repository.SaveAsync(cancellationToken);
				return (new StockResult<bool>(StockOutcome.Done, true), true);
			}, cancellationToken);
		}
	}
}
