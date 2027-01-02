using System.ComponentModel.DataAnnotations;
using db_model.AiAssistance;

namespace api_server.AiBart
{
	/// <summary>An earlier message of the chat; the browser keeps the conversation, Bart is told the last 8.</summary>
	public class BartTurnDto
	{
		/// <summary>"user", "bot" or "agent" (a staff reply).</summary>
		[Required, MaxLength(10)] public string From { get; set; } = "";
		[Required, MaxLength(AiBartEntryLimits.Response)] public string Text { get; set; } = "";
	}

	/// <summary>POST /api/bart/ask.</summary>
	public class BartAskDto
	{
		[Required, MaxLength(AiBartEntryLimits.Query + 500)] public string Question { get; set; } = "";
		/// <summary>The chat window's conversation key; a new one when empty.</summary>
		[MaxLength(AiBartEntryLimits.ConversationId)] public string? ConversationId { get; set; }
		[MaxLength(BartPrompt.MaxHistory * 4)] public List<BartTurnDto>? History { get; set; }
	}

	/// <summary>Bart's answer. <see cref="Source"/>: "verified" (a staff correction), "ai" or "kb" (built-in).</summary>
	public class BartAnswerDto
	{
		public required string Text { get; set; }
		/// <summary>The menu path of the screen the answer is about (a screen the caller can see), or null.</summary>
		public string? ScreenPath { get; set; }
		/// <summary>The portal route of that screen ("Take me there"); null when the screen is only a menu group or there is none.</summary>
		public string? ScreenRoute { get; set; }
		/// <summary>The label of the control to point at on that screen.</summary>
		public string? Target { get; set; }
		/// <summary>True when the browser should show where the control is (the live capture).</summary>
		public required bool Capture { get; set; }
		/// <summary>True when the chat should offer the buttons that bring in a person.</summary>
		public required bool Escalate { get; set; }
		public required string Source { get; set; }
		/// <summary>Portal Admin documentation of the answer's screen; only for SiteOwner callers and Portal Admin screens, otherwise null.</summary>
		public string? DocRoute { get; set; }
	}

	public class BartAskResultDto
	{
		/// <summary>The log entry of this answer: what the rating refers to.</summary>
		public required long EntryId { get; set; }
		public required string ConversationId { get; set; }
		public required BartAnswerDto Answer { get; set; }
	}

	/// <summary>POST /api/bart/log/{id}/rate.</summary>
	public class BartRateDto
	{
		/// <summary>"up" or "down"; the same value again clears the rating.</summary>
		[Required, MaxLength(4)] public string Value { get; set; } = "";
	}

	public class BartRatingDto
	{
		/// <summary>"up", "down" or null.</summary>
		public string? Rating { get; set; }
	}

	/// <summary>POST /api/bart/action: a chat button that is not a question (Open Support Case, Click to Call, Request a Call Back ...).</summary>
	public class BartActionDto
	{
		[Required, MaxLength(AiBartEntryLimits.ConversationId)] public string ConversationId { get; set; } = "";
		[Required, MaxLength(200)] public string Label { get; set; } = "";
		[MaxLength(AiBartEntryLimits.Response)] public string? Detail { get; set; }
	}

	/// <summary>One row of the AI Query Log (staff).</summary>
	public class BartLogRowDto
	{
		public required long Id { get; set; }
		public required string ConversationId { get; set; }
		public required DateTime CreationDate { get; set; }
		public required bool IsAction { get; set; }
		public required int UserId { get; set; }
		public string? UserName { get; set; }
		public string? UserEmail { get; set; }
		public required int CompanyId { get; set; }
		public string? CompanyName { get; set; }
		public required string Query { get; set; }
		public required string Response { get; set; }
		/// <summary>"verified", "ai" or "kb".</summary>
		public required string Source { get; set; }
		/// <summary>"up", "down" or null.</summary>
		public string? Rating { get; set; }
		public string? ScreenPath { get; set; }
		public string? TargetLabel { get; set; }
		public string? TopicId { get; set; }
		public string? Model { get; set; }
		public int InputTokens { get; set; }
		public int OutputTokens { get; set; }
		public string? CorrectionText { get; set; }
		public string? CorrectionBy { get; set; }
		public DateTime? CorrectionDate { get; set; }
		public bool CorrectionTrain { get; set; }
		/// <summary>The company the correction is limited to; null = every company.</summary>
		public int? CorrectionCompanyId { get; set; }
		/// <summary>The support case opened from this entry, shown as CASE-1001; absent when none.</summary>
		public int? SupportCaseNumber { get; set; }
	}

	public class BartLogPageDto
	{
		public required List<BartLogRowDto> Rows { get; set; }
		public required int Total { get; set; }
		/// <summary>The counts of the rating filters for the same search: every entry, thumbs up, thumbs down.</summary>
		public int AllCount { get; set; }
		public int UpCount { get; set; }
		public int DownCount { get; set; }
	}

	/// <summary>The figures of the user profile window of the query log.</summary>
	public class BartUserDto
	{
		public int Questions { get; set; }
		public int ThumbsDown { get; set; }
		/// <summary>Their questions that have a correction.</summary>
		public int Corrections { get; set; }
		public string? LastQuestion { get; set; }
		public DateTime? LastQuestionDate { get; set; }
		/// <summary>The person is a member of the staff member's own company, so User Management shows them.</summary>
		public bool InCallerCompany { get; set; }
	}

	/// <summary>The AI Query Log's headline numbers.</summary>
	public class BartStatsDto
	{
		public required int Queries { get; set; }
		public required int ThumbsUp { get; set; }
		public required int ThumbsDown { get; set; }
		/// <summary>Corrections that Bart uses (training switched on).</summary>
		public required int Corrections { get; set; }
		public required int Actions { get; set; }
	}

	/// <summary>PUT /api/bart/admin/log/{id}/correction. An empty Text removes the correction.</summary>
	public class BartCorrectionPutDto
	{
		[MaxLength(AiBartEntryLimits.Correction)] public string? Text { get; set; }
		/// <summary>"Add to Bart's training data"; default true.</summary>
		public bool? Train { get; set; }
		/// <summary>Limit the correction to one company; null = every company.</summary>
		public int? CompanyId { get; set; }
	}
}
