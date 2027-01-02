using api_server.CompanySettings;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.Training;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Training
{
	public enum AssignmentOutcome { Done, TrainingAdminOnly, Invalid, AssignmentNotFound, AssignmentChanged, NobodyToAssign }

	public sealed record AssignmentResult<T>(AssignmentOutcome Outcome, T? Value = default, Dictionary<string, string[]>? Errors = null);

	public interface ITrainingAssignmentService
	{
		Task<AssignmentResult<AssignmentSummaryDto>> SummaryAsync(int userId, int companyId, CancellationToken cancellationToken);
		Task<AssignmentResult<List<AssignmentCourseRowDto>>> CoursesAsync(int userId, int companyId, CancellationToken cancellationToken);
		Task<AssignmentResult<AssignmentCourseDto>> CourseAsync(int userId, int companyId, string courseId, CancellationToken cancellationToken);
		Task<AssignmentResult<AssignmentPeoplePageDto>> PeopleAsync(int userId, int companyId, string? search, bool overdueOnly, int page, CancellationToken cancellationToken, bool openOnly = false);
		Task<AssignmentResult<AssignmentOptionsDto>> OptionsAsync(int userId, int companyId, CancellationToken cancellationToken);
		Task<AssignmentResult<List<AssignmentMemberDto>>> MembersAsync(int userId, int companyId, string? search, CancellationToken cancellationToken);
		Task<AssignmentResult<CreateAssignmentResultDto>> CreateAsync(int userId, int companyId, CreateAssignmentDto request, CancellationToken cancellationToken);
		Task<AssignmentResult<bool>> ChangeDueDateAsync(int userId, int companyId, int id, ChangeAssignmentDueDateDto request, CancellationToken cancellationToken);
		Task<AssignmentResult<bool>> CancelAsync(int userId, int companyId, int id, CancelAssignmentDto request, CancellationToken cancellationToken);
		/// <summary>The caller's own assignments that are not passed.</summary>
		Task<List<MyAssignmentDto>> MyAsync(int userId, int companyId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Course assignments of a company. A person counts with the latest assignment that is not cancelled, per course, while they are a member; a course that
	/// left the catalog counts nowhere. States come from <see cref="AssignmentRules"/> and the real attempts.
	/// </summary>
	public sealed class TrainingAssignmentService(IRepository repository, ITrainingAccess access, api_server.OrgAccess.IOrgAccessService orgAccess, ICompanySettingsService settings, TimeProvider time) : ITrainingAssignmentService
	{
		private const int LockClass = 124_001;
		private const int PageSize = 20;
		private const int PickerRows = 20;
		private const int NamedInError = 3;

		private sealed record Counted(int UserId, TrainingAssignment Assignment, TrainingCourse Course, AssignmentStanding Standing);

		/// <summary>The assignments of a company with their people and the attempts needed to judge them, loaded once per request.</summary>
		private sealed record Book(List<TrainingAssignment> Assignments, ILookup<int, int> People, ILookup<(int UserId, string CourseId), TrainingAttempt> Attempts, DateOnly Today)
		{
			public AssignmentStanding StandingOf(TrainingAssignment a, int userId) =>
				AssignmentRules.StandingOf(Attempts[(userId, a.CourseId)].ToList(), TrainingCourseCatalog.Find(a.CourseId)?.Version, a.CreationDate, a.DueDate, Today);

			/// <summary>The latest assignment not cancelled per member and course that is in the catalog.</summary>
			public List<Counted> CountedFor(IReadOnlySet<int> members)
			{
				var latest = new Dictionary<(int, string), TrainingAssignment>();
				foreach (var a in Assignments.Where(a => a.CanceledDate == null && TrainingCourseCatalog.Find(a.CourseId) != null).OrderBy(a => a.Id))
				{
					foreach (var userId in People[a.Id].Where(members.Contains)) latest[(userId, a.CourseId)] = a;
				}
				return latest.Select(p => new Counted(p.Key.Item1, p.Value, TrainingCourseCatalog.Find(p.Value.CourseId)!, StandingOf(p.Value, p.Key.Item1))).ToList();
			}
		}

		private IQueryable<TrainingAssignment> Assignments(int companyId) => repository.GetQueryable<TrainingAssignment>(a => a.CompanyId == companyId).AsNoTracking();

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _);

		private async Task<Book> LoadAsync(int companyId, CancellationToken cancellationToken, string? courseId = null, int? onlyUser = null)
		{
			var query = Assignments(companyId);
			if (courseId != null) query = query.Where(a => a.CourseId == courseId);
			var people = repository.GetQueryable<TrainingAssignmentPerson>(p => p.CompanyId == companyId).AsNoTracking();
			if (onlyUser != null) people = people.Where(p => p.UserId == onlyUser);
			var assignments = await query.ToListAsync(cancellationToken);
			var ids = assignments.Select(a => a.Id).ToList();
			var rows = await people.Where(p => ids.Contains(p.AssignmentId)).ToListAsync(cancellationToken);
			var userIds = rows.Select(p => p.UserId).Distinct().ToList();
			var courses = assignments.Select(a => a.CourseId).Distinct().ToList();
			return new Book(assignments, rows.ToLookup(p => p.AssignmentId, p => p.UserId),
				await AttemptsAsync(companyId, userIds, courses, cancellationToken), await TodayAsync(companyId, cancellationToken));
		}

		private async Task<ILookup<(int, string), TrainingAttempt>> AttemptsAsync(int companyId, List<int> userIds, List<string> courses, CancellationToken cancellationToken) =>
			(await repository.GetQueryable<TrainingAttempt>(a => a.CompanyId == companyId && userIds.Contains(a.UserId) && courses.Contains(a.CourseId)).AsNoTracking().ToListAsync(cancellationToken))
				.ToLookup(a => (a.UserId, a.CourseId));

		private async Task<Dictionary<int, string>> MemberNamesAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			var names = new Dictionary<int, string>();
			foreach (var m in await TrainingMembers.SeenAsync(repository, orgAccess, userId, companyId, cancellationToken)) names[m.UserId] = m.Name;
			return names;
		}

		private async Task<bool> IsAdminAsync(int userId, int companyId, CancellationToken cancellationToken) =>
			(await access.GetCallerAsync(userId, companyId, cancellationToken)).IsAdmin;

		/// <summary>A limited person sees the assignments that hold somebody of their level, and the ones they made.</summary>
		private async Task<List<TrainingAssignment>> SeenAssignmentsAsync(int userId, int companyId, Book book, IReadOnlyDictionary<int, string> members, CancellationToken cancellationToken) =>
			(await orgAccess.ReachAsync(companyId, userId, cancellationToken)).IsAll
				? book.Assignments
				: book.Assignments.Where(a => a.CreatedByUserId == userId || book.People[a.Id].Any(members.ContainsKey)).ToList();

		private static int? Rate(int passed, int all) => all == 0 ? null : passed * 100 / all;

		/// <summary>An assignment that the Open figure counts; the people filter uses the same rule.</summary>
		private static bool IsOpen(short stateId) => stateId != AssignmentState.Passed;

		public async Task<AssignmentResult<AssignmentSummaryDto>> SummaryAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			if (!await IsAdminAsync(userId, companyId, cancellationToken)) return new(AssignmentOutcome.TrainingAdminOnly);
			var names = await MemberNamesAsync(userId, companyId, cancellationToken);
			var counted = (await LoadAsync(companyId, cancellationToken)).CountedFor(names.Keys.ToHashSet());
			var passed = counted.Count(c => c.Standing.StateId == AssignmentState.Passed);
			return new(AssignmentOutcome.Done, new AssignmentSummaryDto
			{
				CoursesAssigned = counted.Select(c => c.Course.Id).Distinct().Count(),
				CompletionRate = Rate(passed, counted.Count),
				Open = counted.Count(c => IsOpen(c.Standing.StateId)),
				PeopleOverdue = counted.Where(c => c.Standing.StateId == AssignmentState.Overdue).Select(c => c.UserId).Distinct().Count(),
			});
		}

		public async Task<AssignmentResult<List<AssignmentCourseRowDto>>> CoursesAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			if (!await IsAdminAsync(userId, companyId, cancellationToken)) return new(AssignmentOutcome.TrainingAdminOnly);
			var names = await MemberNamesAsync(userId, companyId, cancellationToken);
			var book = await LoadAsync(companyId, cancellationToken);
			var counted = book.CountedFor(names.Keys.ToHashSet()).ToLookup(c => c.Course.Id);
			var rows = (await SeenAssignmentsAsync(userId, companyId, book, names, cancellationToken)).GroupBy(a => a.CourseId).Select(g =>
			{
				var course = TrainingCourseCatalog.Find(g.Key);
				var people = counted[g.Key].ToList();
				var passed = people.Count(c => c.Standing.StateId == AssignmentState.Passed);
				return new AssignmentCourseRowDto
				{
					CourseId = g.Key, Title = course?.Title ?? g.OrderByDescending(a => a.Id).First().CourseTitle, Track = course?.Track, Available = course != null,
					Assigned = people.Count, Passed = passed, Rate = Rate(passed, people.Count), Overdue = people.Count(c => c.Standing.StateId == AssignmentState.Overdue),
				};
			}).OrderBy(r => r.Title, StringComparer.OrdinalIgnoreCase).ToList();
			return new(AssignmentOutcome.Done, rows);
		}

		public async Task<AssignmentResult<AssignmentCourseDto>> CourseAsync(int userId, int companyId, string courseId, CancellationToken cancellationToken)
		{
			if (!await IsAdminAsync(userId, companyId, cancellationToken)) return new(AssignmentOutcome.TrainingAdminOnly);
			var book = await LoadAsync(companyId, cancellationToken, courseId);
			var members = await MemberNamesAsync(userId, companyId, cancellationToken);
			var shown = await SeenAssignmentsAsync(userId, companyId, book, members, cancellationToken);
			if (shown.Count == 0) return new(AssignmentOutcome.AssignmentNotFound);
			var ids = shown.Select(a => a.Id).ToList();
			var changes = await repository.GetQueryable<TrainingAssignmentChange>(c => c.CompanyId == companyId && ids.Contains(c.AssignmentId)).AsNoTracking().ToListAsync(cancellationToken);
			// The people who made and changed them may have left the company.
			var actors = shown.Select(a => a.CreatedByUserId).Concat(changes.Select(c => c.UserId)).Distinct().ToList();
			var actorNames = await repository.GetQueryable<User>(u => actors.Contains(u.Id)).AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
			var course = TrainingCourseCatalog.Find(courseId);
			var byAssignment = changes.ToLookup(c => c.AssignmentId);
			return new(AssignmentOutcome.Done, new AssignmentCourseDto
			{
				CourseId = courseId,
				Title = course?.Title ?? shown.OrderByDescending(a => a.Id).First().CourseTitle,
				Available = course != null,
				Assignments = shown.OrderByDescending(a => a.Id).Select(a =>
				{
					var states = book.People[a.Id].Where(members.ContainsKey).Select(u => book.StandingOf(a, u).StateId).ToList();
					return new AssignmentDto
					{
						Id = a.Id, DueDate = a.DueDate, AudienceId = a.AudienceId, CreatedBy = actorNames.GetValueOrDefault(a.CreatedByUserId) ?? "", CreationDate = a.CreationDate,
						CanceledDate = a.CanceledDate, Version = a.Version,
						NotStarted = states.Count(s => s == AssignmentState.NotStarted), InProgress = states.Count(s => s == AssignmentState.InProgress),
						Overdue = states.Count(s => s == AssignmentState.Overdue), Passed = states.Count(s => s == AssignmentState.Passed),
						Changes = byAssignment[a.Id].OrderByDescending(c => c.Id).Select(c => new AssignmentChangeDto
						{
							KindId = c.KindId, FromDate = c.FromDate, ToDate = c.ToDate, By = actorNames.GetValueOrDefault(c.UserId) ?? "", Date = c.Date,
						}).ToList(),
					};
				}).ToList(),
			});
		}

		public async Task<AssignmentResult<AssignmentPeoplePageDto>> PeopleAsync(int userId, int companyId, string? search, bool overdueOnly, int page, CancellationToken cancellationToken, bool openOnly = false)
		{
			if (!await IsAdminAsync(userId, companyId, cancellationToken)) return new(AssignmentOutcome.TrainingAdminOnly);
			var names = await MemberNamesAsync(userId, companyId, cancellationToken);
			var people = (await LoadAsync(companyId, cancellationToken)).CountedFor(names.Keys.ToHashSet()).GroupBy(c => c.UserId).Select(g => new AssignmentPersonDto
			{
				UserId = g.Key,
				Name = names[g.Key],
				Open = g.Count(c => IsOpen(c.Standing.StateId)),
				Overdue = g.Count(c => c.Standing.StateId == AssignmentState.Overdue),
				Passed = g.Count(c => c.Standing.StateId == AssignmentState.Passed),
				Courses = g.OrderBy(c => c.Standing.StateId == AssignmentState.Passed).ThenBy(c => c.Assignment.DueDate).ThenBy(c => c.Course.Title).Select(c => new AssignmentPersonCourseDto
				{
					CourseId = c.Course.Id, Title = c.Course.Title, StateId = c.Standing.StateId, DueDate = c.Assignment.DueDate, PassedAt = c.Standing.PassedAt, BestScore = c.Standing.BestScore,
				}).ToList(),
			}).ToList();
			var term = search?.Trim();
			var matching = people.Where(p => (string.IsNullOrEmpty(term) || p.Name.Contains(term, StringComparison.OrdinalIgnoreCase)) && (!overdueOnly || p.Overdue > 0) && (!openOnly || p.Open > 0))
				.OrderByDescending(p => p.Overdue > 0).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.UserId).ToList();
			return new(AssignmentOutcome.Done, new AssignmentPeoplePageDto
			{
				People = matching.Skip((page - 1) * PageSize).Take(PageSize).ToList(), Total = matching.Count, All = people.Count,
			});
		}

		public async Task<AssignmentResult<AssignmentOptionsDto>> OptionsAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			if (!await IsAdminAsync(userId, companyId, cancellationToken)) return new(AssignmentOutcome.TrainingAdminOnly);
			var zone = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			return new(AssignmentOutcome.Done, new AssignmentOptionsDto
			{
				TimeZone = zone,
				Today = CompanyToday.In(zone, time.GetUtcNow(), out _),
				Courses = TrainingCourseCatalog.Courses.Select(c => new AssignmentCourseOptionDto { CourseId = c.Id, Title = c.Title, Track = c.Track, Minutes = c.Minutes }).ToList(),
			});
		}

		public async Task<AssignmentResult<List<AssignmentMemberDto>>> MembersAsync(int userId, int companyId, string? search, CancellationToken cancellationToken)
		{
			if (!await IsAdminAsync(userId, companyId, cancellationToken)) return new(AssignmentOutcome.TrainingAdminOnly);
			var term = search?.Trim();
			var names = await MemberNamesAsync(userId, companyId, cancellationToken);
			return new(AssignmentOutcome.Done, names.Where(m => string.IsNullOrEmpty(term) || m.Value.Contains(term, StringComparison.OrdinalIgnoreCase))
				.OrderBy(m => m.Value, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.Key).Take(PickerRows).Select(m => new AssignmentMemberDto { Id = m.Key, Name = m.Value }).ToList());
		}

		private static Dictionary<string, string[]> Error(string field, string message) => new() { [field] = [message] };

		private static string? DueDateProblem(DateOnly? due, DateOnly today) =>
			due == null ? "Enter the due date."
			: due < today ? "The due date cannot be in the past."
			: due > today.AddYears(TrainingAssignmentLimits.YearsAhead) ? $"The due date can be at most {TrainingAssignmentLimits.YearsAhead} years ahead."
			: null;

		public async Task<AssignmentResult<CreateAssignmentResultDto>> CreateAsync(int userId, int companyId, CreateAssignmentDto request, CancellationToken cancellationToken)
		{
			if (!await IsAdminAsync(userId, companyId, cancellationToken)) return new(AssignmentOutcome.TrainingAdminOnly);
			var course = TrainingCourseCatalog.Find(request.CourseId);
			var today = await TodayAsync(companyId, cancellationToken);
			var chosen = request.UserIds?.Distinct().ToList() ?? [];
			var errors = new Dictionary<string, string[]>();
			if (course == null) errors["CourseId"] = ["Choose a course."];
			if (request.AudienceId is < TrainingAudience.Everyone or > TrainingAudience.Chosen) errors["AudienceId"] = ["Choose who takes the course."];
			if (request.AudienceId == TrainingAudience.Chosen && chosen.Count is 0 or > TrainingAssignmentLimits.ChosenPeople) errors["UserIds"] = [$"Choose 1 to {TrainingAssignmentLimits.ChosenPeople} people."];
			if (DueDateProblem(request.DueDate, today) is { } problem) errors["DueDate"] = [problem];
			if (errors.Count > 0) return new(AssignmentOutcome.Invalid, Errors: errors);

			var names = await MemberNamesAsync(userId, companyId, cancellationToken);
			var candidates = request.AudienceId == TrainingAudience.Chosen ? chosen : names.Keys.ToList();
			if (candidates.Any(id => !names.ContainsKey(id))) return new(AssignmentOutcome.Invalid, Errors: Error("UserIds", "Someone you chose is no longer a member of the company."));
			if (course!.Track == TrainingTrack.Admins)
			{
				// Only a training admin can take the course. Asked before the transaction: it reads each person's menu.
				var admins = new List<int>();
				var others = new List<int>();
				foreach (var id in candidates) (await access.IsAdminAsync(id, companyId, cancellationToken) ? admins : others).Add(id);
				if (request.AudienceId == TrainingAudience.Chosen && others.Count > 0)
				{
					var named = string.Join(", ", others.Take(NamedInError).Select(id => names[id])) + (others.Count > NamedInError ? $" and {others.Count - NamedInError} more" : "");
					return new(AssignmentOutcome.Invalid, Errors: Error("UserIds", $"This course is for training admins only. Not admins: {named}."));
				}
				candidates = admins;
			}

			var db = repository.DbContext;
			return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				// Two admins of one company wait for each other, so nobody is assigned twice.
				await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);
				var now = time.GetUtcNow().UtcDateTime;
				var book = await LoadAsync(companyId, cancellationToken, course.Id);
				var people = candidates;
				if (request.AudienceId == TrainingAudience.NotPassed)
				{
					var attempts = await AttemptsAsync(companyId, candidates, [course.Id], cancellationToken);
					people = candidates.Where(id => AssignmentRules.StandingOf(attempts[(id, course.Id)].ToList(), course.Version, now, request.DueDate!.Value, today).StateId != AssignmentState.Passed).ToList();
				}
				var open = book.Assignments.Where(a => a.CanceledDate == null)
					.SelectMany(a => book.People[a.Id].Where(u => book.StandingOf(a, u).StateId != AssignmentState.Passed)).ToHashSet();
				var assigned = people.Where(id => !open.Contains(id)).ToList();
				if (assigned.Count == 0) return new AssignmentResult<CreateAssignmentResultDto>(AssignmentOutcome.NobodyToAssign);

				var assignment = new TrainingAssignment
				{
					CompanyId = companyId, CourseId = course.Id, CourseTitle = course.Title, AudienceId = request.AudienceId, DueDate = request.DueDate!.Value,
					CreatedByUserId = userId, CreationDate = now,
				};
				repository.Create(assignment);
				await repository.SaveAsync(cancellationToken);
				foreach (var id in assigned) repository.Create(new TrainingAssignmentPerson { AssignmentId = assignment.Id, UserId = id, CompanyId = companyId });
				await repository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				return new(AssignmentOutcome.Done, new CreateAssignmentResultDto { Id = assignment.Id, Assigned = assigned.Count, Skipped = people.Count - assigned.Count });
			});
		}

		public async Task<AssignmentResult<bool>> ChangeDueDateAsync(int userId, int companyId, int id, ChangeAssignmentDueDateDto request, CancellationToken cancellationToken)
		{
			if (!await IsAdminAsync(userId, companyId, cancellationToken)) return new(AssignmentOutcome.TrainingAdminOnly);
			var today = await TodayAsync(companyId, cancellationToken);
			return await ChangeAsync(userId, companyId, id, request.Version, assignment =>
			{
				if (TrainingCourseCatalog.Find(assignment.CourseId) == null) return new(AssignmentOutcome.Invalid, Errors: Error("DueDate", "This course is no longer available. The assignment can only be cancelled."));
				if (DueDateProblem(request.DueDate, today) is { } problem) return new(AssignmentOutcome.Invalid, Errors: Error("DueDate", problem));
				if (assignment.DueDate == request.DueDate!.Value) return new(AssignmentOutcome.Done);
				repository.Create(Record(assignment, userId, TrainingAssignmentChangeKind.DueDate, request.DueDate));
				assignment.DueDate = request.DueDate.Value;
				assignment.Version++;
				return new(AssignmentOutcome.Done);
			}, cancellationToken);
		}

		public async Task<AssignmentResult<bool>> CancelAsync(int userId, int companyId, int id, CancelAssignmentDto request, CancellationToken cancellationToken)
		{
			if (!await IsAdminAsync(userId, companyId, cancellationToken)) return new(AssignmentOutcome.TrainingAdminOnly);
			return await ChangeAsync(userId, companyId, id, request.Version, assignment =>
			{
				repository.Create(Record(assignment, userId, TrainingAssignmentChangeKind.Canceled, null));
				assignment.CanceledDate = time.GetUtcNow().UtcDateTime;
				assignment.Version++;
				return new(AssignmentOutcome.Done);
			}, cancellationToken);
		}

		private TrainingAssignmentChange Record(TrainingAssignment assignment, int userId, short kindId, DateOnly? to) => new()
		{
			AssignmentId = assignment.Id, CompanyId = assignment.CompanyId, KindId = kindId, FromDate = assignment.DueDate, ToDate = to, UserId = userId, Date = time.GetUtcNow().UtcDateTime,
		};

		/// <summary>An assignment of the company, locked while it is changed. A cancelled one, or another version than the caller saw, has been changed meanwhile.</summary>
		private Task<AssignmentResult<bool>> ChangeAsync(int userId, int companyId, int id, int version, Func<TrainingAssignment, AssignmentResult<bool>> work, CancellationToken cancellationToken)
		{
			var db = repository.DbContext;
			return db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var locked = await db.Database.SqlQuery<int>($"SELECT \"Id\" AS \"Value\" FROM training_assignment WHERE \"Id\" = {id} AND \"CompanyId\" = {companyId} FOR UPDATE")
					.ToListAsync(cancellationToken);
				if (locked.Count == 0) return new AssignmentResult<bool>(AssignmentOutcome.AssignmentNotFound);
				var assignment = await repository.GetQueryable<TrainingAssignment>(a => a.Id == id && a.CompanyId == companyId).SingleAsync(cancellationToken);
				// The change reaches everybody assigned, so everybody has to be of the caller's level.
				var reach = await orgAccess.ReachAsync(companyId, userId, cancellationToken);
				if (!reach.IsAll)
				{
					var people = await repository.GetQueryable<TrainingAssignmentPerson>(p => p.CompanyId == companyId && p.AssignmentId == id).AsNoTracking().Select(p => p.UserId)
						.ToListAsync(cancellationToken);
					var seen = (await MemberNamesAsync(userId, companyId, cancellationToken)).Keys.ToHashSet();
					var current = (await TrainingMembers.ListAsync(repository, companyId, cancellationToken)).Select(m => m.UserId).ToHashSet();
					if (assignment.CreatedByUserId != userId && !people.Any(seen.Contains)) return new AssignmentResult<bool>(AssignmentOutcome.AssignmentNotFound);
					if (people.Any(u => current.Contains(u) && !seen.Contains(u)))
						return new AssignmentResult<bool>(AssignmentOutcome.Invalid, Errors: Error("DueDate", "This assignment has people outside your level."));
				}
				if (assignment.CanceledDate != null || assignment.Version != version) return new(AssignmentOutcome.AssignmentChanged);
				var result = work(assignment);
				if (result.Outcome != AssignmentOutcome.Done) return result;
				await repository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				return result;
			});
		}

		public async Task<List<MyAssignmentDto>> MyAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			var book = await LoadAsync(companyId, cancellationToken, onlyUser: userId);
			var open = book.CountedFor(new HashSet<int> { userId }).Where(c => c.Standing.StateId != AssignmentState.Passed).ToList();
			if (open.Count == 0) return [];
			var admin = await IsAdminAsync(userId, companyId, cancellationToken);
			return open.OrderByDescending(c => c.Standing.StateId == AssignmentState.Overdue).ThenBy(c => c.Assignment.DueDate).ThenBy(c => c.Course.Title).Select(c => new MyAssignmentDto
			{
				CourseId = c.Course.Id, Title = c.Course.Title, DueDate = c.Assignment.DueDate, StateId = c.Standing.StateId, BestScore = c.Standing.BestScore,
				CanOpen = admin || c.Course.Track != TrainingTrack.Admins, ActiveAttemptId = c.Standing.ActiveAttemptId,
			}).ToList();
		}
	}
}
