using System.Globalization;
using System.Text;
using db_model.Training;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Training
{
	public interface ITrainingDashboardService
	{
		/// <summary>The company dashboard. <c>TrainingAdminOnly</c> for a non-admin; <c>ValidationFailed</c> for an unknown course or person, or a bad period or track.</summary>
		Task<TrainingResult<TrainingDashboardDto>> DashboardAsync(int userId, int companyId, TrainingDashboardQuery query, CancellationToken cancellationToken);

		/// <summary>The company's people with their training standing: filtered, sorted and paged on the server.</summary>
		Task<TrainingResult<TrainingPeoplePageDto>> PeopleAsync(int userId, int companyId, TrainingPeopleQuery query, CancellationToken cancellationToken);

		/// <summary>The same people (all pages) as a CSV file: UTF-8 with a byte-order mark.</summary>
		Task<TrainingResult<(byte[] Content, string FileName)>> ExportPeopleAsync(int userId, int companyId, TrainingPeopleQuery query, CancellationToken cancellationToken);
	}

	public sealed class TrainingDashboardService : ITrainingDashboardService
	{
		private static readonly string[] Periods = ["30d", "90d", "365d", "all"];
		private static readonly string[] Tracks = ["all", TrainingTrack.Users, TrainingTrack.Admins];
		private static readonly string[] Statuses = ["all", "trained", "in_progress", "not_started"];
		private static readonly string[] SortFields = ["name", "role", "status", "passed", "avgScore", "lastActivity"];
		private const int RecentCompletionsMax = 200;
		private const int OpenFeedbackMax = 100;
		private const int ScatterMax = 1500;
		private const int HardestMax = 10;
		private const int HardestMinAnswers = 3;

		private readonly api_server.OrgAccess.IOrgAccessService mOrgAccess;

		public TrainingDashboardService(IRepository repository, ITrainingAccess access, api_server.OrgAccess.IOrgAccessService orgAccess, TimeProvider time)
		{
			mOrgAccess = orgAccess;
			mRepository = repository;
			mAccess = access;
			mTime = time;
		}

		public async Task<TrainingResult<TrainingDashboardDto>> DashboardAsync(int userId, int companyId, TrainingDashboardQuery query, CancellationToken cancellationToken)
		{
			var caller = await mAccess.GetCallerAsync(userId, companyId, cancellationToken);
			if (!caller.IsAdmin) return TrainingResult<TrainingDashboardDto>.Fail(TrainingOutcome.TrainingAdminOnly);
			var period = string.IsNullOrWhiteSpace(query.Period) ? "90d" : query.Period.Trim();
			var track = string.IsNullOrWhiteSpace(query.Track) ? "all" : query.Track.Trim();
			var errors = new Dictionary<string, string[]>();
			if (!Periods.Contains(period)) errors["Period"] = ["Period must be 30d, 90d, 365d or all."];
			if (!Tracks.Contains(track)) errors["Track"] = ["Track must be all, users or admins."];
			var courseId = string.IsNullOrWhiteSpace(query.CourseId) ? null : query.CourseId.Trim();
			if (courseId != null && TrainingCourseCatalog.Find(courseId) == null) errors["CourseId"] = ["That course does not exist."];
			var members = await TrainingMembers.SeenAsync(mRepository, mOrgAccess, userId, companyId, cancellationToken);
			if (query.UserId != null && members.All(m => m.UserId != query.UserId)) errors["UserId"] = ["That person is not in your company."];
			if (errors.Count > 0) return TrainingResult<TrainingDashboardDto>.Fail(TrainingOutcome.ValidationFailed, errors);

			var now = mTime.GetUtcNow().UtcDateTime;
			var from = period switch { "30d" => now.AddDays(-30), "90d" => now.AddDays(-90), "365d" => now.AddDays(-365), _ => DateTime.MinValue };
			var scoped = TrainingCourseCatalog.Courses.Where(c => (track == "all" || c.Track == track) && (courseId == null || c.Id == courseId)).ToList();
			// "Fully trained" needs every Everyone-track course, or every admins-track one when that track is chosen (or a single chosen course).
			var required = scoped.Where(c => courseId != null || (track == TrainingTrack.Admins ? c.Track == TrainingTrack.Admins : c.Track == TrainingTrack.Users)).ToList();
			var scopedMembers = query.UserId == null ? members : members.Where(m => m.UserId == query.UserId).ToList();
			var memberIds = scopedMembers.Select(m => m.UserId).ToHashSet();
			var names = members.ToDictionary(m => m.UserId, m => m.Name);
			var courseIds = scoped.Select(c => c.Id).ToHashSet();

			var attempts = (await mRepository.GetQueryable<TrainingAttempt>(a => a.CompanyId == companyId).AsNoTracking().ToListAsync(cancellationToken))
				.Where(a => memberIds.Contains(a.UserId) && courseIds.Contains(a.CourseId)).ToList();
			var finished = attempts.Where(a => a.FinishedAt != null && a.FinishedAt >= from).OrderBy(a => a.FinishedAt).ToList();
			var passes = finished.Where(a => a.Passed).ToList();

			var rows = scopedMembers.Select(m => PersonRow(m, attempts.Where(a => a.UserId == m.UserId).ToList(), required)).ToList();
			var openFeedback = (await mRepository.GetQueryable<TrainingFeedback>(f => f.CompanyId == companyId && (f.Status == TrainingFeedbackStatus.New || f.Status == TrainingFeedbackStatus.InProgress)).AsNoTracking().ToListAsync(cancellationToken))
				.Where(f => courseIds.Contains(f.CourseId) && memberIds.Contains(f.UserId) && (query.UserId == null || f.UserId == query.UserId)).OrderByDescending(f => f.CreatedAt).ToList();

			// Timeline: one bucket per day, or per week when the span is over 90 days.
			var startMs = from > DateTime.MinValue ? from : (finished.Count > 0 ? finished[0].FinishedAt!.Value : now.AddDays(-90));
			var weekly = (now - startMs).TotalDays > 92;
			var step = weekly ? 7 : 1;
			var day0 = startMs.Date;
			var bucketCount = Math.Max(1, (int)Math.Ceiling((now.Date.AddDays(1) - day0).TotalDays / step));
			var buckets = Enumerable.Range(0, bucketCount).Select(i => (T: DateTime.SpecifyKind(day0.AddDays(i * step), DateTimeKind.Utc), Scores: new List<int>(), Passes: new int[1])).ToList();
			foreach (var a in finished)
			{
				var i = Math.Clamp((int)Math.Floor((a.FinishedAt!.Value.Date - day0).TotalDays / step), 0, bucketCount - 1);
				buckets[i].Scores.Add(a.ScorePercent ?? 0);
				if (a.Passed) buckets[i].Passes[0]++;
			}

			var answers = attempts.Count == 0 ? [] : await AnswersAsync(attempts.Select(a => a.Id).ToList(), from, cancellationToken);
			var attemptById = attempts.ToDictionary(a => a.Id);
			var hardest = answers.GroupBy(x => (attemptById[x.AttemptId].CourseId, x.SlideId, x.QuestionId))
				.Select(g => new { g.Key, N = g.Count(), Wrong = g.Count(x => !x.Correct) }).Where(g => g.N >= HardestMinAnswers)
				.OrderByDescending(g => (double)g.Wrong / g.N).ThenByDescending(g => g.N).Take(HardestMax)
				.Select(g =>
				{
					var c = TrainingCourseCatalog.Find(g.Key.CourseId); var s = c?.Slides.FirstOrDefault(x => x.Id == g.Key.SlideId); var q = s?.Questions.FirstOrDefault(x => x.Id == g.Key.QuestionId);
					return new TrainingHardQuestionDto { CourseId = g.Key.CourseId, CourseTitle = c?.Title ?? g.Key.CourseId, SlideTitle = s?.Title ?? g.Key.SlideId, Prompt = q?.Prompt ?? g.Key.QuestionId, Answers = g.N, WrongRate = (int)Math.Round(100.0 * g.Wrong / g.N, MidpointRounding.AwayFromZero) };
				}).ToList();

			var dto = new TrainingDashboardDto
			{
				Filters = new TrainingDashboardFiltersDto { Period = period, Track = track, CourseId = courseId, UserId = query.UserId },
				Weekly = weekly,
				Kpis = new TrainingKpisDto
				{
					FullyTrainedCount = rows.Count(r => r.FullyTrained), TotalPeopleCount = rows.Count, CompletionsCount = passes.Count,
					PassRate = finished.Count > 0 ? (int)Math.Round(100.0 * passes.Count / finished.Count, MidpointRounding.AwayFromZero) : null,
					AvgScore = finished.Count > 0 ? (int)Math.Round(finished.Average(a => a.ScorePercent ?? 0), MidpointRounding.AwayFromZero) : null,
					OpenFeedbackCount = openFeedback.Count,
				},
				Timeline = buckets.Select(b => new TrainingTimelinePointDto { T = b.T, Passes = b.Passes[0], AvgScore = b.Scores.Count > 0 ? (int)Math.Round(b.Scores.Average(), MidpointRounding.AwayFromZero) : null }).ToList(),
				Scatter = finished.TakeLast(ScatterMax).Select(a => new TrainingScatterPointDto { T = a.FinishedAt!.Value, Score = a.ScorePercent ?? 0, Passed = a.Passed, Person = Name(names, a.UserId), Course = TrainingCourseCatalog.Find(a.CourseId)?.Title ?? a.CourseId }).ToList(),
				PerCourse = scoped.Select(c => CourseAnalytics(c, attempts.Where(a => a.CourseId == c.Id).ToList(), from)).ToList(),
				Hardest = hardest,
				People = members.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).Select(m => new TrainingPickerPersonDto { UserId = m.UserId, Name = m.Name }).ToList(),
				RecentCompletions = finished.OrderByDescending(a => a.FinishedAt).Take(RecentCompletionsMax).Select(a => new TrainingCompletionDto
				{
					AttemptId = a.Id, UserId = a.UserId, Person = Name(names, a.UserId), CourseId = a.CourseId, Course = TrainingCourseCatalog.Find(a.CourseId)?.Title ?? a.CourseId,
					ScorePercent = a.ScorePercent ?? 0, Passed = a.Passed, FinishedAt = a.FinishedAt!.Value,
				}).ToList(),
				OpenFeedback = openFeedback.Take(OpenFeedbackMax).Select(f => new TrainingOpenFeedbackDto
				{
					Id = f.Id, UserId = f.UserId, Person = Name(names, f.UserId), Course = TrainingCourseCatalog.Find(f.CourseId)?.Title ?? f.CourseId, Kind = f.Kind, Message = f.Message, Status = f.Status, CreatedAt = f.CreatedAt,
				}).ToList(),
			};
			return TrainingResult<TrainingDashboardDto>.Ok(dto);
		}

		public async Task<TrainingResult<TrainingPeoplePageDto>> PeopleAsync(int userId, int companyId, TrainingPeopleQuery query, CancellationToken cancellationToken)
		{
			var caller = await mAccess.GetCallerAsync(userId, companyId, cancellationToken);
			if (!caller.IsAdmin) return TrainingResult<TrainingPeoplePageDto>.Fail(TrainingOutcome.TrainingAdminOnly);
			var errors = CheckPeopleQuery(query);
			if (errors.Count > 0) return TrainingResult<TrainingPeoplePageDto>.Fail(TrainingOutcome.ValidationFailed, errors);
			var all = await QueryPeopleAsync(userId, companyId, query, cancellationToken);
			var items = all.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
			return TrainingResult<TrainingPeoplePageDto>.Ok(new TrainingPeoplePageDto { Items = items, Total = all.Count, Page = query.Page, PageSize = query.PageSize });
		}

		public async Task<TrainingResult<(byte[] Content, string FileName)>> ExportPeopleAsync(int userId, int companyId, TrainingPeopleQuery query, CancellationToken cancellationToken)
		{
			var caller = await mAccess.GetCallerAsync(userId, companyId, cancellationToken);
			if (!caller.IsAdmin) return TrainingResult<(byte[], string)>.Fail(TrainingOutcome.TrainingAdminOnly);
			var errors = CheckPeopleQuery(query);
			if (errors.Count > 0) return TrainingResult<(byte[], string)>.Fail(TrainingOutcome.ValidationFailed, errors);
			var all = await QueryPeopleAsync(userId, companyId, query, cancellationToken);
			var sb = new StringBuilder("Name,Email,Role,Status,Courses passed,Courses required,Fully trained,Average best score,Last activity\r\n");
			foreach (var r in all)
				sb.Append(string.Join(',', TrainingRules.CsvField(r.Name), TrainingRules.CsvField(r.Email), TrainingRules.CsvField(r.Role), r.Status,
					r.CoursesPassed.ToString(CultureInfo.InvariantCulture), r.CoursesRequired.ToString(CultureInfo.InvariantCulture), r.FullyTrained ? "Yes" : "No",
					r.AvgScore?.ToString(CultureInfo.InvariantCulture) ?? "", r.LastActivity?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "")).Append("\r\n");
			var content = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
			return TrainingResult<(byte[], string)>.Ok((content, $"training-people-{mTime.GetUtcNow():yyyyMMdd}.csv"));
		}

		private static Dictionary<string, string[]> CheckPeopleQuery(TrainingPeopleQuery q)
		{
			var errors = new Dictionary<string, string[]>();
			if (!TrainingLimits.PageSizes.Contains(q.PageSize)) errors["PageSize"] = ["Page size must be 25, 50 or 100."];
			if (q.Page < 1) errors["Page"] = ["Page must be 1 or more."];
			if (q.Search is { Length: > TrainingLimits.SearchMax }) errors["Search"] = [$"Search can be at most {TrainingLimits.SearchMax} characters."];
			if (!string.IsNullOrWhiteSpace(q.Status) && !Statuses.Contains(q.Status)) errors["Status"] = ["Status must be all, trained, in_progress or not_started."];
			if (!string.IsNullOrWhiteSpace(q.SortBy) && !SortFields.Contains(q.SortBy)) errors["SortBy"] = ["Sort by name, role, status, passed, avgScore or lastActivity."];
			if (!string.IsNullOrWhiteSpace(q.SortDir) && q.SortDir is not ("asc" or "desc")) errors["SortDir"] = ["Sort direction must be asc or desc."];
			return errors;
		}

		/// <summary>One query for the members, one for their attempts; then filter, sort and page in memory (a company is a few hundred people).</summary>
		private async Task<List<TrainingPersonRowDto>> QueryPeopleAsync(int userId, int companyId, TrainingPeopleQuery q, CancellationToken cancellationToken)
		{
			var members = await TrainingMembers.SeenAsync(mRepository, mOrgAccess, userId, companyId, cancellationToken);
			var attempts = await mRepository.GetQueryable<TrainingAttempt>(a => a.CompanyId == companyId).AsNoTracking().ToListAsync(cancellationToken);
			var byUser = attempts.GroupBy(a => a.UserId).ToDictionary(g => g.Key, g => g.ToList());
			var required = TrainingCourseCatalog.Courses.Where(c => c.Track == TrainingTrack.Users).ToList();
			var search = q.Search?.Trim();
			var role = string.IsNullOrWhiteSpace(q.Role) ? null : q.Role.Trim();
			var status = string.IsNullOrWhiteSpace(q.Status) ? "all" : q.Status;
			var rows = members
				.Where(m => string.IsNullOrEmpty(search) || m.Name.Contains(search, StringComparison.OrdinalIgnoreCase) || (m.Email?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false))
				.Where(m => role == null || string.Equals(m.Role, role, StringComparison.OrdinalIgnoreCase))
				.Select(m => PersonRow(m, byUser.GetValueOrDefault(m.UserId) ?? [], required))
				.Where(r => status == "all" || r.Status == status).ToList();
			var desc = q.SortDir == "desc";
			Func<TrainingPersonRowDto, object?> key = (q.SortBy ?? "name") switch
			{
				"role" => r => r.Role.ToLowerInvariant(),
				"status" => r => r.Status,
				"passed" => r => r.CoursesPassed,
				"avgScore" => r => r.AvgScore ?? -1,
				"lastActivity" => r => r.LastActivity ?? DateTime.MinValue,
				_ => r => r.Name.ToLowerInvariant(),
			};
			var ordered = desc ? rows.OrderByDescending(key) : rows.OrderBy(key);
			return ordered.ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.UserId).ToList();
		}

		private static TrainingPersonRowDto PersonRow(TrainingMember m, IReadOnlyCollection<TrainingAttempt> attempts, IReadOnlyList<TrainingCourse> required)
		{
			var statuses = required.Select(c => TrainingRules.StatusOf(attempts.Where(a => a.CourseId == c.Id).ToList(), c.Version)).ToList();
			var passed = statuses.Count(s => s.Status == TrainingRules.Passed);
			var bests = statuses.Where(s => s.BestScore != null).Select(s => s.BestScore!.Value).ToList();
			var fully = required.Count > 0 && passed == required.Count;
			return new TrainingPersonRowDto
			{
				UserId = m.UserId, Name = m.Name, Email = m.Email, Role = m.Role,
				Status = fully ? "trained" : attempts.Count > 0 ? "in_progress" : "not_started",
				CoursesPassed = passed, CoursesRequired = required.Count, FullyTrained = fully,
				AvgScore = bests.Count > 0 ? (int)Math.Round(bests.Average(), MidpointRounding.AwayFromZero) : null,
				LastActivity = attempts.Count > 0 ? attempts.Max(a => a.LastActivityAt) : null,
			};
		}

		private static TrainingCourseAnalyticsDto CourseAnalytics(TrainingCourse c, IReadOnlyList<TrainingAttempt> attempts, DateTime from)
		{
			var done = attempts.Where(a => a.FinishedAt != null && a.FinishedAt >= from).ToList();
			// First try: each person's first finished attempt (by finish time), counted when it falls in the period.
			var firsts = attempts.Where(a => a.FinishedAt != null).GroupBy(a => a.UserId).Select(g => g.OrderBy(a => a.FinishedAt).ThenBy(a => a.Id).First()).Where(a => a.FinishedAt >= from).ToList();
			var minutes = done.Select(a => (a.FinishedAt!.Value - a.StartedAt).TotalMinutes).OrderBy(x => x).ToList();
			return new TrainingCourseAnalyticsDto
			{
				CourseId = c.Id, Title = c.Title, Track = c.Track, Version = c.Version,
				Started = attempts.Count(a => a.StartedAt >= from), Passed = done.Where(a => a.Passed).Select(a => a.UserId).Distinct().Count(), InProgress = attempts.Count(a => a.FinishedAt == null),
				FirstTryPassRate = firsts.Count > 0 ? (int)Math.Round(100.0 * firsts.Count(a => a.Passed) / firsts.Count, MidpointRounding.AwayFromZero) : null,
				AvgScore = done.Count > 0 ? (int)Math.Round(done.Average(a => a.ScorePercent ?? 0), MidpointRounding.AwayFromZero) : null,
				MedianMinutes = minutes.Count > 0 ? (int)Math.Round(Median(minutes), MidpointRounding.AwayFromZero) : null,
			};
		}

		private static double Median(IReadOnlyList<double> sorted) => sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;

		private static string Name(IReadOnlyDictionary<int, string> names, int userId) => names.GetValueOrDefault(userId) ?? "(former member)";

		private async Task<List<TrainingAnswer>> AnswersAsync(List<int> attemptIds, DateTime from, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<TrainingAnswer>(a => attemptIds.Contains(a.AttemptId) && a.AnsweredAt >= from).AsNoTracking().ToListAsync(cancellationToken);

		private readonly IRepository mRepository;
		private readonly ITrainingAccess mAccess;
		private readonly TimeProvider mTime;
	}
}
