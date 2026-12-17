using System.ComponentModel.DataAnnotations;
using db_model.Training;

namespace api_server.Training
{
	/// <summary>The caller's training home: the courses they can take and their progress chart.</summary>
	public class MyTrainingDto
	{
		/// <summary>True for a company admin or a SiteOwner: the admins track and the dashboard are open to them.</summary>
		public bool IsAdmin { get; set; }

		public List<TrainingCourseCardDto> Courses { get; set; } = [];

		/// <summary>One bar per course: best score against the pass line.</summary>
		public List<TrainingProgressDto> Progress { get; set; } = [];
	}

	public class TrainingCourseCardDto
	{
		public string Id { get; set; } = default!;
		public string Track { get; set; } = default!;
		public string Title { get; set; } = default!;
		public string Summary { get; set; } = default!;
		public int Version { get; set; }
		public int Minutes { get; set; }
		public int PassPercent { get; set; }
		public int SlideCount { get; set; }
		public int QuestionCount { get; set; }

		/// <summary><c>not_started</c>, <c>in_progress</c>, <c>passed</c> or <c>failed</c>. A pass at any course version counts.</summary>
		public string Status { get; set; } = default!;

		/// <summary>The highest score of a finished attempt.</summary>
		public int? BestScore { get; set; }

		/// <summary>Passed an earlier version of the course, and the current version has not been passed yet.</summary>
		public bool UpdatedSincePassed { get; set; }

		/// <summary>The open attempt at the current course version, if any: Resume continues it.</summary>
		public int? ActiveAttemptId { get; set; }

		public DateTime? LastActivityAt { get; set; }
	}

	public class TrainingProgressDto
	{
		public string CourseId { get; set; } = default!;
		public string Title { get; set; } = default!;
		public string Track { get; set; } = default!;
		public string Status { get; set; } = default!;
		public int? BestScore { get; set; }
		public DateTime? PassedAt { get; set; }
	}

	/// <summary>An attempt with its course. A question that is not answered yet has no answer key.</summary>
	public class TrainingAttemptDto
	{
		public int Id { get; set; }
		public string CourseId { get; set; } = default!;
		public string CourseTitle { get; set; } = default!;
		public int CourseVersion { get; set; }
		public string Track { get; set; } = default!;
		public int PassPercent { get; set; }
		public int TotalQuestions { get; set; }
		public int CorrectCount { get; set; }
		public int? ScorePercent { get; set; }
		public bool Passed { get; set; }
		public DateTime StartedAt { get; set; }
		public DateTime LastActivityAt { get; set; }
		public DateTime? FinishedAt { get; set; }

		/// <summary>The course was updated after this attempt started: answers can no longer be added, start again.</summary>
		public bool Outdated { get; set; }

		/// <summary>How many slides have all their questions answered.</summary>
		public int AnsweredSlides { get; set; }

		public List<TrainingSlideDto> Slides { get; set; } = [];

		/// <summary>The summary of a finished attempt.</summary>
		public TrainingAttemptResultDto? Result { get; set; }
	}

	public class TrainingSlideDto
	{
		public string Id { get; set; } = default!;
		public string Title { get; set; } = default!;
		public string Route { get; set; } = default!;
		public List<TrainingHighlightDto> Highlights { get; set; } = [];
		public List<string> Body { get; set; } = [];
		public bool Answered { get; set; }
		public List<TrainingQuestionDto> Questions { get; set; } = [];
	}

	public class TrainingHighlightDto
	{
		public string[] Targets { get; set; } = [];
		public string Label { get; set; } = default!;
		public string? Note { get; set; }
		public string? MissingHint { get; set; }
	}

	/// <summary>A question as the learner sees it. Unanswered: only <c>Id</c>, <c>Prompt</c> and <c>Options</c>. Answered: <c>Result</c> too (built by <c>TrainingMapper</c> only).</summary>
	public class TrainingQuestionDto
	{
		public string Id { get; set; } = default!;
		public string Prompt { get; set; } = default!;
		public string[] Options { get; set; } = [];

		/// <summary>Present only after the question was answered: the choice, whether it was right, the right option and the explanation.</summary>
		public TrainingAnswerResultDto? Result { get; set; }
	}

	/// <summary>The graded answer of one question. This type carries the answer key: it is only ever built for a question that has been answered.</summary>
	public class TrainingAnswerResultDto
	{
		public int ChoiceIndex { get; set; }
		public bool Correct { get; set; }
		public int CorrectIndex { get; set; }
		public string Explain { get; set; } = default!;
	}

	public class TrainingAttemptResultDto
	{
		public int ScorePercent { get; set; }
		public bool Passed { get; set; }
		public int PassPercent { get; set; }
		public DateTime FinishedAt { get; set; }
		public List<TrainingMissedQuestionDto> Missed { get; set; } = [];
	}

