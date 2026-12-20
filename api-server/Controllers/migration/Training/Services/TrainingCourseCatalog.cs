using db_model.Training;

namespace api_server.Training
{
	/// <summary>One course: its slides carry the questions and the answer key, which never leave the server before a question is answered.</summary>
	public sealed record TrainingCourse(string Id, string Track, string Title, string Summary, int Version, int Minutes, int PassPercent, IReadOnlyList<TrainingSlide> Slides)
	{
		public int QuestionCount => Slides.Sum(s => s.Questions.Count);
	}

	/// <summary>One slide: the portal route captured live for it, the controls to box, the text and 1 to 3 questions.</summary>
	public sealed record TrainingSlide(string Id, string Title, string Route, IReadOnlyList<TrainingHighlight> Highlights, IReadOnlyList<string> Body, IReadOnlyList<TrainingQuestion> Questions);

	/// <summary>A numbered red box. <c>Targets</c> are selectors (the first one on screen gets the box); <c>MissingHint</c> is shown when none is on screen.</summary>
	public sealed record TrainingHighlight(IReadOnlyList<string> Targets, string Label, string? Note, string? MissingHint);

	/// <summary>A multiple-choice question. <c>Answer</c> is the index of the one correct option.</summary>
	public sealed record TrainingQuestion(string Id, string Prompt, IReadOnlyList<string> Options, int Answer, string Explain);

	/// <summary>The course content as code (static, versioned with the portal screens it describes).</summary>
	public static class TrainingCourseCatalog
	{
		public static IReadOnlyList<TrainingCourse> Courses { get; } = TrainingCourseData.Build();

		/// <summary>Menu routes that have no slide, with the reason. Used by the course checks.</summary>
		public static IReadOnlyDictionary<string, string> CoverageExclusions { get; } = TrainingCourseData.CoverageExclusions();

		/// <summary>Route prefixes only admins can open; an Everyone-track slide may not use them.</summary>
		public static IReadOnlyList<string> AdminOnlyRoots { get; } = TrainingCourseData.AdminOnlyRoots();

		public static TrainingCourse? Find(string? id) => Courses.FirstOrDefault(c => c.Id == id);

		/// <summary>The courses a person can take: the Everyone track, and the admin track too for an admin.</summary>
		public static IEnumerable<TrainingCourse> For(bool isAdmin) => Courses.Where(c => c.Track == TrainingTrack.Users || isAdmin);

		/// <summary>True when the route is the root or below it (segment boundary: "/admin" does not match "/administration").</summary>
		public static bool IsUnder(string route, string root) => route == root || route.StartsWith(root + "/", StringComparison.Ordinal);
	}
}
