using System.Text.RegularExpressions;
using db_model.Companies;
using db_model.Notifications;
using db_model.ScheduledReports;
using db_model.SupportCases;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Notifications
{
	/// <summary>A reminder that is on for a case that waits for the customer and was not answered.</summary>
	internal sealed record WaitingReminder(int Id, int CaseId, short EveryDays, DateTime CountsFrom)
	{
		public DateTime Due => CountsFrom.AddDays(EveryDays);
	}

	/// <summary>The rules of case reminders: when one is due, what stops it, and its merge fields.</summary>
	internal static partial class CaseReminders
	{
		[GeneratedRegex(@"\{\{(case_id|contact_name|company|subject|days_open|agent)\}\}")]
		private static partial Regex Field();

		/// <summary>Null, or why the text cannot be saved.</summary>
		public static string? Problem(string text)
		{
			for (var at = text.IndexOf("{{", StringComparison.Ordinal); at >= 0; at = text.IndexOf("{{", at + 2, StringComparison.Ordinal))
			{
				var field = Field().Match(text, at);
				if (field.Success && field.Index == at) continue;
				var end = text.IndexOf("}}", at, StringComparison.Ordinal);
				var name = text[at..(end < 0 ? Math.Min(text.Length, at + 30) : Math.Min(end + 2, at + 60))];
				return $"Unknown merge field {name}. Use {{{{case_id}}}}, {{{{contact_name}}}}, {{{{company}}}}, {{{{subject}}}}, {{{{days_open}}}} or {{{{agent}}}}.";
			}
			return null;
		}

		/// <summary>In one pass, so a value is never read again as a field.</summary>
		public static string Fill(string text, IReadOnlyDictionary<string, string> values) => Field().Replace(text, m => values[m.Groups[1].Value]);

		public static async Task<Dictionary<string, string>> ValuesAsync(IRepository repository, SupportCase item, DateTime now, CancellationToken cancellationToken)
		{
			var company = await repository.GetQueryable<Company>(c => c.Id == item.CompanyId).AsNoTracking().Select(c => c.Name).FirstOrDefaultAsync(cancellationToken);
			var agent = item.AssignedToUserId is { } id
				? await repository.GetQueryable<User>(u => u.Id == id).AsNoTracking().Select(u => u.DisplayName).FirstOrDefaultAsync(cancellationToken)
				: null;
			return new Dictionary<string, string>
			{
				["case_id"] = $"CASE-{item.Number}", ["contact_name"] = item.ContactName, ["company"] = company ?? "", ["subject"] = item.Title,
				["days_open"] = Math.Max(0, (int)(now - item.CreationDate).TotalDays).ToString(), ["agent"] = string.IsNullOrWhiteSpace(agent) ? "our team" : agent,
			};
		}

		/// <summary>
		/// The reminders that are on, whose case waits and whose customer has not answered since it was set to Waiting or support last wrote; with an id, only
		/// that one. The days count from the latest of those two moments and the last reminder.
		/// </summary>
		public static async Task<List<WaitingReminder>> WaitingAsync(IRepository repository, int? reminderId, CancellationToken cancellationToken)
		{
			var cases = repository.GetQueryable<SupportCase>(c => c.StatusId == SupportCaseStatus.Waiting).AsNoTracking();
			var rows = await (from r in repository.GetQueryable<SupportCaseReminder>(r => r.IsOn && (reminderId == null || r.Id == reminderId)).AsNoTracking()
				join c in cases on r.CaseId equals c.Id
				select new { r.Id, r.CaseId, r.EveryDays, r.LastReminderDate, c.CompanyId }).ToListAsync(cancellationToken);
			if (rows.Count == 0) return [];
			var ids = rows.Select(r => r.CaseId).ToList();

			var toWaiting = await repository.GetQueryable<SupportCaseChange>(c => ids.Contains(c.CaseId) && c.KindId == SupportCaseChangeKind.Status
					&& c.ToId == SupportCaseStatus.Waiting)
				.AsNoTracking().GroupBy(c => c.CaseId).Select(g => new { g.Key, At = g.Max(c => c.CreationDate) }).ToDictionaryAsync(x => x.Key, x => x.At, cancellationToken);
			var messages = await repository.GetQueryable<SupportCaseMessage>(m => ids.Contains(m.CaseId)).AsNoTracking()
				.GroupBy(m => new { m.CaseId, m.IsFromSupport }).Select(g => new { g.Key.CaseId, g.Key.IsFromSupport, At = g.Max(m => m.CreationDate) })
				.ToListAsync(cancellationToken);
			// A file of a member of the case's company is an answer too.
			var members = repository.GetQueryable<User2Company>().AsNoTracking();
			var files = await (from f in repository.GetQueryable<SupportCaseFile>(f => ids.Contains(f.CaseId)).AsNoTracking()
				join c in cases on f.CaseId equals c.Id
				where members.Any(m => m.CompanyId == c.CompanyId && m.UserId == f.UploadedByUserId)
				group f by f.CaseId into g
				select new { g.Key, At = g.Max(f => f.CreationDate) }).ToDictionaryAsync(x => x.Key, x => x.At, cancellationToken);

			var waiting = new List<WaitingReminder>();
			foreach (var r in rows)
			{
				var support = messages.FirstOrDefault(m => m.CaseId == r.CaseId && m.IsFromSupport)?.At;
				var since = Latest(toWaiting.TryGetValue(r.CaseId, out var changed) ? changed : null, support);
				if (since == null) continue;
				var customer = Latest(messages.FirstOrDefault(m => m.CaseId == r.CaseId && !m.IsFromSupport)?.At, files.TryGetValue(r.CaseId, out var file) ? file : null);
				if (customer > since) continue;
				waiting.Add(new WaitingReminder(r.Id, r.CaseId, r.EveryDays, Latest(since, r.LastReminderDate)!.Value));
			}
			return waiting;
		}

		/// <summary>Makes one due reminder, with the case row locked as the writes to a case do.</summary>
		public static async Task RemindAsync(IRepository repository, int reminderId, int caseId, TimeProvider time, CancellationToken cancellationToken)
		{
			var db = repository.DbContext;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var locked = await db.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM support_case WHERE "Id" = {caseId} FOR UPDATE SKIP LOCKED
					""").ToListAsync(cancellationToken);
				if (locked.Count == 0) return;
				var now = time.GetUtcNow().UtcDateTime;
				if ((await WaitingAsync(repository, reminderId, cancellationToken)).SingleOrDefault() is not { } waiting || waiting.Due > now) return;
				var reminder = await repository.GetQueryable<SupportCaseReminder>(r => r.Id == reminderId).AsTracking().SingleAsync(cancellationToken);
				reminder.LastReminderDate = now;
				repository.Create(new NotificationEmail { ReminderId = reminderId, EmailStatusId = ReportEmailStatus.Waiting, CreationDate = now });
				await repository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
		}

		private static DateTime? Latest(DateTime? a, DateTime? b) => a == null || b > a ? b : a;
	}
}
