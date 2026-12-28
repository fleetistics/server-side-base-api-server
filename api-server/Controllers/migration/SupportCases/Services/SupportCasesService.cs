using api_server.Notifications;
using api_server.CompanySettings;
using db_model.Companies;
using db_model.SupportCases;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.SupportCases
{
	public sealed record SupportCaseQuery(string? Search, string? Person, string? Role, short? StatusId, short? PriorityId, string? Sort, bool Descending);

	/// <summary>What the customer reads. Every query is scoped to the company; the internal fields and notes are never read here.</summary>
	public interface ISupportCasesService
	{
		Task<SupportCasePageDto> ListAsync(int companyId, SupportCaseQuery query, int page, CancellationToken cancellationToken);
		Task<SupportCaseSummaryDto> SummaryAsync(int companyId, CancellationToken cancellationToken);
		Task<SupportCaseDefaultsDto> DefaultsAsync(int companyId, int userId, CancellationToken cancellationToken);
		/// <summary>Null when the company has no case of this number.</summary>
		Task<SupportCaseDto?> ReadAsync(int companyId, int number, CancellationToken cancellationToken);
	}

	public sealed class SupportCasesService : ISupportCasesService
	{
		public SupportCasesService(IRepository repository, ICompanySettingsService settings)
		{
			mRepository = repository;
			mSettings = settings;
		}

		public async Task<SupportCasePageDto> ListAsync(int companyId, SupportCaseQuery query, int page, CancellationToken cancellationToken)
		{
			var users = mRepository.GetQueryable<User>().AsNoTracking();
			var messages = mRepository.GetQueryable<SupportCaseMessage>().AsNoTracking();
			var cases = mRepository.GetQueryable<SupportCase>(c => c.CompanyId == companyId).AsNoTracking();
			if (query.StatusId is { } status) cases = cases.Where(c => c.StatusId == status);
			if (query.PriorityId is { } priority) cases = cases.Where(c => c.PriorityId == priority);
			// A case that staff opened shows Support as its creator, also in the searches.
			var memberships = mRepository.GetQueryable<User2Company>(m => m.CompanyId == companyId).AsNoTracking();

			var rows = cases.Select(c => new
			{
				Case = c,
				Creator = users.Where(u => u.Id == c.CreatedByUserId && memberships.Any(m => m.UserId == u.Id)).Select(u => u.DisplayName).FirstOrDefault() ?? "Support",
				Assignee = users.Where(u => u.Id == c.AssignedToUserId).Select(u => u.DisplayName).FirstOrDefault(),
			});

			// The text columns use a nondeterministic collation, which LIKE cannot work with.
			var person = Term(query.Person);
			if (person != null)
			{
				var byCreator = query.Role != "assigned";
				var byAssignee = query.Role != "created";
				rows = rows.Where(r => (byCreator && r.Creator != null && EF.Functions.Collate(r.Creator, "default").ToLower().Contains(person))
					|| (byAssignee && r.Assignee != null && EF.Functions.Collate(r.Assignee, "default").ToLower().Contains(person)));
			}
			var search = Term(query.Search);
			if (search != null)
			{
				var digits = search.StartsWith("case-", StringComparison.Ordinal) ? search[5..] : search;
				var number = digits.Length > 0 && digits.All(char.IsAsciiDigit) ? digits : null;
				rows = rows.Where(r => (number != null && r.Case.Number.ToString().Contains(number))
					|| EF.Functions.Collate(r.Case.Title, "default").ToLower().Contains(search)
					|| (r.Creator != null && EF.Functions.Collate(r.Creator, "default").ToLower().Contains(search))
					|| (r.Assignee != null && EF.Functions.Collate(r.Assignee, "default").ToLower().Contains(search)));
			}

			var total = await rows.CountAsync(cancellationToken);
			var down = query.Descending;
			var sorted = query.Sort switch
			{
				"number" => down ? rows.OrderByDescending(r => r.Case.Number) : rows.OrderBy(r => r.Case.Number),
				"title" => down ? rows.OrderByDescending(r => r.Case.Title) : rows.OrderBy(r => r.Case.Title),
				"category" => down ? rows.OrderByDescending(r => r.Case.CategoryId) : rows.OrderBy(r => r.Case.CategoryId),
				"priority" => down ? rows.OrderByDescending(r => r.Case.PriorityId) : rows.OrderBy(r => r.Case.PriorityId),
				"status" => down ? rows.OrderByDescending(r => r.Case.StatusId) : rows.OrderBy(r => r.Case.StatusId),
				"createdBy" => down ? rows.OrderByDescending(r => r.Creator) : rows.OrderBy(r => r.Creator),
				"assignedTo" => down ? rows.OrderByDescending(r => r.Assignee) : rows.OrderBy(r => r.Assignee),
				"updated" => down ? rows.OrderByDescending(r => r.Case.LastActivityDate) : rows.OrderBy(r => r.Case.LastActivityDate),
				_ => rows.OrderByDescending(r => r.Case.LastActivityDate),
			};
			var found = await sorted.ThenByDescending(r => r.Case.Number)
				.Skip((page - 1) * SupportCaseLimits.PageSize).Take(SupportCaseLimits.PageSize)
				.Select(r => new SupportCaseRowDto
				{
					Number = r.Case.Number, Title = r.Case.Title, Description = r.Case.Description, CategoryId = r.Case.CategoryId, PriorityId = r.Case.PriorityId,
					StatusId = r.Case.StatusId, CreatedBy = r.Creator, AssignedTo = r.Assignee, LastActivityDate = r.Case.LastActivityDate,
					MessageCount = messages.Count(m => m.CaseId == r.Case.Id),
				})
				.ToListAsync(cancellationToken);
			return new SupportCasePageDto { Cases = found, Total = total };
		}

		public async Task<SupportCaseSummaryDto> SummaryAsync(int companyId, CancellationToken cancellationToken)
		{
			var groups = await mRepository.GetQueryable<SupportCase>(c => c.CompanyId == companyId).AsNoTracking()
				.GroupBy(c => new { c.StatusId, c.PriorityId })
				.Select(g => new { g.Key.StatusId, g.Key.PriorityId, Count = g.Count() })
				.ToListAsync(cancellationToken);
			return new SupportCaseSummaryDto
			{
				Open = groups.Where(g => g.StatusId == SupportCaseStatus.Open).Sum(g => g.Count),
				InProgress = groups.Where(g => g.StatusId == SupportCaseStatus.InProgress).Sum(g => g.Count),
				Resolved = groups.Where(g => g.StatusId == SupportCaseStatus.Resolved).Sum(g => g.Count),
				Urgent = groups.Where(g => g.PriorityId == SupportCasePriority.Urgent).Sum(g => g.Count),
			};
		}

		public async Task<SupportCaseDefaultsDto> DefaultsAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var user = await mRepository.GetQueryable<User>(u => u.Id == userId).AsNoTracking()
				.Select(u => new { u.DisplayName, u.Email, u.Phone }).FirstOrDefaultAsync(cancellationToken);
			return new SupportCaseDefaultsDto
			{
				CompanyName = await CompanyNameAsync(companyId, cancellationToken),
				ContactName = user?.DisplayName, Email = user?.Email, Phone = user?.Phone,
				TimeZone = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken),
			};
		}

		public async Task<SupportCaseDto?> ReadAsync(int companyId, int number, CancellationToken cancellationToken)
		{
			var item = await mRepository.GetQueryable<SupportCase>(c => c.CompanyId == companyId && c.Number == number).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (item == null) return null;
			var messages = await mRepository.GetQueryable<SupportCaseMessage>(m => m.CaseId == item.Id).AsNoTracking()
				.OrderBy(m => m.CreationDate).ThenBy(m => m.Id).ToListAsync(cancellationToken);
			var files = await mRepository.GetQueryable<SupportCaseFile>(f => f.CaseId == item.Id).AsNoTracking().OrderBy(f => f.Id).ToListAsync(cancellationToken);
			var changes = await mRepository.GetQueryable<SupportCaseChange>(c => c.CaseId == item.Id).AsNoTracking().OrderBy(c => c.Id).ToListAsync(cancellationToken);

			var userIds = messages.Select(m => m.CreatedByUserId).Concat(changes.Select(c => c.ChangedByUserId))
				.Concat(changes.Where(c => c.FromUserId != null).Select(c => c.FromUserId!.Value)).Concat(changes.Where(c => c.ToUserId != null).Select(c => c.ToUserId!.Value))
				.Append(item.CreatedByUserId).Append(item.AssignedToUserId ?? 0).Distinct().ToList();
			var names = await mRepository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking()
				.Select(u => new { u.Id, u.DisplayName }).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
			// Whoever belongs or belonged to the company is shown by name in the history; anyone else is Support.
			var members = (await mRepository.GetQueryable<User2Company>(m => m.CompanyId == companyId && userIds.Contains(m.UserId)).AsNoTracking()
				.Select(m => m.UserId).ToListAsync(cancellationToken)).ToHashSet();
			string? Name(int? userId) => userId is { } id ? names.GetValueOrDefault(id) : null;

			return new SupportCaseDto
			{
				Number = item.Number, CompanyName = await CompanyNameAsync(companyId, cancellationToken), Title = item.Title, Description = item.Description,
				CategoryId = item.CategoryId, PriorityId = item.PriorityId, StatusId = item.StatusId, ContactName = item.ContactName, Email = item.Email,
				CcEmail = item.CcEmail, Phone = item.Phone, BestTimeId = item.BestTimeId, TimeZone = item.TimeZone, Remark = item.Remark,
				CreatedBy = members.Contains(item.CreatedByUserId) ? Name(item.CreatedByUserId) : "Support", AssignedTo = Name(item.AssignedToUserId), CreationDate = item.CreationDate, LastActivityDate = item.LastActivityDate,
				Messages = messages.Select(m => new SupportCaseMessageDto
				{
					Id = m.Id, Body = m.Body, IsFromSupport = m.IsFromSupport, Author = m.IsFromSupport ? null : Name(m.CreatedByUserId), CreationDate = m.CreationDate,
				}).ToList(),
				Reminder = await CaseReminderStore.ReadAsync(mRepository, item.Id, cancellationToken),
				Files = files.Select(SupportCaseFilesService.ToDto).ToList(),
				Changes = changes.Select(c => new SupportCaseChangeDto
				{
					Id = c.Id, KindId = c.KindId, FromId = c.FromId, ToId = c.ToId, FromUser = Name(c.FromUserId), ToUser = Name(c.ToUserId), Reason = c.Reason,
					IsFromSupport = !members.Contains(c.ChangedByUserId), By = members.Contains(c.ChangedByUserId) ? Name(c.ChangedByUserId) : null,
					CreationDate = c.CreationDate,
				}).ToList(),
			};
		}

		private async Task<string> CompanyNameAsync(int companyId, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.Name).FirstOrDefaultAsync(cancellationToken) ?? "";

		private static string? Term(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim().ToLower();

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
	}
}
