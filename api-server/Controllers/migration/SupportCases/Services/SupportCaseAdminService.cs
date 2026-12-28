using api_server.Notifications;
using System.Globalization;
using System.Text;
using api_server.AuditLogs;
using api_server.CompanySettings;
using api_server.FleetManagement;
using api_server.Kiosk;
using db_model.Companies;
using db_model.SupportCases;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.SupportCases
{
	/// <summary>Needs: "unassigned" or "overdue". Role: any, created or assigned.</summary>
	public sealed record SupportCaseAdminQuery(int? CompanyId, string? Search, string? Person, string? Role, short? CategoryId, short? StatusId, short? PriorityId,
		string? Needs, string? Sort, bool Descending);

	public sealed record SupportCaseSaveResult(SupportCaseOutcome Outcome, IDictionary<string, string[]>? Errors = null, List<string>? Changed = null, string? ChangedBy = null);

	/// <summary>
	/// The staff side. It reads and writes across companies, so only the controller guarded by <see cref="SiteOwnerOnlyFilter"/> may use it. Notes, internal
	/// fields and contact details are never logged.
	/// </summary>
	public interface ISupportCaseAdminService
	{
		Task<SupportCaseAdminPageDto> ListAsync(SupportCaseAdminQuery query, int page, CancellationToken cancellationToken);
		Task<SupportCaseAdminSummaryDto> SummaryAsync(CancellationToken cancellationToken);
		Task<SupportCaseExportDto> ExportAsync(SupportCaseAdminQuery query, CancellationToken cancellationToken);
		Task<List<SupportCaseCompanyDto>> CompaniesAsync(string? search, bool forNewCase, CancellationToken cancellationToken);
		/// <summary>Null when there is no company that can take a new case.</summary>
		Task<SupportCaseContactsDto?> ContactsAsync(int companyId, string? search, CancellationToken cancellationToken);
		Task<List<SupportCaseStaffDto>> StaffAsync(int staffCompanyId, int callerId, CancellationToken cancellationToken);
		Task<bool> CanOpenCaseForAsync(int companyId, CancellationToken cancellationToken);
		/// <summary>The company of the case, or null when there is no such case.</summary>
		Task<int?> CompanyOfAsync(int number, CancellationToken cancellationToken);
		Task<SupportCaseAdminDto?> ReadAsync(int number, CancellationToken cancellationToken);
		Task<SupportCaseSaveResult> SaveAsync(int staffCompanyId, int userId, int number, SupportCaseSaveDto request, CancellationToken cancellationToken);
		Task<SupportCaseSaveResult> AddNoteAsync(int userId, int number, string? body, CancellationToken cancellationToken);
	}

	public sealed class SupportCaseAdminService : ISupportCaseAdminService
	{
		private const int ExportMaxRows = 20_000;
		private const int PickerRows = 20;

		public SupportCaseAdminService(IRepository repository, ICompanySettingsService settings, TimeProvider time)
		{
			mRepository = repository;
			mSettings = settings;
			mTime = time;
		}

		public async Task<SupportCaseAdminPageDto> ListAsync(SupportCaseAdminQuery query, int page, CancellationToken cancellationToken)
		{
			var rows = Rows(query);
			var total = await rows.CountAsync(cancellationToken);
			var found = await Sorted(rows, query).Skip((page - 1) * SupportCaseLimits.PageSize).Take(SupportCaseLimits.PageSize).ToListAsync(cancellationToken);
			return new SupportCaseAdminPageDto { Cases = found.Select(ToRow).ToList(), Total = total };
		}

		public async Task<SupportCaseAdminSummaryDto> SummaryAsync(CancellationToken cancellationToken)
		{
			var cases = Cases();
			return new SupportCaseAdminSummaryDto
			{
				Open = await cases.CountAsync(c => c.StatusId == SupportCaseStatus.Open, cancellationToken),
				Waiting = await cases.CountAsync(c => c.StatusId == SupportCaseStatus.Waiting, cancellationToken),
				Overdue = await Overdue(cases).CountAsync(cancellationToken),
				Unassigned = await Unassigned(cases).CountAsync(cancellationToken),
			};
		}

		public async Task<SupportCaseExportDto> ExportAsync(SupportCaseAdminQuery query, CancellationToken cancellationToken)
		{
			var rows = Rows(query);
			var total = await rows.CountAsync(cancellationToken);
			var found = await Sorted(rows, query).Take(ExportMaxRows).ToListAsync(cancellationToken);
			var now = mTime.GetUtcNow().UtcDateTime;
			var text = new StringBuilder("\uFEFF").Append("Case,Account,Subject,Category,Priority,Agent,Status,Created (UTC),Age (days)\r\n");
			foreach (var r in found)
			{
				text.AppendJoin(',', $"CASE-{r.Case.Number}", AuditLogRules.CsvField(r.CompanyName), AuditLogRules.CsvField(r.Case.Title), CategoryNames[r.Case.CategoryId - 1],
					PriorityNames[r.Case.PriorityId - 1], AuditLogRules.CsvField(r.Assignee ?? "Unassigned"), StatusNames[r.Case.StatusId - 1],
					AuditLogRules.CsvInstant(r.Case.CreationDate), Math.Max(0, (int)(now - r.Case.CreationDate).TotalDays).ToString(CultureInfo.InvariantCulture)).Append("\r\n");
			}
			return new SupportCaseExportDto { FileName = "support-cases.csv", Csv = text.ToString(), Rows = found.Count, Total = total };
		}

		public async Task<List<SupportCaseCompanyDto>> CompaniesAsync(string? search, bool forNewCase, CancellationToken cancellationToken)
		{
			var companies = mRepository.GetQueryable<Company>().AsNoTracking();
			if (forNewCase) companies = companies.Where(c => c.StatusId != CompanyStatus.Archived);
			var term = Term(search);
			if (term != null) companies = companies.Where(c => EF.Functions.Collate(c.Name, "default").ToLower().Contains(term));
			return await companies.OrderBy(c => c.Name).ThenBy(c => c.Id).Take(PickerRows)
				.Select(c => new SupportCaseCompanyDto { Id = c.Id, Name = c.Name }).ToListAsync(cancellationToken);
		}

		public Task<bool> CanOpenCaseForAsync(int companyId, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<Company>(c => c.Id == companyId && c.StatusId != CompanyStatus.Archived).AsNoTracking().AnyAsync(cancellationToken);

		public async Task<SupportCaseContactsDto?> ContactsAsync(int companyId, string? search, CancellationToken cancellationToken)
		{
			if (!await CanOpenCaseForAsync(companyId, cancellationToken)) return null;
			var members = KioskPeople.Members(mRepository, companyId);
			var term = Term(search);
			if (term != null) members = members.Where(u => EF.Functions.Collate(u.DisplayName, "default").ToLower().Contains(term));
			return new SupportCaseContactsDto
			{
				TimeZone = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken),
				Contacts = await members.OrderBy(u => u.DisplayName).ThenBy(u => u.Id).Take(PickerRows)
					.Select(u => new SupportCaseContactDto { Name = u.DisplayName, Email = u.Email, Phone = u.Phone }).ToListAsync(cancellationToken),
			};
		}

		public Task<List<SupportCaseStaffDto>> StaffAsync(int staffCompanyId, int callerId, CancellationToken cancellationToken) =>
			KioskPeople.Members(mRepository, staffCompanyId).OrderBy(u => u.DisplayName).ThenBy(u => u.Id)
				.Select(u => new SupportCaseStaffDto { UserId = u.Id, Name = u.DisplayName, IsMe = u.Id == callerId }).ToListAsync(cancellationToken);

		public async Task<int?> CompanyOfAsync(int number, CancellationToken cancellationToken) =>
			await Cases().Where(c => c.Number == number).Select(c => (int?)c.CompanyId).SingleOrDefaultAsync(cancellationToken);

		public async Task<SupportCaseAdminDto?> ReadAsync(int number, CancellationToken cancellationToken)
		{
			var item = await Cases().SingleOrDefaultAsync(c => c.Number == number, cancellationToken);
			if (item == null) return null;
			var internals = await mRepository.GetQueryable<SupportCaseInternal>(i => i.CaseId == item.Id).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			var messages = await mRepository.GetQueryable<SupportCaseMessage>(m => m.CaseId == item.Id).AsNoTracking()
				.OrderBy(m => m.CreationDate).ThenBy(m => m.Id).ToListAsync(cancellationToken);
			var files = await mRepository.GetQueryable<SupportCaseFile>(f => f.CaseId == item.Id).AsNoTracking().OrderBy(f => f.Id).ToListAsync(cancellationToken);
			var changes = await mRepository.GetQueryable<SupportCaseChange>(c => c.CaseId == item.Id).AsNoTracking().OrderBy(c => c.Id).ToListAsync(cancellationToken);
			var notes = await mRepository.GetQueryable<SupportCaseNote>(n => n.CaseId == item.Id).AsNoTracking()
				.OrderBy(n => n.CreationDate).ThenBy(n => n.Id).ToListAsync(cancellationToken);

			var userIds = messages.Select(m => m.CreatedByUserId).Concat(notes.Select(n => n.CreatedByUserId)).Concat(changes.Select(c => c.ChangedByUserId))
				.Concat(changes.Where(c => c.FromUserId != null).Select(c => c.FromUserId!.Value)).Concat(changes.Where(c => c.ToUserId != null).Select(c => c.ToUserId!.Value))
				.Append(item.CreatedByUserId).Append(item.AssignedToUserId ?? 0).Distinct().ToList();
			var names = await NamesAsync(userIds, cancellationToken);
			var members = (await mRepository.GetQueryable<User2Company>(m => m.CompanyId == item.CompanyId && userIds.Contains(m.UserId)).AsNoTracking()
				.Select(m => m.UserId).ToListAsync(cancellationToken)).ToHashSet();
			string? Name(int? userId) => userId is { } id ? names.GetValueOrDefault(id) : null;

			return new SupportCaseAdminDto
			{
				Number = item.Number, Title = item.Title, Description = item.Description, CategoryId = item.CategoryId, PriorityId = item.PriorityId, StatusId = item.StatusId,
				CompanyName = await mRepository.GetQueryable<Company>(c => c.Id == item.CompanyId).AsNoTracking().Select(c => c.Name).FirstOrDefaultAsync(cancellationToken) ?? "",
				ContactName = item.ContactName, Email = item.Email, CcEmail = item.CcEmail, Phone = item.Phone, BestTimeId = item.BestTimeId, TimeZone = item.TimeZone,
				Remark = item.Remark, CreatedBy = Name(item.CreatedByUserId), AssignedToUserId = item.AssignedToUserId, AssignedTo = Name(item.AssignedToUserId),
				CreationDate = item.CreationDate, LastActivityDate = item.LastActivityDate,
				DepartmentId = internals?.DepartmentId, TypeId = internals?.TypeId, NextStepId = internals?.NextStepId, ColorTagId = internals?.ColorTagId,
				ManufacturerCase = internals?.ManufacturerCase, ShippingTicket = internals?.ShippingTicket, Installer = internals?.Installer, Memo = internals?.Memo,
				InternalVersion = internals == null ? null : WorkOrderRules.Version(internals.LatestUpdate),
				Messages = messages.Select(m => new SupportCaseAdminMessageDto
				{
					Id = m.Id, Body = m.Body, IsFromSupport = m.IsFromSupport, Author = Name(m.CreatedByUserId), CreationDate = m.CreationDate,
				}).ToList(),
				Reminder = await CaseReminderStore.ReadAsync(mRepository, item.Id, cancellationToken),
				Files = files.Select(SupportCaseFilesService.ToDto).ToList(),
				Changes = changes.Select(c => new SupportCaseChangeDto
				{
					Id = c.Id, KindId = c.KindId, FromId = c.FromId, ToId = c.ToId, FromUser = Name(c.FromUserId), ToUser = Name(c.ToUserId), Reason = c.Reason,
					IsFromSupport = !members.Contains(c.ChangedByUserId), By = Name(c.ChangedByUserId), CreationDate = c.CreationDate,
				}).ToList(),
				Notes = notes.Select(n => new SupportCaseNoteDto { Id = n.Id, Body = n.Body, Author = Name(n.CreatedByUserId), CreationDate = n.CreationDate }).ToList(),
			};
		}

		public async Task<SupportCaseSaveResult> SaveAsync(int staffCompanyId, int userId, int number, SupportCaseSaveDto request, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var manufacturer = Text(errors, "ManufacturerCase", request.ManufacturerCase, SupportCaseLimits.Internal);
			var shipping = Text(errors, "ShippingTicket", request.ShippingTicket, SupportCaseLimits.Internal);
			var installer = Text(errors, "Installer", request.Installer, SupportCaseLimits.Internal);
			var memo = Text(errors, "Memo", request.Memo, SupportCaseLimits.Memo);
			Code(errors, "PriorityId", request.PriorityId, SupportCasePriority.Max);
			Code(errors, "StatusId", request.StatusId, SupportCaseStatus.Max);
			Code(errors, "DepartmentId", request.DepartmentId, SupportCaseDepartment.Max);
			Code(errors, "TypeId", request.TypeId, SupportCaseType.Max);
			Code(errors, "NextStepId", request.NextStepId, SupportCaseNextStep.Max);
			Code(errors, "ColorTagId", request.ColorTagId, SupportCaseColorTag.Max);
			if (errors.Count > 0) return new(SupportCaseOutcome.Invalid, errors);

			var db = mRepository.DbContext;
			return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var locked = await db.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM support_case WHERE "Number" = {number} FOR UPDATE
					""").ToListAsync(cancellationToken);
				if (locked.Count == 0) return new SupportCaseSaveResult(SupportCaseOutcome.CaseNotFound);
				var id = locked[0];
				var item = await mRepository.GetQueryable<SupportCase>(c => c.Id == id).SingleAsync(cancellationToken);
				var row = await mRepository.GetQueryable<SupportCaseInternal>(i => i.CaseId == id).SingleOrDefaultAsync(cancellationToken);

				var statusDiffers = item.StatusId != request.StatusId;
				var priorityDiffers = item.PriorityId != request.PriorityId;
				var assigneeDiffers = item.AssignedToUserId != request.AssignedToUserId;
				var internalDiffers = (row?.DepartmentId, row?.TypeId, row?.NextStepId, row?.ColorTagId, row?.ManufacturerCase, row?.ShippingTicket, row?.Installer, row?.Memo)
					!= (request.DepartmentId, request.TypeId, request.NextStepId, request.ColorTagId, manufacturer, shipping, installer, memo);
				// Nothing to change is also a save that was sent again after a lost answer: no second history rows.
				if (!statusDiffers && !priorityDiffers && !assigneeDiffers && !internalDiffers) return new SupportCaseSaveResult(SupportCaseOutcome.Done);

				var changed = new List<string>();
				if (item.StatusId != request.SeenStatusId) changed.Add("Status");
				if (item.PriorityId != request.SeenPriorityId) changed.Add("Priority");
				if (item.AssignedToUserId != request.SeenAssignedToUserId) changed.Add("Assigned person");
				var internalsMoved = (row == null ? null : WorkOrderRules.Version(row.LatestUpdate)) != request.SeenInternalVersion;
				if (internalsMoved) changed.Add("Internal fields");
				if (changed.Count > 0)
				{
					var who = internalsMoved && row != null ? row.UpdatedByUserId : await mRepository.GetQueryable<SupportCaseChange>(c => c.CaseId == id
							&& c.KindId != SupportCaseChangeKind.Created).AsNoTracking().OrderByDescending(c => c.Id).Select(c => (int?)c.ChangedByUserId)
						.FirstOrDefaultAsync(cancellationToken);
					var name = who is { } by ? (await NamesAsync([by], cancellationToken)).GetValueOrDefault(by) : null;
					return new SupportCaseSaveResult(SupportCaseOutcome.CaseChanged, Changed: changed, ChangedBy: name);
				}
				// Someone already assigned who has left may stay.
				if (assigneeDiffers && request.AssignedToUserId is { } assignee
					&& !await KioskPeople.Members(mRepository, staffCompanyId).AnyAsync(u => u.Id == assignee, cancellationToken))
				{
					return new SupportCaseSaveResult(SupportCaseOutcome.Invalid, new Dictionary<string, string[]> { ["AssignedToUserId"] = ["That person cannot be assigned."] });
				}

				var now = mTime.GetUtcNow().UtcDateTime;
				void Record(SupportCaseChange change)
				{
					change.CaseId = id;
					change.ChangedByUserId = userId;
					change.CreationDate = now;
					mRepository.Create(change);
					// Only what the customer can see moves the last update; the internal fields below do not.
					item.LastActivityDate = now;
				}
				if (statusDiffers)
				{
					Record(new SupportCaseChange { KindId = SupportCaseChangeKind.Status, FromId = item.StatusId, ToId = request.StatusId });
					item.StatusId = request.StatusId;
				}
				if (priorityDiffers)
				{
					Record(new SupportCaseChange { KindId = SupportCaseChangeKind.Priority, FromId = item.PriorityId, ToId = request.PriorityId });
					item.PriorityId = request.PriorityId;
				}
				if (assigneeDiffers)
				{
					Record(new SupportCaseChange { KindId = SupportCaseChangeKind.Assignment, FromUserId = item.AssignedToUserId, ToUserId = request.AssignedToUserId });
					item.AssignedToUserId = request.AssignedToUserId;
				}
				if (internalDiffers)
				{
					var isNew = row == null;
					row ??= new SupportCaseInternal { CaseId = id, UpdatedByUserId = userId };
					(row.DepartmentId, row.TypeId, row.NextStepId, row.ColorTagId) = (request.DepartmentId, request.TypeId, request.NextStepId, request.ColorTagId);
					(row.ManufacturerCase, row.ShippingTicket, row.Installer, row.Memo) = (manufacturer, shipping, installer, memo);
					row.UpdatedByUserId = userId;
					if (isNew) mRepository.Create(row);
				}
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				return new SupportCaseSaveResult(SupportCaseOutcome.Done);
			});
		}

		public async Task<SupportCaseSaveResult> AddNoteAsync(int userId, int number, string? body, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var text = Text(errors, "Body", body, SupportCaseLimits.Body);
			if (text == null) errors.TryAdd("Body", ["Enter a note."]);
			if (errors.Count > 0) return new(SupportCaseOutcome.Invalid, errors);
			var id = await Cases().Where(c => c.Number == number).Select(c => (int?)c.Id).SingleOrDefaultAsync(cancellationToken);
			if (id == null) return new(SupportCaseOutcome.CaseNotFound);
			// The case row is left alone: a note must not move the last update.
			mRepository.Create(new SupportCaseNote { CaseId = id.Value, Body = text!, CreatedByUserId = userId, CreationDate = mTime.GetUtcNow().UtcDateTime });
			await mRepository.SaveAsync(cancellationToken);
			return new(SupportCaseOutcome.Done);
		}

		private sealed class Row
		{
			public required SupportCase Case { get; init; }
			public required string CompanyName { get; init; }
			public string? Creator { get; init; }
			public string? Assignee { get; init; }
		}

		private IQueryable<SupportCase> Cases() => mRepository.GetQueryable<SupportCase>().AsNoTracking();

		private static IQueryable<SupportCase> Unassigned(IQueryable<SupportCase> cases) =>
			cases.Where(c => c.AssignedToUserId == null && c.StatusId != SupportCaseStatus.Resolved && c.StatusId != SupportCaseStatus.Closed);

		/// <summary>
		/// Waiting for support for more than 3 days: from the first customer message after the last support message, or from the creation when support has never
		/// written. The figure, the filter and the export all use this.
		/// </summary>
		private IQueryable<SupportCase> Overdue(IQueryable<SupportCase> cases)
		{
			var limit = mTime.GetUtcNow().UtcDateTime.AddHours(-72);
			var messages = mRepository.GetQueryable<SupportCaseMessage>().AsNoTracking();
			return cases.Where(c => c.StatusId != SupportCaseStatus.Resolved && c.StatusId != SupportCaseStatus.Closed
				&& (messages.Any(m => m.CaseId == c.Id && m.IsFromSupport)
					? messages.Any(m => m.CaseId == c.Id && !m.IsFromSupport && m.CreationDate < limit
						&& !messages.Any(s => s.CaseId == c.Id && s.IsFromSupport && s.CreationDate >= m.CreationDate))
					: c.CreationDate < limit));
		}

		private IQueryable<Row> Rows(SupportCaseAdminQuery query)
		{
			var cases = Cases();
			if (query.CompanyId is { } company) cases = cases.Where(c => c.CompanyId == company);
			if (query.CategoryId is { } category) cases = cases.Where(c => c.CategoryId == category);
			if (query.StatusId is { } status) cases = cases.Where(c => c.StatusId == status);
			if (query.PriorityId is { } priority) cases = cases.Where(c => c.PriorityId == priority);
			if (query.Needs == "unassigned") cases = Unassigned(cases);
			if (query.Needs == "overdue") cases = Overdue(cases);

			var users = mRepository.GetQueryable<User>().AsNoTracking();
			var companies = mRepository.GetQueryable<Company>().AsNoTracking();
			var rows = cases.Select(c => new Row
			{
				Case = c,
				CompanyName = companies.Where(x => x.Id == c.CompanyId).Select(x => x.Name).FirstOrDefault() ?? "",
				Creator = users.Where(u => u.Id == c.CreatedByUserId).Select(u => u.DisplayName).FirstOrDefault(),
				Assignee = users.Where(u => u.Id == c.AssignedToUserId).Select(u => u.DisplayName).FirstOrDefault(),
			});

			var person = Term(query.Person);
			if (person != null)
			{
				var byCreator = query.Role != "assigned";
				var byAssignee = query.Role != "created";
				rows = rows.Where(r => (byCreator && ((r.Creator != null && EF.Functions.Collate(r.Creator, "default").ToLower().Contains(person))
						|| EF.Functions.Collate(r.Case.ContactName, "default").ToLower().Contains(person)))
					|| (byAssignee && r.Assignee != null && EF.Functions.Collate(r.Assignee, "default").ToLower().Contains(person)));
			}
			var search = Term(query.Search);
			if (search != null)
			{
				var digits = search.StartsWith("case-", StringComparison.Ordinal) ? search[5..] : search;
				var number = digits.Length > 0 && digits.All(char.IsAsciiDigit) ? digits : null;
				rows = rows.Where(r => (number != null && r.Case.Number.ToString().Contains(number))
					|| EF.Functions.Collate(r.Case.Title, "default").ToLower().Contains(search)
					|| EF.Functions.Collate(r.CompanyName, "default").ToLower().Contains(search));
			}
			return rows;
		}

		private static IQueryable<Row> Sorted(IQueryable<Row> rows, SupportCaseAdminQuery query)
		{
			var down = query.Descending;
			var sorted = query.Sort switch
			{
				"number" => down ? rows.OrderByDescending(r => r.Case.Number) : rows.OrderBy(r => r.Case.Number),
				"account" => down ? rows.OrderByDescending(r => r.CompanyName) : rows.OrderBy(r => r.CompanyName),
				"subject" => down ? rows.OrderByDescending(r => r.Case.Title) : rows.OrderBy(r => r.Case.Title),
				"category" => down ? rows.OrderByDescending(r => r.Case.CategoryId) : rows.OrderBy(r => r.Case.CategoryId),
				"priority" => down ? rows.OrderByDescending(r => r.Case.PriorityId) : rows.OrderBy(r => r.Case.PriorityId),
				"agent" => down ? rows.OrderByDescending(r => r.Assignee) : rows.OrderBy(r => r.Assignee),
				// The greater age is the earlier creation.
				"age" => down ? rows.OrderBy(r => r.Case.CreationDate) : rows.OrderByDescending(r => r.Case.CreationDate),
				"status" => down ? rows.OrderByDescending(r => r.Case.StatusId) : rows.OrderBy(r => r.Case.StatusId),
				_ => rows.OrderByDescending(r => r.Case.Number),
			};
			return sorted.ThenByDescending(r => r.Case.Number);
		}

		private static SupportCaseAdminRowDto ToRow(Row r) => new()
		{
			Number = r.Case.Number, CompanyName = r.CompanyName, Title = r.Case.Title, CategoryId = r.Case.CategoryId, PriorityId = r.Case.PriorityId,
			StatusId = r.Case.StatusId, AssignedTo = r.Assignee, CreationDate = r.Case.CreationDate,
		};

		private async Task<Dictionary<int, string>> NamesAsync(List<int> userIds, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking()
				.Select(u => new { u.Id, u.DisplayName }).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

		private static string? Term(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim().ToLower();

		private static string? Text(Dictionary<string, string[]> errors, string field, string? value, int max)
		{
			// PostgreSQL stores no null character.
			var text = value?.Replace("\0", "").Trim();
			if (string.IsNullOrEmpty(text)) return null;
			if (text.Length > max) errors.TryAdd(field, [$"At most {max} characters."]);
			return text;
		}

		private static void Code(Dictionary<string, string[]> errors, string field, short? value, short max)
		{
			if (value is { } code && (code < 1 || code > max)) errors.TryAdd(field, ["Select a value from the list."]);
		}

		private static readonly string[] CategoryNames = ["Technical", "Billing", "Feature Request", "Account", "Hardware", "Training", "Cancellation"];
		private static readonly string[] PriorityNames = ["Low", "Medium", "High", "Urgent"];
		private static readonly string[] StatusNames = ["Open", "In Progress", "Waiting", "Resolved", "Closed"];

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
	}
}
