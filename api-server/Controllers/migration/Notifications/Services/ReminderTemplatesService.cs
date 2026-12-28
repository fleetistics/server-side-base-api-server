using api_server.CustomerNotices;
using api_server.FleetManagement;
using db_model.Notifications;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.Notifications
{
	public enum ReminderTemplateOutcome { Done, Invalid, TemplateNotFound, TemplateChanged, NameInUse }

	public sealed record ReminderTemplateResult(ReminderTemplateOutcome Outcome, ReminderTemplateDto? Template = null, Dictionary<string, string[]>? Errors = null);

	/// <summary>The reminder templates of one company.</summary>
	public interface IReminderTemplatesService
	{
		Task<List<ReminderTemplateDto>> ListAsync(int companyId, CancellationToken cancellationToken);
		/// <summary>Adds (<paramref name="id"/> null) or changes a template.</summary>
		Task<ReminderTemplateResult> SaveAsync(int companyId, int userId, int? id, ReminderTemplateSaveDto request, CancellationToken cancellationToken);
		/// <summary>True also when it is already gone.</summary>
		Task DeleteAsync(int companyId, int id, CancellationToken cancellationToken);
	}

	public sealed class ReminderTemplatesService(IRepository repository, TimeProvider time) : IReminderTemplatesService
	{
		private IQueryable<ReminderTemplate> Mine(int companyId) => repository.GetQueryable<ReminderTemplate>(t => t.CompanyId == companyId);

		private static ReminderTemplateDto ToDto(ReminderTemplate t) => new()
		{
			Id = t.Id, Name = t.Name, CategoryId = t.CategoryId, Subject = t.Subject, Text = t.Text, Version = WorkOrderRules.Version(t.LatestUpdate),
		};

		public async Task<List<ReminderTemplateDto>> ListAsync(int companyId, CancellationToken cancellationToken) =>
			(await Mine(companyId).AsNoTracking().OrderBy(t => t.Name).ThenBy(t => t.Id).ToListAsync(cancellationToken)).Select(ToDto).ToList();

		public async Task<ReminderTemplateResult> SaveAsync(int companyId, int userId, int? id, ReminderTemplateSaveDto request, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var name = NoticeText.Line(request.Name?.Trim() ?? "").Trim();
			var subject = NoticeText.Line(request.Subject?.Trim() ?? "").Trim();
			var text = (request.Text ?? "").Replace("\0", "").ReplaceLineEndings("\n").Trim();
			Required(errors, "Name", name, NotificationLimits.TemplateName, "Enter a name.");
			Required(errors, "Subject", subject, NotificationLimits.Subject, "Enter a subject.");
			Required(errors, "Text", text, NotificationLimits.Text, "Enter the text.");
			if (CaseReminders.Problem(subject) is { } subjectProblem) errors.TryAdd("Subject", [subjectProblem]);
			if (CaseReminders.Problem(text) is { } textProblem) errors.TryAdd("Text", [textProblem]);
			if (request.CategoryId is < 1 or > ReminderCategory.Max) errors.TryAdd("CategoryId", ["Select a category."]);
			if (errors.Count > 0) return new(ReminderTemplateOutcome.Invalid, Errors: errors);

			repository.DbContext.ChangeTracker.Clear();
			ReminderTemplate? item;
			if (id is { } known)
			{
				item = await Mine(companyId).Where(t => t.Id == known).AsTracking().SingleOrDefaultAsync(cancellationToken);
				if (item == null) return new(ReminderTemplateOutcome.TemplateNotFound);
				// The same change sent again after a lost answer.
				if (item.Name == name && item.Subject == subject && item.Text == text && item.CategoryId == request.CategoryId)
					return new(ReminderTemplateOutcome.Done, ToDto(item));
				if (WorkOrderRules.Version(item.LatestUpdate) != request.Version?.Trim()) return new(ReminderTemplateOutcome.TemplateChanged);
			}
			else
			{
				item = new ReminderTemplate { CompanyId = companyId, Name = name, Subject = subject, Text = text, CreatedByUserId = userId, CreationDate = time.GetUtcNow().UtcDateTime };
				repository.Create(item);
			}
			(item.Name, item.Subject, item.Text, item.CategoryId) = (name, subject, text, request.CategoryId);
			try
			{
				await repository.SaveAsync(cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				repository.DbContext.ChangeTracker.Clear();
				return new(ReminderTemplateOutcome.TemplateChanged);
			}
			catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
			{
				repository.DbContext.ChangeTracker.Clear();
				return new(ReminderTemplateOutcome.NameInUse);
			}
			// Read again: the version comes from the saved row.
			return new(ReminderTemplateOutcome.Done, ToDto(await Mine(companyId).Where(t => t.Id == item.Id).AsNoTracking().SingleAsync(cancellationToken)));
		}

		public async Task DeleteAsync(int companyId, int id, CancellationToken cancellationToken) =>
			await Mine(companyId).Where(t => t.Id == id).ExecuteDeleteAsync(cancellationToken);

		private static void Required(Dictionary<string, string[]> errors, string field, string value, int max, string missing)
		{
			if (value.Length == 0) errors.TryAdd(field, [missing]);
			else if (value.Length > max) errors.TryAdd(field, [$"At most {max} characters."]);
		}
	}
}
