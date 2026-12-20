using System.Text.Json;
using System.Text.RegularExpressions;
using db_model.Training;

namespace api_server.Training
{
	/// <summary>
	/// The course checks as pure functions over the catalog, the template menu routes and the portal's hook manifest, plus in-memory self-tests of the rules (no database).
	/// A problem names the course and slide in plain words.
	/// </summary>
	public static class TrainingCourseChecks
	{
		/// <summary>The API leaves out nulls, so a null <c>Result</c> is not on the wire.</summary>
		private static readonly JsonSerializerOptions NoNulls = new() { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

		private static readonly Regex HookSelector = new(@"^\[(data-training|aria-label|data-help-view)=""([^""]+)""\]$", RegexOptions.Compiled);

		public sealed record Check(string Name, List<string> Problems)
		{
			public bool Passed => Problems.Count == 0;
		}

		private static string Where(TrainingCourse c, TrainingSlide s) => $"\"{c.Title}\" > slide \"{s.Title}\"";

		/// <summary>Runs the catalog checks. <paramref name="menuRoutes"/> are the routes of the template menu; <paramref name="hooks"/> and <paramref name="portalRoutes"/> come from the portal build (null when not sent).</summary>
		public static List<Check> RunCatalogChecks(IReadOnlyList<TrainingCourse> courses, IReadOnlyCollection<string> menuRoutes, IReadOnlyDictionary<string, string> exclusions, IReadOnlyList<string> adminOnlyRoots,
			IReadOnlyCollection<string>? hooks, IReadOnlyCollection<string>? portalRoutes)
		{
			var checks = new List<Check>();
			var slides = courses.SelectMany(c => c.Slides.Select(s => (c, s))).ToList();

			var unique = new List<string>();
			unique.AddRange(courses.GroupBy(c => c.Id).Where(g => g.Count() > 1).Select(g => $"Course id \"{g.Key}\" is used twice."));
			foreach (var c in courses) unique.AddRange(c.Slides.GroupBy(s => s.Id).Where(g => g.Count() > 1).Select(g => $"\"{c.Title}\": slide id \"{g.Key}\" is used twice."));
			checks.Add(new Check("Course and slide ids are unique", unique));

			var basics = new List<string>();
			foreach (var c in courses)
			{
				if (c.Track is not (TrainingTrack.Users or TrainingTrack.Admins)) basics.Add($"\"{c.Title}\": track must be users or admins.");
				if (c.Version < 1) basics.Add($"\"{c.Title}\": version must be 1 or more.");
				if (c.PassPercent != TrainingLimits.PassPercent) basics.Add($"\"{c.Title}\": the pass mark must be {TrainingLimits.PassPercent}%.");
				if (c.Slides.Count == 0) basics.Add($"\"{c.Title}\": a course needs at least one slide.");
			}
			checks.Add(new Check("Courses have a valid track, version and pass mark", basics));

			var routes = new List<string>();
			foreach (var (c, s) in slides)
			{
				if (!menuRoutes.Contains(s.Route)) routes.Add($"{Where(c, s)}: the route {s.Route} is not in the portal menu.");
				else if (portalRoutes is { Count: > 0 } && !portalRoutes.Contains(s.Route)) routes.Add($"{Where(c, s)}: the route {s.Route} has no portal page.");
			}
			checks.Add(new Check("Every slide opens a screen that exists", routes));

			var stable = new List<string>();
			var hookProblems = new List<string>();
			foreach (var (c, s) in slides)
				foreach (var h in s.Highlights)
					foreach (var t in h.Targets)
					{
						if (!HookSelector.IsMatch(t)) stable.Add($"{Where(c, s)}: target {t} must be [data-training=\"...\"], [aria-label=\"...\"] or [data-help-view=\"...\"].");
						else if (hooks == null || hooks.Count == 0) { }
						else if (!hooks.Contains(t)) hookProblems.Add($"{Where(c, s)}: box {h.Label}: no control in the portal source has {t}.");
					}
			checks.Add(new Check("Highlights use stable hooks only", stable));
			if (hooks == null || hooks.Count == 0) hookProblems.Add("No hook manifest was sent: open this page from the portal build (public/training-hooks.json).");
			checks.Add(new Check("Every highlight hook exists in the portal source", hookProblems));

			var coverage = new List<string>();
			var stale = new List<string>();
			var covered = slides.Select(x => x.s.Route).ToHashSet();
			foreach (var route in menuRoutes.OrderBy(r => r, StringComparer.Ordinal))
				if (!covered.Contains(route) && !exclusions.ContainsKey(route)) coverage.Add($"The menu screen {route} has no slide and no written reason in the coverage exclusions.");
			foreach (var route in exclusions.Keys.OrderBy(r => r, StringComparer.Ordinal))
			{
				if (!menuRoutes.Contains(route)) stale.Add($"The exclusion {route} names a screen that is not in the portal menu.");
				else if (covered.Contains(route)) stale.Add($"The exclusion {route} is not needed: a slide covers it.");
			}
			checks.Add(new Check("Every menu screen has a slide or a written reason", coverage));
			checks.Add(new Check("Coverage exclusions are current", stale));

			var admin = new List<string>();
			foreach (var (c, s) in slides.Where(x => x.c.Track == TrainingTrack.Users))
				if (adminOnlyRoots.Any(r => TrainingCourseCatalog.IsUnder(s.Route, r))) admin.Add($"{Where(c, s)}: an Everyone-track slide uses the admin-only screen {s.Route}.");
			checks.Add(new Check("The Everyone track never uses an admin-only screen", admin));

			var questions = new List<string>();
			foreach (var (c, s) in slides)
			{
				if (s.Questions.Count is < 1 or > 3) questions.Add($"{Where(c, s)}: a slide needs 1 to 3 questions (has {s.Questions.Count}).");
				var text = string.Join("\n", s.Body);
				foreach (var h in s.Highlights)
					if (!Regex.IsMatch(text, $@"\({Regex.Escape(h.Label)}\)|\bbox {Regex.Escape(h.Label)}\b", RegexOptions.IgnoreCase)) questions.Add($"{Where(c, s)}: the text never mentions box {h.Label}.");
				foreach (var q in s.Questions)
				{
					var qn = $"{Where(c, s)} > {q.Id}";
					if (q.Options.Count is < 2 or > 5) questions.Add($"{qn}: needs 2 to 5 options.");
					if (q.Options.Distinct(StringComparer.OrdinalIgnoreCase).Count() != q.Options.Count) questions.Add($"{qn}: options must be different.");
					if (q.Answer < 0 || q.Answer >= q.Options.Count) questions.Add($"{qn}: the correct option is out of range.");
					if (string.IsNullOrWhiteSpace(q.Explain)) questions.Add($"{qn}: add an explanation.");
					if (string.IsNullOrWhiteSpace(q.Prompt)) questions.Add($"{qn}: add a question text.");
				}
			}
			checks.Add(new Check("Slide text and questions are well formed", questions));
			return checks;
		}

		/// <summary>In-memory tests of the rules. No database: they call the same pure functions the endpoints use.</summary>
		public static List<Check> RunSelfTests()
		{
			var checks = new List<Check>();
			void Add(string name, Func<List<string>> body)
			{
				List<string> problems;
				try { problems = body(); } catch (Exception ex) { problems = [$"The test threw: {ex.Message}"]; }
				checks.Add(new Check("Self-test: " + name, problems));
			}

			Add("grading and the 80% pass mark", () =>
			{
				var p = new List<string>();
				if (TrainingRules.Score(4, 5) != 80 || !TrainingRules.IsPass(80)) p.Add("4 of 5 must score 80 and pass.");
				if (TrainingRules.Score(3, 5) != 60 || TrainingRules.IsPass(60)) p.Add("3 of 5 must score 60 and fail.");
				if (TrainingRules.Score(2, 3) != 67) p.Add("2 of 3 must round to 67.");
				if (TrainingRules.Score(15, 19) != 79 || TrainingRules.IsPass(TrainingRules.Score(15, 19))) p.Add("15 of 19 is 78.9, so 79: not a pass.");
				if (TrainingRules.Score(1, 8) != 13) p.Add("1 of 8 (12.5) must round half away from zero to 13.");
				return p;
			});
			Add("locked answers", () =>
			{
				var slide = TrainingCourseCatalog.Courses[0].Slides[0];
				var q = slide.Questions[0];
				var ok = slide.Questions.Select(x => new TrainingAnswerItemDto { QuestionId = x.Id, ChoiceIndex = 0 }).ToList();
				var p = new List<string>();
				if (TrainingRules.CheckAnswers(slide, ok).Count != 0) p.Add("A full set of answers must be accepted.");
				if (slide.Questions.Count > 1 && TrainingRules.CheckAnswers(slide, ok.Take(ok.Count - 1).ToList()).Count == 0) p.Add("A partial set must be refused.");
				if (TrainingRules.CheckAnswers(slide, [.. ok, new TrainingAnswerItemDto { QuestionId = q.Id, ChoiceIndex = 0 }]).Count == 0) p.Add("A question answered twice must be refused.");
				if (TrainingRules.CheckAnswers(slide, [new TrainingAnswerItemDto { QuestionId = q.Id, ChoiceIndex = 99 }, .. ok.Skip(1)]).Count == 0) p.Add("An option out of range must be refused.");
				return p;
			});
			Add("a question without an answer has no answer key", () =>
			{
				var p = new List<string>();
				foreach (var s in TrainingCourseCatalog.Courses.SelectMany(c => c.Slides))
				{
					var json = JsonSerializer.Serialize(TrainingMapper.Slide(s, new Dictionary<string, TrainingAnswer>()), NoNulls);
					if (json.Contains("\"Result\"", StringComparison.Ordinal) || json.Contains("CorrectIndex", StringComparison.Ordinal) || json.Contains("\"Explain\"", StringComparison.Ordinal)) p.Add($"Slide {s.Id} leaks the answer key.");
					foreach (var q in s.Questions) if (json.Contains(q.Explain, StringComparison.Ordinal)) p.Add($"Slide {s.Id} contains the explanation of {q.Id}.");
				}
				return p;
			});
			Add("a person sees only their own record unless an admin of the same company", () =>
			{
				var p = new List<string>();
				if (TrainingRules.CanReadPerson(false, 1, 2, true)) p.Add("A learner must not read someone else's record.");
				if (!TrainingRules.CanReadPerson(false, 1, 1, true)) p.Add("A learner must read their own record.");
				if (!TrainingRules.CanReadPerson(true, 1, 2, true)) p.Add("An admin must read a colleague's record.");
				if (TrainingRules.CanReadPerson(true, 1, 2, false)) p.Add("An admin must not read someone from another company.");
				if (TrainingRules.CanReadAttempt(true, 1, 2, 10, 11)) p.Add("An admin must not read an attempt of another company.");
				return p;
			});
			Add("course status and the update since a pass", () =>
			{
				var p = new List<string>();
				var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
				TrainingAttempt A(int id, int version, bool finished, bool passed, int? score) => new() { Id = id, CompanyId = 1, UserId = 1, CourseId = "c", CourseVersion = version, Track = "users", RequestId = "r" + id, TotalQuestions = 5, StartedAt = t0, LastActivityAt = t0, FinishedAt = finished ? t0 : null, Passed = passed, ScorePercent = score };
				var st = TrainingRules.StatusOf([A(1, 1, true, true, 90)], 2);
				if (st.Status != TrainingRules.Passed || !st.UpdatedSincePassed) p.Add("A pass at an older version must stay passed and show updated-since-passed.");
				st = TrainingRules.StatusOf([A(1, 1, true, true, 90), A(2, 2, true, true, 80)], 2);
				if (st.UpdatedSincePassed) p.Add("A pass at the current version clears updated-since-passed.");
				st = TrainingRules.StatusOf([A(1, 2, false, false, null)], 2);
				if (st.Status != TrainingRules.InProgress || st.ActiveAttemptId != 1) p.Add("An open attempt at the current version is in progress.");
				st = TrainingRules.StatusOf([A(1, 1, false, false, null)], 2);
				if (st.Status != TrainingRules.NotStarted) p.Add("An open attempt at an older version is not resumed.");
				st = TrainingRules.StatusOf([A(1, 2, true, false, 60)], 2);
				if (st.Status != TrainingRules.Failed || st.BestScore != 60) p.Add("A finished attempt below the pass mark is failed with its best score.");
				return p;
			});
			Add("feedback de-duplication", () =>
			{
				var p = new List<string>();
				var t = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
				var auto = new TrainingFeedback { Id = 1, CompanyId = 1, UserId = 1, CourseId = "c", CourseVersion = 1, SlideId = "s", Kind = TrainingFeedbackKind.Auto, Message = "m", RequestId = "r1", CreatedAt = t, UpdatedAt = t };
				if (TrainingRules.FindDuplicateFeedback([auto], 1, 1, "r1", TrainingFeedbackKind.Error, "c", 1, "s")?.Id != 1) p.Add("The same request key must return the same report.");
				if (TrainingRules.FindDuplicateFeedback([auto], 1, 2, "r2", TrainingFeedbackKind.Auto, "c", 1, "s")?.Id != 1) p.Add("A second automatic report for the same slide and version must return the open one.");
				auto.Status = TrainingFeedbackStatus.Fixed;
				if (TrainingRules.FindDuplicateFeedback([auto], 1, 2, "r2", TrainingFeedbackKind.Auto, "c", 1, "s") != null) p.Add("A fixed automatic report must not block a new one.");
				if (TrainingRules.FindDuplicateFeedback([auto], 1, 2, "r2", TrainingFeedbackKind.Error, "c", 1, "s") != null) p.Add("Only automatic reports are de-duplicated by slide.");
				return p;
			});
			Add("CSV fields are guarded against formulas", () =>
			{
				var p = new List<string>();
				if (TrainingRules.CsvField("=1+1") != "'=1+1") p.Add("A leading = must be guarded.");
				if (TrainingRules.CsvField("a,b") != "\"a,b\"") p.Add("A comma must be quoted.");
				return p;
			});
			return checks;
		}
	}
}
