using db_model.Training;

namespace api_server.Training
{
	/// <summary>A person's standing in one course. A pass at any course version counts; see <see cref="TrainingRules.StatusOf"/>.</summary>
	public sealed record TrainingCourseStatus(string Status, int? BestScore, bool UpdatedSincePassed, int? ActiveAttemptId, DateTime? LastActivityAt, DateTime? PassedAt, int Attempts);

	/// <summary>The training rules as pure functions: the services use them and the course checks self-test them (no database).</summary>
	public static class TrainingRules
	{
		public const string NotStarted = "not_started";
		public const string InProgress = "in_progress";
		public const string Passed = "passed";
		public const string Failed = "failed";

		/// <summary>The score percent: correct answers over all questions, rounded half away from zero.</summary>
		public static int Score(int correctCount, int totalQuestions) =>
			totalQuestions <= 0 ? 0 : (int)Math.Round(correctCount * 100.0 / totalQuestions, MidpointRounding.AwayFromZero);

		public static bool IsPass(int scorePercent) => scorePercent >= TrainingLimits.PassPercent;

		/// <summary>
		/// The status of one person in one course from their attempts of that course. <c>passed</c>: any attempt passed, at any version. <c>in_progress</c>: otherwise,
		/// an open attempt at the current version. <c>failed</c>: otherwise, a finished attempt. <c>UpdatedSincePassed</c>: passed, but the newest passing version is below
		/// the current one and no attempt at the current version has passed.
		/// </summary>
		public static TrainingCourseStatus StatusOf(IReadOnlyCollection<TrainingAttempt> attempts, int currentVersion)
		{
			var finished = attempts.Where(a => a.FinishedAt != null).ToList();
			var passes = finished.Where(a => a.Passed).ToList();
			var open = attempts.Where(a => a.FinishedAt == null && a.CourseVersion == currentVersion).OrderByDescending(a => a.StartedAt).ThenByDescending(a => a.Id).FirstOrDefault();
			int? best = finished.Count > 0 ? finished.Max(a => a.ScorePercent ?? 0) : null;
			var status = passes.Count > 0 ? Passed : open != null ? InProgress : finished.Count > 0 ? Failed : NotStarted;
			var updated = passes.Count > 0 && passes.All(a => a.CourseVersion < currentVersion);
			DateTime? passedAt = passes.Count > 0 ? passes.Max(a => a.FinishedAt) : null;
			DateTime? last = attempts.Count > 0 ? attempts.Max(a => a.LastActivityAt) : null;
			return new TrainingCourseStatus(status, best, updated, open?.Id, last, passedAt, attempts.Count);
		}

		/// <summary>May this caller read that person's record? Yourself, or an admin for someone in the same company.</summary>
		public static bool CanReadPerson(bool callerIsAdmin, int callerUserId, int targetUserId, bool targetIsInCallerCompany) =>
			callerUserId == targetUserId || (callerIsAdmin && targetIsInCallerCompany);

		/// <summary>May this caller see this attempt? The owner, or an admin of the same company.</summary>
		public static bool CanReadAttempt(bool callerIsAdmin, int callerUserId, int attemptUserId, int callerCompanyId, int attemptCompanyId) =>
			callerCompanyId == attemptCompanyId && (callerUserId == attemptUserId || callerIsAdmin);

		/// <summary>The earlier report a new one repeats, or null: the same request key from the same person, or (for <c>auto</c>) an open automatic report of the same slide and course version.</summary>
		public static TrainingFeedback? FindDuplicateFeedback(IEnumerable<TrainingFeedback> existing, int companyId, int userId, string requestId, string kind, string courseId, int courseVersion, string slideId)
		{
			var list = existing as IReadOnlyCollection<TrainingFeedback> ?? existing.ToList();
			var byKey = list.FirstOrDefault(f => f.CompanyId == companyId && f.UserId == userId && f.RequestId == requestId);
			if (byKey != null) return byKey;
			if (kind != TrainingFeedbackKind.Auto) return null;
			return list.FirstOrDefault(f => f.Kind == TrainingFeedbackKind.Auto && f.CompanyId == companyId && f.CourseId == courseId && f.CourseVersion == courseVersion && f.SlideId == slideId && TrainingFeedbackStatus.IsOpen(f.Status));
		}

		/// <summary>
		/// Checks an answers request against its slide: every question exactly once, each choice in range. Returns field errors (keys <c>SlideId</c>, <c>Answers</c>), empty when fine.
		/// </summary>
		public static Dictionary<string, string[]> CheckAnswers(TrainingSlide? slide, IReadOnlyList<TrainingAnswerItemDto>? answers)
		{
			var errors = new Dictionary<string, string[]>();
			if (slide == null) { errors["SlideId"] = ["That slide is not part of this course."]; return errors; }
			if (answers == null || answers.Count == 0) { errors["Answers"] = ["Answer every question of the slide."]; return errors; }
			var problems = new List<string>();
			var ids = answers.Select(a => a.QuestionId).ToList();
			if (ids.Distinct().Count() != ids.Count) problems.Add("Each question can be answered only once.");
			if (ids.Any(i => slide.Questions.All(q => q.Id != i))) problems.Add("An answer is for a question that is not on this slide.");
			if (slide.Questions.Any(q => !ids.Contains(q.Id))) problems.Add("Answer every question of the slide.");
			foreach (var a in answers)
			{
				var q = slide.Questions.FirstOrDefault(x => x.Id == a.QuestionId);
				if (q != null && (a.ChoiceIndex < 0 || a.ChoiceIndex >= q.Options.Count)) { problems.Add("A chosen option is out of range."); break; }
			}
			if (problems.Count > 0) errors["Answers"] = problems.Distinct().ToArray();
			return errors;
		}

		/// <summary>A CSV field: a leading = + - or @ gets a ' in front (spreadsheet formulas), then a field with a comma, quote or line break is quoted. Same rule as the billing exports.</summary>
		public static string CsvField(string? value)
		{
			var s = value ?? "";
			if (s.Length > 0 && (s[0] == '=' || s[0] == '+' || s[0] == '-' || s[0] == '@')) s = "'" + s;
			return s.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
		}
	}

	/// <summary>The one place that turns catalog questions into learner DTOs, so the answer key can only leave through an answered question.</summary>
	public static class TrainingMapper
	{
		public static TrainingQuestionDto Question(TrainingQuestion q, TrainingAnswer? answer) => new()
		{
			Id = q.Id, Prompt = q.Prompt, Options = [.. q.Options],
			Result = answer == null ? null : new TrainingAnswerResultDto { ChoiceIndex = answer.ChoiceIndex, Correct = answer.Correct, CorrectIndex = q.Answer, Explain = q.Explain },
		};

		public static TrainingSlideDto Slide(TrainingSlide slide, IReadOnlyDictionary<string, TrainingAnswer> answersByQuestionKey) => new()
		{
			Id = slide.Id, Title = slide.Title, Route = slide.Route, Body = [.. slide.Body],
			Highlights = slide.Highlights.Select(h => new TrainingHighlightDto { Targets = [.. h.Targets], Label = h.Label, Note = h.Note, MissingHint = h.MissingHint }).ToList(),
			Questions = slide.Questions.Select(q => Question(q, answersByQuestionKey.GetValueOrDefault(Key(slide.Id, q.Id)))).ToList(),
			Answered = slide.Questions.All(q => answersByQuestionKey.ContainsKey(Key(slide.Id, q.Id))),
		};

		public static string Key(string slideId, string questionId) => slideId + "|" + questionId;
	}
}
