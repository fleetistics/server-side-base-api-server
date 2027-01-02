using db_model.Training;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.Training
{
	public interface ITrainingLearnerService
	{
		/// <summary>The caller's courses (Everyone track; the admins track too for an admin), their status and the progress chart.</summary>
		Task<TrainingResult<MyTrainingDto>> MyAsync(int userId, int companyId, CancellationToken cancellationToken);

		/// <summary>Starts an attempt, or returns the earlier one: the same request key, else the open attempt at the current course version.</summary>
		Task<TrainingResult<TrainingAttemptDto>> StartAttemptAsync(int userId, int companyId, StartTrainingAttemptDto request, CancellationToken cancellationToken);

		/// <summary>An attempt: the caller's own, or any attempt of the company for an admin.</summary>
		Task<TrainingResult<TrainingAttemptDto>> GetAttemptAsync(int userId, int companyId, int attemptId, CancellationToken cancellationToken);

		/// <summary>Grades and saves the answers of one slide (final). Only the owner of the attempt may answer.</summary>
		Task<TrainingResult<SubmitAnswersResultDto>> SubmitAnswersAsync(int userId, int companyId, int attemptId, SubmitAnswersDto request, CancellationToken cancellationToken);

		/// <summary>A person's record: your own, or any member's of your company for an admin.</summary>
		Task<TrainingResult<TrainingPersonRecordDto>> GetPersonAsync(int userId, int companyId, int targetUserId, CancellationToken cancellationToken);

		/// <summary>Files a report about a slide, or returns the earlier one.</summary>
		Task<TrainingResult<TrainingFeedbackReceiptDto>> PostFeedbackAsync(int userId, int companyId, PostTrainingFeedbackDto request, CancellationToken cancellationToken);
	}

	public sealed class TrainingLearnerService : ITrainingLearnerService
	{
		public TrainingLearnerService(IRepository repository, ITrainingAccess access, TimeProvider time, api_server.OrgAccess.IOrgAccessService orgAccess)
		{
			mOrgAccess = orgAccess;
			mRepository = repository;
			mAccess = access;
			mTime = time;
		}

		public async Task<TrainingResult<MyTrainingDto>> MyAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			var caller = await mAccess.GetCallerAsync(userId, companyId, cancellationToken);
			var attempts = await mRepository.GetQueryable<TrainingAttempt>(a => a.CompanyId == companyId && a.UserId == userId).AsNoTracking().ToListAsync(cancellationToken);
			var dto = new MyTrainingDto { IsAdmin = caller.IsAdmin };
			foreach (var c in TrainingCourseCatalog.For(caller.IsAdmin))
			{
				var st = TrainingRules.StatusOf(attempts.Where(a => a.CourseId == c.Id).ToList(), c.Version);
				dto.Courses.Add(new TrainingCourseCardDto
				{
					Id = c.Id, Track = c.Track, Title = c.Title, Summary = c.Summary, Version = c.Version, Minutes = c.Minutes, PassPercent = c.PassPercent, SlideCount = c.Slides.Count, QuestionCount = c.QuestionCount,
					Status = st.Status, BestScore = st.BestScore, UpdatedSincePassed = st.UpdatedSincePassed, ActiveAttemptId = st.ActiveAttemptId, LastActivityAt = st.LastActivityAt,
				});
				dto.Progress.Add(new TrainingProgressDto { CourseId = c.Id, Title = c.Title, Track = c.Track, Status = st.Status, BestScore = st.BestScore, PassedAt = st.PassedAt });
			}
			return TrainingResult<MyTrainingDto>.Ok(dto);
		}

		public async Task<TrainingResult<TrainingAttemptDto>> StartAttemptAsync(int userId, int companyId, StartTrainingAttemptDto request, CancellationToken cancellationToken)
		{
			var course = TrainingCourseCatalog.Find(request.CourseId);
			if (course == null) return TrainingResult<TrainingAttemptDto>.Fail(TrainingOutcome.CourseNotFound);
			var caller = await mAccess.GetCallerAsync(userId, companyId, cancellationToken);
			if (course.Track == TrainingTrack.Admins && !caller.IsAdmin) return TrainingResult<TrainingAttemptDto>.Fail(TrainingOutcome.AdminTrackOnly);
			var requestId = (request.RequestId ?? "").Trim();
			if (requestId.Length is 0 or > TrainingLimits.RequestIdMax) return TrainingResult<TrainingAttemptDto>.Invalid("RequestId", $"The request id must be 1 to {TrainingLimits.RequestIdMax} characters.");

			var db = mRepository.DbContext;
			db.ChangeTracker.Clear();
			var dup = await mRepository.GetQueryable<TrainingAttempt>(a => a.CompanyId == companyId && a.UserId == userId && a.RequestId == requestId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (dup != null) return await ViewAsync(dup, cancellationToken);
			var open = await mRepository.GetQueryable<TrainingAttempt>(a => a.CompanyId == companyId && a.UserId == userId && a.CourseId == course.Id && a.FinishedAt == null && a.CourseVersion == course.Version)
				.AsNoTracking().OrderByDescending(a => a.StartedAt).ThenByDescending(a => a.Id).FirstOrDefaultAsync(cancellationToken);
			if (open != null) return await ViewAsync(open, cancellationToken);

			var now = mTime.GetUtcNow().UtcDateTime;
			var attempt = new TrainingAttempt
			{
				CompanyId = companyId, UserId = userId, CourseId = course.Id, CourseVersion = course.Version, Track = course.Track, RequestId = requestId,
				TotalQuestions = course.QuestionCount, StartedAt = now, LastActivityAt = now,
			};
			try
			{
				mRepository.Create(attempt);
				await mRepository.SaveAsync(cancellationToken);
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
			{
				// A concurrent start with the same key won: return it.
				db.ChangeTracker.Clear();
				var won = await mRepository.GetQueryable<TrainingAttempt>(a => a.CompanyId == companyId && a.UserId == userId && a.RequestId == requestId).AsNoTracking().FirstAsync(cancellationToken);
				return await ViewAsync(won, cancellationToken);
			}
			db.ChangeTracker.Clear();
			return await ViewAsync(attempt, cancellationToken);
		}

		public async Task<TrainingResult<TrainingAttemptDto>> GetAttemptAsync(int userId, int companyId, int attemptId, CancellationToken cancellationToken)
		{
			var attempt = await mRepository.GetQueryable<TrainingAttempt>(a => a.Id == attemptId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			// Another company's attempt looks like no attempt.
			if (attempt == null || attempt.CompanyId != companyId) return TrainingResult<TrainingAttemptDto>.Fail(TrainingOutcome.AttemptNotFound);
			if (attempt.UserId != userId)
			{
				var caller = await mAccess.GetCallerAsync(userId, companyId, cancellationToken);
				if (!TrainingRules.CanReadAttempt(caller.IsAdmin, userId, attempt.UserId, companyId, attempt.CompanyId)) return TrainingResult<TrainingAttemptDto>.Fail(TrainingOutcome.NotAttemptOwner);
			}
			return await ViewAsync(attempt, cancellationToken);
		}

		public async Task<TrainingResult<SubmitAnswersResultDto>> SubmitAnswersAsync(int userId, int companyId, int attemptId, SubmitAnswersDto request, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			for (var tries = 0; ; tries++)
			{
				db.ChangeTracker.Clear();
				// Checks, in order: 404 AttemptNotFound, 403 NotAttemptOwner, 409 AttemptFinished, 400 ValidationFailed, 409 AnswerLocked.
				var attempt = await mRepository.GetQueryable<TrainingAttempt>(a => a.Id == attemptId).FirstOrDefaultAsync(cancellationToken);
				if (attempt == null || attempt.CompanyId != companyId) return TrainingResult<SubmitAnswersResultDto>.Fail(TrainingOutcome.AttemptNotFound);
				if (attempt.UserId != userId) return TrainingResult<SubmitAnswersResultDto>.Fail(TrainingOutcome.NotAttemptOwner);
				var course = TrainingCourseCatalog.Find(attempt.CourseId);
				if (attempt.FinishedAt != null || course == null || course.Version != attempt.CourseVersion) return TrainingResult<SubmitAnswersResultDto>.Fail(TrainingOutcome.AttemptFinished);
				var slide = course.Slides.FirstOrDefault(s => s.Id == request.SlideId);
				var errors = TrainingRules.CheckAnswers(slide, request.Answers);
				if (errors.Count > 0) return TrainingResult<SubmitAnswersResultDto>.Fail(TrainingOutcome.ValidationFailed, errors);

				var existing = await mRepository.GetQueryable<TrainingAnswer>(a => a.AttemptId == attemptId).AsNoTracking().ToListAsync(cancellationToken);
				if (existing.Any(a => a.SlideId == slide!.Id)) return TrainingResult<SubmitAnswersResultDto>.Fail(TrainingOutcome.AnswerLocked);

				var now = mTime.GetUtcNow().UtcDateTime;
				var graded = new List<TrainingGradedAnswerDto>();
				foreach (var q in slide!.Questions)
				{
					var choice = request.Answers.First(a => a.QuestionId == q.Id).ChoiceIndex;
					var correct = choice == q.Answer;
					mRepository.Create(new TrainingAnswer { AttemptId = attemptId, SlideId = slide.Id, QuestionId = q.Id, ChoiceIndex = choice, Correct = correct, AnsweredAt = now });
					graded.Add(new TrainingGradedAnswerDto { QuestionId = q.Id, ChoiceIndex = choice, Correct = correct, CorrectIndex = q.Answer, Explain = q.Explain });
				}
				attempt.CorrectCount += graded.Count(g => g.Correct);
				attempt.LastActivityAt = now;
				var answeredQuestions = existing.Count + graded.Count;
				TrainingAttemptResultDto? result = null;
				if (answeredQuestions >= attempt.TotalQuestions)
				{
					var score = TrainingRules.Score(attempt.CorrectCount, attempt.TotalQuestions);
					attempt.ScorePercent = score;
					attempt.Passed = TrainingRules.IsPass(score);
					attempt.FinishedAt = now;
				}
				try
				{
					// One SaveChanges is one transaction: the answers and the attempt totals are saved together or not at all.
					await mRepository.SaveAsync(cancellationToken);
				}
				catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
				{
					db.ChangeTracker.Clear();
					return TrainingResult<SubmitAnswersResultDto>.Fail(TrainingOutcome.AnswerLocked);
				}
				catch (DbUpdateConcurrencyException) when (tries < 3)
				{
					// The attempt row changed under us (another slide saved at the same moment): read it again and redo the grading.
					continue;
				}
				db.ChangeTracker.Clear();
				var all = existing.Concat(graded.Select(g => new TrainingAnswer { AttemptId = attemptId, SlideId = slide.Id, QuestionId = g.QuestionId, ChoiceIndex = g.ChoiceIndex, Correct = g.Correct, AnsweredAt = now })).ToList();
				if (attempt.FinishedAt != null) result = BuildResult(attempt, course, all);
				return TrainingResult<SubmitAnswersResultDto>.Ok(new SubmitAnswersResultDto
				{
					SlideId = slide.Id, Results = graded, Result = result,
					Attempt = new TrainingAttemptSummaryDto
					{
						Id = attempt.Id, CorrectCount = attempt.CorrectCount, TotalQuestions = attempt.TotalQuestions, AnsweredSlides = AnsweredSlides(course, all),
						ScorePercent = attempt.ScorePercent, Passed = attempt.Passed, FinishedAt = attempt.FinishedAt,
					},
				});
			}
		}

		public async Task<TrainingResult<TrainingPersonRecordDto>> GetPersonAsync(int userId, int companyId, int targetUserId, CancellationToken cancellationToken)
		{
			var members = await TrainingMembers.ListAsync(mRepository, companyId, cancellationToken);
			var target = members.FirstOrDefault(m => m.UserId == targetUserId);
			if (userId != targetUserId)
			{
				// Someone outside the company (or nobody) is not found; someone in the company needs an admin.
				if (target == null) return TrainingResult<TrainingPersonRecordDto>.Fail(TrainingOutcome.PersonNotFound);
				var caller = await mAccess.GetCallerAsync(userId, companyId, cancellationToken);
				if (!TrainingRules.CanReadPerson(caller.IsAdmin, userId, targetUserId, true)) return TrainingResult<TrainingPersonRecordDto>.Fail(TrainingOutcome.TrainingAdminOnly);
				// A person outside the caller's level answers like one who is not there.
				var reach = await mOrgAccess.ReachAsync(companyId, userId, cancellationToken);
				if (!await mOrgAccess.SeesPersonAsync(reach, targetUserId, cancellationToken)) return TrainingResult<TrainingPersonRecordDto>.Fail(TrainingOutcome.PersonNotFound);
			}
			else if (target == null)
			{
				// Yourself without an active membership row (for example a staff member viewing another company): name from the user record.
				var self = await mRepository.GetQueryable<db_model.UserManagement.User>(u => u.Id == userId).AsNoTracking().Select(u => new { u.DisplayName, u.FirstName, u.LastName, u.Email }).FirstOrDefaultAsync(cancellationToken);
				if (self == null) return TrainingResult<TrainingPersonRecordDto>.Fail(TrainingOutcome.PersonNotFound);
				target = new TrainingMember(userId, TrainingMembers.NameOf(self.DisplayName, self.FirstName, self.LastName), self.Email, "");
			}
			var personIsAdmin = await mAccess.IsAdminAsync(targetUserId, companyId, cancellationToken);
			var attempts = await mRepository.GetQueryable<TrainingAttempt>(a => a.CompanyId == companyId && a.UserId == targetUserId).AsNoTracking().ToListAsync(cancellationToken);
			var dto = new TrainingPersonRecordDto { Person = new TrainingPersonDto { UserId = target.UserId, Name = target.Name, Email = target.Email, Role = target.Role, IsAdmin = personIsAdmin } };
			foreach (var c in TrainingCourseCatalog.For(personIsAdmin))
			{
				var st = TrainingRules.StatusOf(attempts.Where(a => a.CourseId == c.Id).ToList(), c.Version);
				dto.Courses.Add(new TrainingPersonCourseDto { CourseId = c.Id, Title = c.Title, Track = c.Track, Version = c.Version, Status = st.Status, BestScore = st.BestScore, PassedAt = st.PassedAt, UpdatedSincePassed = st.UpdatedSincePassed, Attempts = st.Attempts });
			}
			dto.Attempts = attempts.OrderByDescending(a => a.StartedAt).ThenByDescending(a => a.Id).Select(a => new TrainingPersonAttemptDto
			{
				Id = a.Id, CourseId = a.CourseId, CourseTitle = TrainingCourseCatalog.Find(a.CourseId)?.Title ?? a.CourseId, CourseVersion = a.CourseVersion,
				StartedAt = a.StartedAt, FinishedAt = a.FinishedAt, ScorePercent = a.ScorePercent, Passed = a.Passed,
			}).ToList();
			return TrainingResult<TrainingPersonRecordDto>.Ok(dto);
		}

		public async Task<TrainingResult<TrainingFeedbackReceiptDto>> PostFeedbackAsync(int userId, int companyId, PostTrainingFeedbackDto request, CancellationToken cancellationToken)
		{
			var course = TrainingCourseCatalog.Find(request.CourseId);
			if (course == null) return TrainingResult<TrainingFeedbackReceiptDto>.Fail(TrainingOutcome.CourseNotFound);
			var errors = new Dictionary<string, string[]>();
			var kind = (request.Kind ?? "").Trim();
			if (!TrainingFeedbackKind.All.Contains(kind)) errors["Kind"] = ["Kind must be error, suggestion or auto."];
			var message = (request.Message ?? "").Trim();
			if (message.Length == 0) errors["Message"] = ["Describe the problem."];
			else if (message.Length > TrainingLimits.MessageMax) errors["Message"] = [$"The message can be at most {TrainingLimits.MessageMax} characters."];
			var requestId = (request.RequestId ?? "").Trim();
			if (requestId.Length is 0 or > TrainingLimits.RequestIdMax) errors["RequestId"] = [$"The request id must be 1 to {TrainingLimits.RequestIdMax} characters."];
			if (course.Slides.All(s => s.Id != request.SlideId)) errors["SlideId"] = ["That slide is not part of this course."];
			if (errors.Count > 0) return TrainingResult<TrainingFeedbackReceiptDto>.Fail(TrainingOutcome.ValidationFailed, errors);

			var db = mRepository.DbContext;
			db.ChangeTracker.Clear();
			var candidates = await mRepository.GetQueryable<TrainingFeedback>(f => f.CompanyId == companyId && (f.RequestId == requestId && f.UserId == userId
				|| (f.Kind == TrainingFeedbackKind.Auto && f.CourseId == course.Id && f.CourseVersion == course.Version && f.SlideId == request.SlideId))).AsNoTracking().ToListAsync(cancellationToken);
			var dup = TrainingRules.FindDuplicateFeedback(candidates, companyId, userId, requestId, kind, course.Id, course.Version, request.SlideId);
			if (dup != null) return TrainingResult<TrainingFeedbackReceiptDto>.Ok(Receipt(dup, false));

			var now = mTime.GetUtcNow().UtcDateTime;
			var row = new TrainingFeedback
			{
				CompanyId = companyId, UserId = userId, CourseId = course.Id, CourseVersion = course.Version, SlideId = request.SlideId, Kind = kind, Message = message,
				Status = TrainingFeedbackStatus.New, RequestId = requestId, CreatedAt = now, UpdatedAt = now,
			};
			try
			{
				mRepository.Create(row);
				await mRepository.SaveAsync(cancellationToken);
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
			{
				db.ChangeTracker.Clear();
				var won = await mRepository.GetQueryable<TrainingFeedback>(f => f.CompanyId == companyId && f.UserId == userId && f.RequestId == requestId).AsNoTracking().FirstAsync(cancellationToken);
				return TrainingResult<TrainingFeedbackReceiptDto>.Ok(Receipt(won, false));
			}
			db.ChangeTracker.Clear();
			return TrainingResult<TrainingFeedbackReceiptDto>.Ok(Receipt(row, true));
		}

		private static TrainingFeedbackReceiptDto Receipt(TrainingFeedback f, bool created) => new() { Id = f.Id, Created = created, Kind = f.Kind, Status = f.Status };

		/// <summary>The attempt as the learner sees it: slides without the answer key, except for the questions already answered.</summary>
		private async Task<TrainingResult<TrainingAttemptDto>> ViewAsync(TrainingAttempt attempt, CancellationToken cancellationToken)
		{
			var course = TrainingCourseCatalog.Find(attempt.CourseId);
			if (course == null) return TrainingResult<TrainingAttemptDto>.Fail(TrainingOutcome.CourseNotFound);
			var answers = await mRepository.GetQueryable<TrainingAnswer>(a => a.AttemptId == attempt.Id).AsNoTracking().ToListAsync(cancellationToken);
			var byKey = answers.ToDictionary(a => TrainingMapper.Key(a.SlideId, a.QuestionId));
			var dto = new TrainingAttemptDto
			{
				Id = attempt.Id, CourseId = course.Id, CourseTitle = course.Title, CourseVersion = attempt.CourseVersion, Track = attempt.Track, PassPercent = course.PassPercent,
				TotalQuestions = attempt.TotalQuestions, CorrectCount = attempt.CorrectCount, ScorePercent = attempt.ScorePercent, Passed = attempt.Passed,
				StartedAt = attempt.StartedAt, LastActivityAt = attempt.LastActivityAt, FinishedAt = attempt.FinishedAt, Outdated = course.Version != attempt.CourseVersion,
				AnsweredSlides = AnsweredSlides(course, answers), Slides = course.Slides.Select(s => TrainingMapper.Slide(s, byKey)).ToList(),
			};
			if (attempt.FinishedAt != null) dto.Result = BuildResult(attempt, course, answers);
			return TrainingResult<TrainingAttemptDto>.Ok(dto);
		}

		private static int AnsweredSlides(TrainingCourse course, IReadOnlyCollection<TrainingAnswer> answers) =>
			course.Slides.Count(s => s.Questions.All(q => answers.Any(a => a.SlideId == s.Id && a.QuestionId == q.Id)));

		private static TrainingAttemptResultDto BuildResult(TrainingAttempt attempt, TrainingCourse course, IReadOnlyCollection<TrainingAnswer> answers)
		{
			var missed = new List<TrainingMissedQuestionDto>();
			foreach (var s in course.Slides)
				foreach (var q in s.Questions)
				{
					var a = answers.FirstOrDefault(x => x.SlideId == s.Id && x.QuestionId == q.Id);
					if (a == null || a.Correct) continue;
					missed.Add(new TrainingMissedQuestionDto { SlideTitle = s.Title, Prompt = q.Prompt, Chosen = a.ChoiceIndex >= 0 && a.ChoiceIndex < q.Options.Count ? q.Options[a.ChoiceIndex] : "", CorrectText = q.Options[q.Answer], Explain = q.Explain });
				}
			return new TrainingAttemptResultDto { ScorePercent = attempt.ScorePercent ?? 0, Passed = attempt.Passed, PassPercent = course.PassPercent, FinishedAt = attempt.FinishedAt ?? attempt.LastActivityAt, Missed = missed };
		}

		private readonly api_server.OrgAccess.IOrgAccessService mOrgAccess;
		private readonly IRepository mRepository;
		private readonly ITrainingAccess mAccess;
		private readonly TimeProvider mTime;
	}
}
