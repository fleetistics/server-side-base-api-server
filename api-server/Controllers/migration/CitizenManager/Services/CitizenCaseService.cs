using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using api_server.AuditLogs;
using api_server.CompanySettings;
using api_server.FleetManagement;
using api_server.Inventory;
using api_server.Jobs;
using api_server.Services.Notifications;
using db_model.CitizenManager;
using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace api_server.CitizenManager
{
	public enum CitizenOutcome { Done, Invalid, CaseNotFound, CaseChanged, CaseClosed }

	public sealed record CitizenResult(CitizenOutcome Outcome, CitizenCaseDto? Case = null, IDictionary<string, string[]>? Errors = null);

	public interface ICitizenCaseService
	{
		Task<CitizenCasePageDto> ListAsync(int companyId, CitizenCaseQuery query, CancellationToken cancellationToken);
		Task<CitizenFiguresDto> FiguresAsync(int companyId, CancellationToken cancellationToken);
		/// <summary>Every matching case, newest first, as CSV with a byte order mark and without any name, email or phone of a reporter.</summary>
		Task<byte[]> ExportAsync(int companyId, CitizenCaseFilter filter, CancellationToken cancellationToken);
		Task<CitizenResult> GetAsync(int companyId, int id, CancellationToken cancellationToken);
		Task<CitizenResult> CreateAsync(int companyId, int userId, CitizenCaseCreateDto request, CancellationToken cancellationToken);
		Task<CitizenResult> SetStatusAsync(int companyId, int userId, int id, CitizenStatusDto request, CancellationToken cancellationToken);
		Task<CitizenResult> SetPriorityAsync(int companyId, int userId, int id, CitizenPriorityDto request, CancellationToken cancellationToken);
		Task<CitizenResult> SetDepartmentAsync(int companyId, int userId, int id, CitizenDepartmentDto request, CancellationToken cancellationToken);
		Task<CitizenResult> AddNoteAsync(int companyId, int userId, int id, CitizenNoteDto request, CancellationToken cancellationToken);
		/// <summary>Makes the case's one company task. A case that has a job answers with it, whatever the version.</summary>
		Task<CitizenResult> AssignJobAsync(int companyId, int userId, int id, CitizenJobDto request, CancellationToken cancellationToken);
	}

	public sealed partial class CitizenCaseService(IRepository repository, ICompanySettingsService settings, IJobService jobs, TimeProvider time) : ICitizenCaseService
	{
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): the numbering of citizen cases. The second key is the company id.</summary>
		private const int LockClass = 0x43544943; // "CTIC"

		private static readonly string[] StatusNames = ["New", "Triaged", "Assigned", "In Progress", "Resolved", "Closed"];
		private static readonly string[] PriorityNames = ["Low", "Medium", "High", "Urgent"];

		[GeneratedRegex(@"^CM-(\d{4})-(\d{1,9})$", RegexOptions.IgnoreCase)]
		private static partial Regex CaseNumber();

		private static string NumberOf(int year, int number) => string.Create(CultureInfo.InvariantCulture, $"CM-{year}-{number:D4}");

		private DateTime Now() => time.GetUtcNow().UtcDateTime;

		private async Task<TimeZoneInfo> ZoneAsync(int companyId, CancellationToken cancellationToken) =>
			AuditLogRules.ZoneOf(await settings.GetTimeZoneIdAsync(companyId, cancellationToken));

		private IQueryable<CitizenCase> Cases(int companyId) => repository.GetQueryable<CitizenCase>(c => c.CompanyId == companyId).AsNoTracking();

		/// <summary>The filters of the list and the export, all in SQL.</summary>
		private IQueryable<CitizenCase> Matching(int companyId, CitizenCaseFilter filter)
		{
			var cases = Cases(companyId);
			if (filter.Status is short status) cases = cases.Where(c => c.StatusId == status);
			if (!string.IsNullOrEmpty(filter.Area))
			{
				var inArea = CitizenLists.Categories.Where(c => c.AreaCode == filter.Area).Select(c => c.Code).ToList();
				cases = cases.Where(c => inArea.Contains(c.CategoryCode));
			}
			var search = filter.Search?.Trim();
			if (string.IsNullOrEmpty(search)) return cases;

			var like = $"%{search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
			var full = CaseNumber().Match(search);
			int? year = full.Success ? int.Parse(full.Groups[1].Value, CultureInfo.InvariantCulture) : null;
			var digits = full.Success ? full.Groups[2].Value : search;
			int? number = int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
			// Names are not stored: a name is found through its codes.
			var categories = CitizenLists.Categories.Where(c => c.Name.Contains(search, StringComparison.OrdinalIgnoreCase)).Select(c => c.Code).ToList();
			var subs = CitizenLists.Categories.SelectMany(c => c.Subs).Where(s => s.Name.Contains(search, StringComparison.OrdinalIgnoreCase)).Select(s => s.Code).ToList();
			return cases.Where(c => (number != null && c.Number == number && (year == null || c.Year == year))
				|| categories.Contains(c.CategoryCode) || subs.Contains(c.SubCode)
				|| EF.Functions.ILike(EF.Functions.Collate(c.Location, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(c.Description, "default"), like, "\\")
				|| (c.ReporterName != null && EF.Functions.ILike(EF.Functions.Collate(c.ReporterName, "default"), like, "\\")));
		}

		private static IQueryable<CitizenCase> Newest(IQueryable<CitizenCase> cases) => cases.OrderByDescending(c => c.CreationDate).ThenByDescending(c => c.Id);

		public async Task<CitizenCasePageDto> ListAsync(int companyId, CitizenCaseQuery query, CancellationToken cancellationToken)
		{
			var cases = Matching(companyId, query);
			var total = await cases.CountAsync(cancellationToken);
			// A page past the end is empty; the client moves to the last one.
			var skip = (long)(query.Page - 1) * query.PageSize;
			var rows = skip >= total ? [] : await Newest(cases).Skip((int)skip).Take(query.PageSize)
				.Select(c => new { c.Id, c.Year, c.Number, c.CategoryCode, c.SubCode, c.Location, c.IsAnonymous, c.ReporterName, c.PriorityId, c.StatusId, c.DepartmentCode, c.CreationDate })
				.ToListAsync(cancellationToken);
			return new CitizenCasePageDto
			{
				Total = total, Page = query.Page, PageSize = query.PageSize,
				Items = rows.Select(c => new CitizenCaseRowDto
				{
					Id = c.Id, Number = NumberOf(c.Year, c.Number), CategoryCode = c.CategoryCode, CategoryName = CitizenLists.CategoryName(c.CategoryCode),
					SubName = CitizenLists.SubName(c.CategoryCode, c.SubCode), Location = c.Location, IsAnonymous = c.IsAnonymous, ReporterName = c.ReporterName,
					PriorityId = c.PriorityId, StatusId = c.StatusId, DepartmentName = CitizenLists.DepartmentName(c.DepartmentCode), CreationDate = c.CreationDate,
				}).ToList(),
			};
		}

		public async Task<CitizenFiguresDto> FiguresAsync(int companyId, CancellationToken cancellationToken)
		{
			var counts = await Cases(companyId).GroupBy(c => new { c.CategoryCode, c.StatusId, c.PriorityId })
				.Select(g => new { g.Key.CategoryCode, g.Key.StatusId, g.Key.PriorityId, Count = g.Count() }).ToListAsync(cancellationToken);
			var open = counts.Where(c => c.StatusId < CitizenStatus.Resolved).ToList();
			return new CitizenFiguresDto
			{
				Open = open.Sum(c => c.Count),
				New = open.Where(c => c.StatusId == CitizenStatus.New).Sum(c => c.Count),
				UrgentOpen = open.Where(c => c.PriorityId == CitizenPriority.Urgent).Sum(c => c.Count),
				Resolved = counts.Where(c => c.StatusId >= CitizenStatus.Resolved).Sum(c => c.Count),
				Total = counts.Sum(c => c.Count),
				Areas = CitizenLists.Areas
					.Select(a => new CitizenAreaFigureDto { Code = a.Code, Name = a.Name, Open = open.Where(c => CitizenLists.Category(c.CategoryCode)?.AreaCode == a.Code).Sum(c => c.Count) })
					.Where(a => a.Open > 0).OrderByDescending(a => a.Open).ToList(),
			};
		}

		public async Task<byte[]> ExportAsync(int companyId, CitizenCaseFilter filter, CancellationToken cancellationToken)
		{
			var zone = await ZoneAsync(companyId, cancellationToken);
			var jobNumbers = repository.GetQueryable<Job>(j => j.CompanyId == companyId).AsNoTracking();
			var rows = await Newest(Matching(companyId, filter))
				.Select(c => new { Case = c, JobNumber = jobNumbers.Where(j => j.Id == c.JobId).Select(j => (int?)j.Number).FirstOrDefault() })
				.ToListAsync(cancellationToken);
			var csv = new StringBuilder("Case,Service area,Category,What describes it,Description,Location,Priority,Status,Department,Source,Submitted,Job\r\n");
			foreach (var row in rows)
			{
				var c = row.Case;
				csv.AppendJoin(',', new[]
				{
					NumberOf(c.Year, c.Number), CitizenLists.AreaName(c.CategoryCode), CitizenLists.CategoryName(c.CategoryCode), CitizenLists.SubName(c.CategoryCode, c.SubCode),
					c.Description, c.Location, PriorityNames[c.PriorityId - 1], StatusNames[c.StatusId - 1], CitizenLists.DepartmentName(c.DepartmentCode),
					c.SourceId == CitizenSource.Web ? "Web" : "Staff",
					TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(c.CreationDate, DateTimeKind.Utc), zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
					row.JobNumber == null ? null : $"JOB-{row.JobNumber}",
				}.Select(StockService.CsvField)).Append("\r\n");
			}
			return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
		}

		public async Task<CitizenResult> GetAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var row = await Cases(companyId).SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
			if (row == null) return new(CitizenOutcome.CaseNotFound);
			var events = await repository.GetQueryable<CitizenCaseEvent>(e => e.CaseId == id).AsNoTracking().OrderBy(e => e.Id).ToListAsync(cancellationToken);
			var files = await repository.GetQueryable<CitizenCaseFile>(f => f.CaseId == id).AsNoTracking().OrderBy(f => f.Id).ToListAsync(cancellationToken);
			var names = await JobContacts.NamesAsync(repository, events.Select(e => e.UserId).OfType<int>(), cancellationToken);
			var job = row.JobId == null ? null : await repository.GetQueryable<Job>(j => j.Id == row.JobId && j.CompanyId == companyId).AsNoTracking()
				.Select(j => new { j.Id, j.Number, j.StepId }).SingleOrDefaultAsync(cancellationToken);
			return new(CitizenOutcome.Done, new CitizenCaseDto
			{
				Id = row.Id, Number = NumberOf(row.Year, row.Number), AreaName = CitizenLists.AreaName(row.CategoryCode), CategoryCode = row.CategoryCode,
				CategoryName = CitizenLists.CategoryName(row.CategoryCode), SubName = CitizenLists.SubName(row.CategoryCode, row.SubCode), Description = row.Description,
				Location = row.Location, Latitude = row.Point?.Y, Longitude = row.Point?.X, IsAnonymous = row.IsAnonymous, ReporterName = row.ReporterName,
				ReporterEmail = row.ReporterEmail, ReporterPhone = row.ReporterPhone, PriorityId = row.PriorityId, StatusId = row.StatusId, DepartmentCode = row.DepartmentCode,
				SuggestedDepartmentCode = CitizenLists.Category(row.CategoryCode)?.DepartmentCode, SourceId = row.SourceId, CreationDate = row.CreationDate,
				JobId = job?.Id, JobNumber = job?.Number, JobStepName = job == null ? null : JobSteps.Name(job.StepId), Version = WorkOrderRules.Version(row.LatestUpdate),
				Files = files.Select(f => new CitizenCaseFileDto { Id = f.Id, KindId = f.KindId, Name = f.OriginalName, ContentType = f.ContentType, SizeBytes = f.SizeBytes }).ToList(),
				History = events.Select(e => new CitizenCaseHistoryDto
				{
					TypeId = e.TypeId, OldName = NameOfCode(e.TypeId, e.OldCode), NewName = NameOfCode(e.TypeId, e.NewCode), Note = e.Note,
					By = e.UserId is int u ? names.GetValueOrDefault(u) : null, Date = e.Date,
				}).ToList(),
			});
		}

		private static string? NameOfCode(short type, string? code)
		{
			if (code == null) return null;
			return type switch
			{
				CitizenEventType.Status => StatusNames[int.Parse(code, CultureInfo.InvariantCulture) - 1],
				CitizenEventType.Priority => PriorityNames[int.Parse(code, CultureInfo.InvariantCulture) - 1],
				CitizenEventType.Department => CitizenLists.DepartmentName(code),
				_ => code,
			};
		}

		private static string? Code(short? value) => value?.ToString(CultureInfo.InvariantCulture);

		private void Record(int caseId, short type, int userId, DateTime now, string? oldCode = null, string? newCode = null, string? note = null) =>
			repository.Create(new CitizenCaseEvent { CaseId = caseId, TypeId = type, OldCode = oldCode, NewCode = newCode, Note = note, UserId = userId, Date = now });

		public async Task<CitizenResult> CreateAsync(int companyId, int userId, CitizenCaseCreateDto request, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			void Bad(string field, string message) => errors.TryAdd(field, [message]);
			string? Text(string field, string? value, int length)
			{
				var text = JobText.Clean(value);
				if (text?.Length > length) Bad(field, $"At most {length:N0} characters.");
				return text;
			}

			var category = CitizenLists.Category(request.CategoryCode);
			if (category == null) Bad("CategoryCode", "Choose a category.");
			else if (category.Subs.All(s => s.Code != request.SubCode)) Bad("SubCode", "Choose what describes it best.");
			var description = Text("Description", request.Description, CitizenLimits.Description);
			if (description == null) Bad("Description", "Describe the problem.");
			var location = Text("Location", request.Location, CitizenLimits.Location);
			if (location == null) Bad("Location", "Enter the location.");
			var priority = request.PriorityId ?? CitizenPriority.Medium;
			if (priority is < CitizenPriority.Low or > CitizenPriority.Urgent) Bad("PriorityId", "Choose a priority.");
			Point? point = null;
			if (request.Latitude != null || request.Longitude != null)
			{
				if (request.Latitude is double lat && request.Longitude is double lon && lat is >= -90 and <= 90 && lon is >= -180 and <= 180)
					point = new Point(lon, lat) { SRID = 4326 };
				else Bad("Location", "The point is not valid.");
			}

			var name = Text("ReporterName", request.ReporterName, CitizenLimits.Name);
			var email = Text("ReporterEmail", request.ReporterEmail, CitizenLimits.Email);
			var phone = Text("ReporterPhone", request.ReporterPhone, CitizenLimits.Phone);
			if (request.IsAnonymous)
			{
				// Refused, not silently dropped.
				const string refused = "An anonymous case has no contact data.";
				if (name != null) Bad("ReporterName", refused);
				if (email != null) Bad("ReporterEmail", refused);
				if (phone != null) Bad("ReporterPhone", refused);
			}
			else
			{
				if (name == null) Bad("ReporterName", "Enter the name, or make the case anonymous.");
				if (email != null && !UserEmailDestinationResolver.IsBareAddress(email)) Bad("ReporterEmail", "Enter a valid email address.");
			}
			if (errors.Count > 0) return new(CitizenOutcome.Invalid, Errors: errors);

			var zone = await ZoneAsync(companyId, cancellationToken);
			var id = await StockTransactions.RunAsync(repository, async () =>
			{
				await repository.DbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);
				var now = Now();
				var year = (short)TimeZoneInfo.ConvertTimeFromUtc(now, zone).Year;
				var last = await Cases(companyId).Where(c => c.Year == year).MaxAsync(c => (int?)c.Number, cancellationToken) ?? 0;
				var row = new CitizenCase
				{
					CompanyId = companyId, Year = year, Number = last + 1, CategoryCode = category!.Code, SubCode = request.SubCode!, Description = description!, Location = location!,
					Point = point, IsAnonymous = request.IsAnonymous, ReporterName = name, ReporterEmail = email, ReporterPhone = phone, PriorityId = priority,
					StatusId = CitizenStatus.New, SourceId = CitizenSource.Staff, CreatedByUserId = userId, CreationDate = now,
				};
				repository.Create(row);
				await repository.SaveAsync(cancellationToken);
				Record(row.Id, CitizenEventType.Created, userId, now);
				await repository.SaveAsync(cancellationToken);
				return (row.Id, true);
			}, cancellationToken);
			return await GetAsync(companyId, id, cancellationToken);
		}

		/// <summary>The case, locked until the transaction ends; null when the company has none.</summary>
		private async Task<CitizenCase?> LockAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			await repository.DbContext.Database.SqlQuery<int>($"""
				SELECT "Id" AS "Value" FROM citizen_case WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE
				""").ToListAsync(cancellationToken);
			return await repository.GetQueryable<CitizenCase>(c => c.Id == id && c.CompanyId == companyId).SingleOrDefaultAsync(cancellationToken);
		}

		/// <summary>One change of status, priority or department on the version the user saw. A change to what is already there does nothing.</summary>
		private async Task<CitizenResult> ChangeAsync(int companyId, int id, string? version, Action<CitizenCase, DateTime> change, CancellationToken cancellationToken)
		{
			var outcome = await StockTransactions.RunAsync(repository, async () =>
			{
				var row = await LockAsync(companyId, id, cancellationToken);
				if (row == null) return (CitizenOutcome.CaseNotFound, false);
				if (WorkOrderRules.Version(row.LatestUpdate) != version?.Trim()) return (CitizenOutcome.CaseChanged, false);
				change(row, Now());
				await repository.SaveAsync(cancellationToken);
				return (CitizenOutcome.Done, true);
			}, cancellationToken);
			return outcome == CitizenOutcome.Done ? await GetAsync(companyId, id, cancellationToken) : new(outcome);
		}

		private static CitizenResult Invalid(string field, string message) => new(CitizenOutcome.Invalid, Errors: new Dictionary<string, string[]> { [field] = [message] });

		public Task<CitizenResult> SetStatusAsync(int companyId, int userId, int id, CitizenStatusDto request, CancellationToken cancellationToken)
		{
			if (request.StatusId is < CitizenStatus.New or > CitizenStatus.Closed) return Task.FromResult(Invalid("StatusId", "Choose a status."));
			return ChangeAsync(companyId, id, request.Version, (row, now) =>
			{
				if (row.StatusId == request.StatusId) return;
				Record(id, CitizenEventType.Status, userId, now, Code(row.StatusId), Code(request.StatusId));
				row.StatusId = request.StatusId;
			}, cancellationToken);
		}

		public Task<CitizenResult> SetPriorityAsync(int companyId, int userId, int id, CitizenPriorityDto request, CancellationToken cancellationToken)
		{
			if (request.PriorityId is < CitizenPriority.Low or > CitizenPriority.Urgent) return Task.FromResult(Invalid("PriorityId", "Choose a priority."));
			return ChangeAsync(companyId, id, request.Version, (row, now) =>
			{
				if (row.PriorityId == request.PriorityId) return;
				Record(id, CitizenEventType.Priority, userId, now, Code(row.PriorityId), Code(request.PriorityId));
				row.PriorityId = request.PriorityId;
			}, cancellationToken);
		}

		public Task<CitizenResult> SetDepartmentAsync(int companyId, int userId, int id, CitizenDepartmentDto request, CancellationToken cancellationToken)
		{
			var department = string.IsNullOrEmpty(request.DepartmentCode) ? null : request.DepartmentCode;
			if (department != null && CitizenLists.Departments.All(d => d.Code != department)) return Task.FromResult(Invalid("DepartmentCode", "Choose a department."));
			return ChangeAsync(companyId, id, request.Version, (row, now) =>
			{
				if (row.DepartmentCode == department) return;
				Record(id, CitizenEventType.Department, userId, now, row.DepartmentCode, department);
				row.DepartmentCode = department;
				if (department != null) MoveToAssigned(row, userId, now);
			}, cancellationToken);
		}

		/// <summary>A New or Triaged case becomes Assigned; a later status stays.</summary>
		private void MoveToAssigned(CitizenCase row, int userId, DateTime now)
		{
			if (row.StatusId > CitizenStatus.Triaged) return;
			Record(row.Id, CitizenEventType.Status, userId, now, Code(row.StatusId), Code(CitizenStatus.Assigned));
			row.StatusId = CitizenStatus.Assigned;
		}

		public async Task<CitizenResult> AddNoteAsync(int companyId, int userId, int id, CitizenNoteDto request, CancellationToken cancellationToken)
		{
			var text = JobText.Clean(request.Text);
			if (text == null) return Invalid("Text", "Enter the note.");
			if (text.Length > CitizenLimits.Note) return Invalid("Text", $"At most {CitizenLimits.Note:N0} characters.");
			if (!await Cases(companyId).AnyAsync(c => c.Id == id, cancellationToken)) return new(CitizenOutcome.CaseNotFound);
			await StockTransactions.RunAsync(repository, async () =>
			{
				Record(id, CitizenEventType.Note, userId, Now(), note: text);
				await repository.SaveAsync(cancellationToken);
				return (true, true);
			}, cancellationToken);
			return await GetAsync(companyId, id, cancellationToken);
		}

		public async Task<CitizenResult> AssignJobAsync(int companyId, int userId, int id, CitizenJobDto request, CancellationToken cancellationToken)
		{
			var result = await StockTransactions.RunAsync<CitizenResult>(repository, async () =>
			{
				// The case first, then the job: the second of two users waits and then finds the job.
				var row = await LockAsync(companyId, id, cancellationToken);
				if (row == null) return (new(CitizenOutcome.CaseNotFound), false);
				if (row.JobId != null) return (new(CitizenOutcome.Done), false);
				if (WorkOrderRules.Version(row.LatestUpdate) != request.Version?.Trim()) return (new(CitizenOutcome.CaseChanged), false);
				if (row.StatusId >= CitizenStatus.Resolved) return (new(CitizenOutcome.CaseClosed), false);

				var number = NumberOf(row.Year, row.Number);
				// Never the reporter's name, phone or email.
				var job = await jobs.CreateTaskInTransactionAsync(companyId, userId, new CompanyTaskDraft(
					$"{CitizenLists.CategoryName(row.CategoryCode)} – {CitizenLists.SubName(row.CategoryCode, row.SubCode)}", row.Location,
					$"{row.Description}\n\nLocation: {row.Location}\nCitizen case: {number}", request.PlannedDate, request.PlannedTime, request.AssigneeUserId,
					$"From citizen case {number}"), cancellationToken);
				if (job.Outcome != JobOutcome.Done) return (new(CitizenOutcome.Invalid, Errors: job.Errors), false);

				var now = Now();
				row.JobId = job.Value!.Id;
				Record(id, CitizenEventType.Job, userId, now, note: $"JOB-{job.Value.Number}");
				MoveToAssigned(row, userId, now);
				await repository.SaveAsync(cancellationToken);
				return (new(CitizenOutcome.Done), true);
			}, cancellationToken);
			return result.Outcome == CitizenOutcome.Done ? await GetAsync(companyId, id, cancellationToken) : result;
		}
	}
}
