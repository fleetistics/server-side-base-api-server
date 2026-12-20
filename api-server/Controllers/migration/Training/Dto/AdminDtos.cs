using System.ComponentModel.DataAnnotations;
using db_model.Training;

namespace api_server.Training
{
	/// <summary>Company admin dashboard. <c>Kpis.FullyTrainedCount</c> counts people who passed every required course: the Everyone-track courses, or the admins-track ones when the track filter is <c>admins</c>.</summary>
	public class TrainingDashboardDto
	{
		public TrainingDashboardFiltersDto Filters { get; set; } = default!;

		/// <summary>True when the timeline is weekly (the period is longer than 90 days), else daily.</summary>
		public bool Weekly { get; set; }

		public TrainingKpisDto Kpis { get; set; } = default!;
		public List<TrainingTimelinePointDto> Timeline { get; set; } = [];
		public List<TrainingScatterPointDto> Scatter { get; set; } = [];
		public List<TrainingCourseAnalyticsDto> PerCourse { get; set; } = [];
		public List<TrainingHardQuestionDto> Hardest { get; set; } = [];

		/// <summary>The member list for the person picker: always everyone in the company.</summary>
		public List<TrainingPickerPersonDto> People { get; set; } = [];

		/// <summary>Drill-down for Completions, Pass rate and Avg score: finished attempts in the period, newest first (at most 200).</summary>
		public List<TrainingCompletionDto> RecentCompletions { get; set; } = [];

		/// <summary>Drill-down for Open feedback: the company's open reports, newest first (at most 100).</summary>
		public List<TrainingOpenFeedbackDto> OpenFeedback { get; set; } = [];
	}

	public class TrainingDashboardFiltersDto
	{
		public string Period { get; set; } = "90d";
		public string Track { get; set; } = "all";
		public string? CourseId { get; set; }
		public int? UserId { get; set; }
	}

	public class TrainingKpisDto
	{
		public int FullyTrainedCount { get; set; }
		public int TotalPeopleCount { get; set; }
		public int CompletionsCount { get; set; }
		public int? PassRate { get; set; }
		public int? AvgScore { get; set; }
		public int OpenFeedbackCount { get; set; }
	}

	public class TrainingTimelinePointDto
	{
		public DateTime T { get; set; }
		public int Passes { get; set; }
		public int? AvgScore { get; set; }
	}

	public class TrainingScatterPointDto
	{
		public DateTime T { get; set; }
		public int Score { get; set; }
		public bool Passed { get; set; }
		public string Person { get; set; } = default!;
		public string Course { get; set; } = default!;
	}

	public class TrainingCourseAnalyticsDto
	{
		public string CourseId { get; set; } = default!;
		public string Title { get; set; } = default!;
		public string Track { get; set; } = default!;
		public int Version { get; set; }
		public int Started { get; set; }
		public int Passed { get; set; }
		public int InProgress { get; set; }
		public int? FirstTryPassRate { get; set; }
		public int? AvgScore { get; set; }
		public int? MedianMinutes { get; set; }
	}

	public class TrainingHardQuestionDto
	{
		public string CourseId { get; set; } = default!;
		public string CourseTitle { get; set; } = default!;
		public string SlideTitle { get; set; } = default!;
		public string Prompt { get; set; } = default!;
		public int Answers { get; set; }
		public int WrongRate { get; set; }
	}

	public class TrainingPickerPersonDto
	{
		public int UserId { get; set; }
		public string Name { get; set; } = default!;
	}

	public class TrainingCompletionDto
	{
		public int AttemptId { get; set; }
		public int UserId { get; set; }
		public string Person { get; set; } = default!;
		public string CourseId { get; set; } = default!;
		public string Course { get; set; } = default!;
		public int ScorePercent { get; set; }
		public bool Passed { get; set; }
		public DateTime FinishedAt { get; set; }
	}

	public class TrainingOpenFeedbackDto
	{
		public int Id { get; set; }
		public int UserId { get; set; }
		public string Person { get; set; } = default!;
		public string Course { get; set; } = default!;
		public string Kind { get; set; } = default!;
		public string Message { get; set; } = default!;
		public string Status { get; set; } = default!;
		public DateTime CreatedAt { get; set; }
	}

	public class TrainingDashboardQuery
	{
		/// <summary><c>30d</c>, <c>90d</c> (default), <c>365d</c> or <c>all</c>.</summary>
		public string? Period { get; set; }

