using db_model.CustomerNotices;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.CustomerNotices
{
	public enum NoticeTemplateOutcome
	{
		Done,
		Invalid,
		TemplateNotFound,
		TemplateNameTaken,
		TemplateChanged,
	}

	public sealed record NoticeTemplateResult(NoticeTemplateOutcome Outcome, CustomerNoticeTemplateDto? Template = null, IDictionary<string, string[]>? Errors = null);

	public interface ICustomerNoticeTemplatesService
	{
		/// <summary>The built-in templates, then the own ones by name.</summary>
		Task<List<CustomerNoticeTemplateDto>> ListAsync(CancellationToken cancellationToken);
		/// <summary>Id null: a new template.</summary>
		Task<NoticeTemplateResult> SaveAsync(int userId, int? id, CustomerNoticeTemplateSaveDto request, CancellationToken cancellationToken);
		Task<bool> DeleteAsync(int id, CancellationToken cancellationToken);
	}

	public sealed class CustomerNoticeTemplatesService : ICustomerNoticeTemplatesService
	{
		// Negative Ids: not rows, so they cannot be changed or deleted.
		private static readonly CustomerNoticeTemplateDto[] BuiltIn =
		[
			Built(-1, "Contact Us", NoticeSeverity.Info, "Please contact us",
				"Hi {{company}},\n\nWe need to speak with you about your account. Please call {{support_phone}} or [open a support case](/support-training/cases) at your earliest convenience.",
				window: true),
			Built(-2, "Product Announcement", NoticeSeverity.Info, "New in your portal",
				"We just released new features for {{company}}. [See what’s new](/support-training/documentation) or read the [release notes](https://www.fleetistics.com).",
				window: false),
			Built(-3, "Account Cancellation", NoticeSeverity.Warning, "Your account cancellation",
				"Hi {{company}},\n\nWe’ve received your cancellation request. Your service remains active until the end of the current billing period. If this was a mistake, please [contact us](/support-training/cases) or call {{support_phone}}.",
				window: true),
			Built(-4, "Service Announcement", NoticeSeverity.Info, "Scheduled maintenance",
				"The portal will be briefly unavailable for scheduled maintenance. Live tracking continues to record during the window. [Check status](https://www.fleetistics.com).",
				window: false),
		];

		private static CustomerNoticeTemplateDto Built(int id, string name, short severity, string title, string body, bool window) =>
			new() { Id = id, Name = name, SeverityId = severity, Title = title, Body = body, InBell = true, InWindow = window, ByEmail = true, BuiltIn = true };

		public CustomerNoticeTemplatesService(IRepository repository, TimeProvider time)
		{
			mRepository = repository;
			mTime = time;
		}

		public async Task<List<CustomerNoticeTemplateDto>> ListAsync(CancellationToken cancellationToken)
		{
			var own = await mRepository.GetQueryable<CustomerNoticeTemplate>().AsNoTracking().OrderBy(t => t.Name).ThenBy(t => t.Id).ToListAsync(cancellationToken);
			return [.. BuiltIn, .. own.Select(ToDto)];
		}

		public async Task<NoticeTemplateResult> SaveAsync(int userId, int? id, CustomerNoticeTemplateSaveDto request, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var name = NoticeText.Line(request.Name?.Trim() ?? "").Trim();
			var title = NoticeText.Line(request.Title?.Trim() ?? "").Trim();
			var body = (request.Body ?? "").Replace("\0", "").ReplaceLineEndings("\n").Trim();
			Required(errors, "Name", name, CustomerNoticeLimits.TemplateName, "Enter a name.");
			Required(errors, "Title", title, CustomerNoticeLimits.Title, "Enter a title.");
			Required(errors, "Body", body, CustomerNoticeLimits.Body, "Enter a message.");
			if (NoticeText.Problem(title, links: false) is { } titleProblem) errors.TryAdd("Title", [titleProblem]);
			if (NoticeText.Problem(body, links: true) is { } bodyProblem) errors.TryAdd("Body", [bodyProblem]);
			if (request.SeverityId is < 1 or > NoticeSeverity.Max) errors.TryAdd("SeverityId", ["Select a severity."]);
			if (errors.Count > 0) return new(NoticeTemplateOutcome.Invalid, Errors: errors);
			if (BuiltIn.Any(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))) return new(NoticeTemplateOutcome.TemplateNameTaken);

			var now = mTime.GetUtcNow().UtcDateTime;
			CustomerNoticeTemplate? item;
			if (id is { } existing)
			{
				item = await mRepository.GetQueryable<CustomerNoticeTemplate>(t => t.Id == existing).SingleOrDefaultAsync(cancellationToken);
				if (item == null) return new(NoticeTemplateOutcome.TemplateNotFound);
				var same = item.Name == name && item.Title == title && item.Body == body && item.SeverityId == request.SeverityId && item.InBell == request.InBell
					&& item.InWindow == request.InWindow && item.ByEmail == request.ByEmail;
				// The same change sent again after a lost answer.
				if (same) return new(NoticeTemplateOutcome.Done, ToDto(item));
				if (item.Version != request.Version) return new(NoticeTemplateOutcome.TemplateChanged);
				item.Version++;
			}
			else
			{
				item = new CustomerNoticeTemplate { Name = name, Title = title, Body = body, CreatedByUserId = userId, CreationDate = now, Version = 1 };
				mRepository.Create(item);
			}
			(item.Name, item.Title, item.Body, item.SeverityId) = (name, title, body, request.SeverityId);
			(item.InBell, item.InWindow, item.ByEmail) = (request.InBell, request.InWindow, request.ByEmail);
			(item.UpdatedByUserId, item.UpdatedDate) = (userId, now);
			try
			{
				await mRepository.SaveAsync(cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				return new(NoticeTemplateOutcome.TemplateChanged);
			}
			catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
			{
				return new(NoticeTemplateOutcome.TemplateNameTaken);
			}
			return new(NoticeTemplateOutcome.Done, ToDto(item));
		}

		public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<CustomerNoticeTemplate>(t => t.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;

		private static CustomerNoticeTemplateDto ToDto(CustomerNoticeTemplate t) => new()
		{
			Id = t.Id, Name = t.Name, SeverityId = t.SeverityId, Title = t.Title, Body = t.Body, InBell = t.InBell, InWindow = t.InWindow, ByEmail = t.ByEmail,
			Version = t.Version,
		};

		private static void Required(Dictionary<string, string[]> errors, string field, string value, int max, string missing)
		{
			if (value.Length == 0) errors.TryAdd(field, [missing]);
			else if (value.Length > max) errors.TryAdd(field, [$"At most {max} characters."]);
		}

		private readonly IRepository mRepository;
		private readonly TimeProvider mTime;
	}
}
