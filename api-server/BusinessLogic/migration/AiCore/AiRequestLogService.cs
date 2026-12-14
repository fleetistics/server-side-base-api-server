using db_model.AiAssistance;
using exs.Database.Commons.Interfaces;

namespace api_server.AiCore
{
	/// <summary>What one assistant request did, as written to <c>ai_request</c>. <paramref name="Question"/> is the original text (never the masked one).</summary>
	public sealed record AiRequestRecord(
		short AssistantId,
		int CompanyId,
		int UserId,
		string Question,
		short OutcomeId,
		string? ErrorCode = null,
		string? Model = null,
		string? Provider = null,
		string? PromptVersion = null,
		short ModelCalls = 0,
		int InputTokens = 0,
		int OutputTokens = 0,
		int ElapsedMs = 0,
		int? MaskCount = null);

	public interface IAiRequestLogService
	{
		/// <summary>Writes one row and returns its id. Texts longer than their column are cut, so a long question never loses the log row.</summary>
		Task<long> WriteAsync(AiRequestRecord record, CancellationToken cancellationToken);
	}

	/// <summary>The shared request log of every AI assistant (one row per question or chat action).</summary>
	public sealed class AiRequestLogService : IAiRequestLogService
	{
		public AiRequestLogService(IRepository repository, TimeProvider clock)
		{
			mRepository = repository;
			mClock = clock;
		}

		public async Task<long> WriteAsync(AiRequestRecord record, CancellationToken cancellationToken)
		{
			var row = new AiRequest
			{
				AssistantId = record.AssistantId,
				CompanyId = record.CompanyId,
				UserId = record.UserId,
				CreationDate = mClock.GetUtcNow().UtcDateTime,
				Question = cut(record.Question, AiRequestLimits.Question) ?? "",
				OutcomeId = record.OutcomeId,
				ErrorCode = cut(record.ErrorCode, AiRequestLimits.ErrorCode),
				Model = cut(record.Model, AiRequestLimits.Model),
				Provider = cut(record.Provider, AiRequestLimits.Provider),
				PromptVersion = cut(record.PromptVersion, AiRequestLimits.PromptVersion),
				ModelCalls = record.ModelCalls,
				InputTokens = Math.Max(0, record.InputTokens),
				OutputTokens = Math.Max(0, record.OutputTokens),
				ElapsedMs = Math.Max(0, record.ElapsedMs),
				MaskCount = record.MaskCount,
			};
			mRepository.Create(row);
			await mRepository.SaveAsync(cancellationToken);
			return row.Id;
		}

		private static string? cut(string? text, int max) => text == null ? null : text.Length <= max ? text : text[..max];

		private readonly IRepository mRepository;
		private readonly TimeProvider mClock;
	}
}