	public class TrainingMissedQuestionDto
	{
		public string SlideTitle { get; set; } = default!;
		public string Prompt { get; set; } = default!;
		public string Chosen { get; set; } = default!;
		public string CorrectText { get; set; } = default!;
		public string Explain { get; set; } = default!;
	}

	public class StartTrainingAttemptDto
	{
		[Required, MaxLength(TrainingLimits.IdMax)]
		public string CourseId { get; set; } = default!;

		/// <summary>A client-made key (1 to 64 characters). Sending the same key again returns the same attempt.</summary>
		[Required, MinLength(1), MaxLength(TrainingLimits.RequestIdMax)]
		public string RequestId { get; set; } = default!;
	}

	public class SubmitAnswersDto
	{
		[Required, MaxLength(TrainingLimits.IdMax)]
		public string SlideId { get; set; } = default!;

		/// <summary>One entry for every question of the slide, each exactly once.</summary>
		[Required]
		public List<TrainingAnswerItemDto> Answers { get; set; } = [];
	}

	public class TrainingAnswerItemDto
	{
		[Required, MaxLength(TrainingLimits.IdMax)]
		public string QuestionId { get; set; } = default!;

		public int ChoiceIndex { get; set; }
	}

	public class SubmitAnswersResultDto
	{
		public string SlideId { get; set; } = default!;
		public List<TrainingGradedAnswerDto> Results { get; set; } = [];
		public TrainingAttemptSummaryDto Attempt { get; set; } = default!;

		/// <summary>Set when this was the last question of the course.</summary>
		public TrainingAttemptResultDto? Result { get; set; }
	}

	public class TrainingGradedAnswerDto
	{
		public string QuestionId { get; set; } = default!;
		public int ChoiceIndex { get; set; }
		public bool Correct { get; set; }
		public int CorrectIndex { get; set; }
		public string Explain { get; set; } = default!;
	}

	public class TrainingAttemptSummaryDto
	{
		public int Id { get; set; }
		public int CorrectCount { get; set; }
		public int TotalQuestions { get; set; }
		public int AnsweredSlides { get; set; }
		public int? ScorePercent { get; set; }
		public bool Passed { get; set; }
		public DateTime? FinishedAt { get; set; }
	}

	/// <summary>One person's training record.</summary>
	public class TrainingPersonRecordDto
	{
		public TrainingPersonDto Person { get; set; } = default!;
		public List<TrainingPersonCourseDto> Courses { get; set; } = [];
		public List<TrainingPersonAttemptDto> Attempts { get; set; } = [];
	}

	public class TrainingPersonDto
	{
		public int UserId { get; set; }
		public string Name { get; set; } = default!;
		public string? Email { get; set; }
		public string Role { get; set; } = default!;
		public bool IsAdmin { get; set; }
	}

	public class TrainingPersonCourseDto
	{
		public string CourseId { get; set; } = default!;
		public string Title { get; set; } = default!;
		public string Track { get; set; } = default!;
		public int Version { get; set; }
		public string Status { get; set; } = default!;
		public int? BestScore { get; set; }
		public DateTime? PassedAt { get; set; }
		public bool UpdatedSincePassed { get; set; }
		public int Attempts { get; set; }
	}

	public class TrainingPersonAttemptDto
	{
		public int Id { get; set; }
		public string CourseId { get; set; } = default!;
		public string CourseTitle { get; set; } = default!;
		public int CourseVersion { get; set; }
		public DateTime StartedAt { get; set; }
		public DateTime? FinishedAt { get; set; }
		public int? ScorePercent { get; set; }
		public bool Passed { get; set; }
	}

	public class PostTrainingFeedbackDto
	{
		[Required, MaxLength(TrainingLimits.IdMax)]
		public string CourseId { get; set; } = default!;

		[Required, MaxLength(TrainingLimits.IdMax)]
		public string SlideId { get; set; } = default!;

		/// <summary><c>error</c>, <c>suggestion</c> or <c>auto</c> (filed by the player when a screen target is missing).</summary>
		[Required, MaxLength(TrainingLimits.TrackMax)]
		public string Kind { get; set; } = default!;

		/// <summary>Trimmed; 1 to 2000 characters.</summary>
		[Required]
		public string Message { get; set; } = default!;

		[Required, MinLength(1), MaxLength(TrainingLimits.RequestIdMax)]
		public string RequestId { get; set; } = default!;
	}

	public class TrainingFeedbackReceiptDto
	{
		public int Id { get; set; }

		/// <summary>False when an earlier report was returned (same request key, or an open automatic report for the slide).</summary>
		public bool Created { get; set; }

		public string Kind { get; set; } = default!;
		public string Status { get; set; } = default!;
	}
}