		/// <summary><c>all</c> (default), <c>users</c> or <c>admins</c>.</summary>
		public string? Track { get; set; }

		public string? CourseId { get; set; }
		public int? UserId { get; set; }
	}

	public class TrainingPeopleQuery
	{
		/// <summary>Case-insensitive text matched on name and email. At most 100 characters.</summary>
		[MaxLength(TrainingLimits.SearchMax)]
		public string? Search { get; set; }

		/// <summary>A role name (exact, case-insensitive).</summary>
		public string? Role { get; set; }

		/// <summary><c>all</c> (default), <c>trained</c>, <c>in_progress</c> or <c>not_started</c>.</summary>
		public string? Status { get; set; }

		/// <summary><c>name</c> (default), <c>role</c>, <c>status</c>, <c>passed</c>, <c>avgScore</c> or <c>lastActivity</c>.</summary>
		public string? SortBy { get; set; }

		/// <summary><c>asc</c> (default) or <c>desc</c>.</summary>
		public string? SortDir { get; set; }

		public int Page { get; set; } = 1;

		/// <summary>25 (default), 50 or 100.</summary>
		public int PageSize { get; set; } = 25;
	}

	public class TrainingPeoplePageDto
	{
		public List<TrainingPersonRowDto> Items { get; set; } = [];
		public int Total { get; set; }
		public int Page { get; set; }
		public int PageSize { get; set; }
	}

	public class TrainingPersonRowDto
	{
		public int UserId { get; set; }
		public string Name { get; set; } = default!;
		public string? Email { get; set; }
		public string Role { get; set; } = default!;

		/// <summary><c>trained</c> (passed every required course), <c>in_progress</c> (some activity) or <c>not_started</c>.</summary>
		public string Status { get; set; } = default!;

		public int CoursesPassed { get; set; }
		public int CoursesRequired { get; set; }
		public bool FullyTrained { get; set; }

		/// <summary>The mean of the best finished scores of the required courses that were finished.</summary>
		public int? AvgScore { get; set; }

		public DateTime? LastActivity { get; set; }
	}

	/// <summary>A feedback report for the staff queue.</summary>
	public class TrainingFeedbackDto
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public string CompanyName { get; set; } = default!;
		public int UserId { get; set; }
		public string PersonName { get; set; } = default!;
		public string CourseId { get; set; } = default!;
		public string CourseTitle { get; set; } = default!;
		public int CourseVersion { get; set; }
		public string SlideId { get; set; } = default!;
		public string SlideTitle { get; set; } = default!;
		public string Kind { get; set; } = default!;
		public string Message { get; set; } = default!;
		public string Status { get; set; } = default!;
		public string? AdminNote { get; set; }
		public DateTime CreatedAt { get; set; }
		public DateTime UpdatedAt { get; set; }

		/// <summary>Send back when saving.</summary>
		public string Version { get; set; } = default!;
	}

	public class UpdateTrainingFeedbackDto
	{
		/// <summary><c>new</c>, <c>in_progress</c>, <c>fixed</c> or <c>wont_fix</c>. Null leaves it as it is.</summary>
		[MaxLength(TrainingLimits.TrackMax)]
		public string? Status { get; set; }

		/// <summary>Null leaves the note as it is; an empty text clears it.</summary>
		[MaxLength(TrainingLimits.AdminNoteMax)]
		public string? AdminNote { get; set; }

		/// <summary>The <c>Version</c> last read. Required.</summary>
		[MaxLength(TrainingLimits.VersionMax)]
		public string? Version { get; set; }
	}

	public class RunTrainingChecksDto
	{
		/// <summary>The hook selectors found in the portal source, e.g. <c>[data-training="org-add-level"]</c> (public/training-hooks.json).</summary>
		public List<string>? Hooks { get; set; }

		/// <summary>The portal routes that have a page, when known.</summary>
		public List<string>? Routes { get; set; }

		/// <summary>How many source files the manifest scanned (echoed in the result).</summary>
		public int? FileCount { get; set; }
	}

	public class TrainingChecksResultDto
	{
		public DateTime RanAt { get; set; }
		public int Passed { get; set; }
		public int Failed { get; set; }
		public int? FileCount { get; set; }
		public List<TrainingCheckDto> Checks { get; set; } = [];
	}

	public class TrainingCheckDto
	{
		public string Name { get; set; } = default!;
		public bool Passed { get; set; }
		public List<string> Problems { get; set; } = [];
	}
}
