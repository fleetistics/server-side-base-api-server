using api_server.AiCore;
using db_model.AiAssistance;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_server.AiAgent
{
	/// <summary>A company's credits for the current month. <paramref name="Left"/> never goes below 0.</summary>
	public sealed record AgentBalance(int Free, int Used, int Left, int PerQuestion, int QuestionsLeft, DateTime ResetsOnUtc);

	public interface IAgentLedgerService
	{
		Task<AgentBalance> GetBalanceAsync(int companyId, CancellationToken cancellationToken);
		/// <summary>Holds the credits of one question before the model is called, so parallel questions cannot spend the same credits. Null = not enough credits.</summary>
		Task<AiAgentRun?> ReserveAsync(int companyId, int userId, string label, string skillKeys, CancellationToken cancellationToken);
		/// <summary>Ends the question: <paramref name="charged"/> credits (0 for a free fallback answer), the answer shown, and the request log row.</summary>
		Task CommitAsync(AiAgentRun run, short modeId, int charged, string answerJson, long aiRequestId, CancellationToken cancellationToken);
		/// <summary>The request failed before an answer: nothing is charged.</summary>
		Task ReleaseAsync(AiAgentRun run, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The credit ledger: the rows of <c>ai_agent_run</c>. A month's free credits are the allowance minus the credits of that month's Done rows and of Held rows that are
	/// not stale. Free credits do not carry over; purchased credits come later as a second source.
	/// <para>
	/// Concurrency: a hold is inserted first, then checked against the rows before it (by id), so two questions racing for the last credits cannot both win. A question
	/// that is not seen by the other (uncommitted at that moment) can overshoot by one question's credits at most, which is accepted: it costs less than a model call.
	/// </para>
	/// </summary>
	public sealed class AgentLedgerService : IAgentLedgerService
	{
		public AgentLedgerService(IRepository repository, IOptions<AiOptions> options, TimeProvider clock)
		{
			mRepository = repository;
			mOptions = options.Value.Agent;
			mClock = clock;
		}

		public async Task<AgentBalance> GetBalanceAsync(int companyId, CancellationToken cancellationToken)
		{
			var now = mClock.GetUtcNow().UtcDateTime;
			var used = await countedRows(companyId, now).SumAsync(r => (int?)r.Credits, cancellationToken) ?? 0;
			var left = Math.Max(0, mOptions.FreeCreditsPerMonth - used);
			var per = Math.Max(1, mOptions.CreditsPerQuestion);
			return new AgentBalance(mOptions.FreeCreditsPerMonth, used, left, per, left / per, monthStart(now).AddMonths(1));
		}

		public async Task<AiAgentRun?> ReserveAsync(int companyId, int userId, string label, string skillKeys, CancellationToken cancellationToken)
		{
			var now = mClock.GetUtcNow().UtcDateTime;
			var credits = Math.Max(1, mOptions.CreditsPerQuestion);
			var run = new AiAgentRun
			{
				CompanyId = companyId, UserId = userId, CreationDate = now, StatusId = AiAgentRunStatus.Held, Credits = credits,
				Label = cut(label, AiAgentLimits.Label), SkillKeys = cut(skillKeys, AiAgentLimits.SkillKeys),
			};
			mRepository.Create(run);
			await mRepository.SaveAsync(cancellationToken);

			var before = await countedRows(companyId, now).Where(r => r.Id < run.Id).SumAsync(r => (int?)r.Credits, cancellationToken) ?? 0;
			if (before + credits <= mOptions.FreeCreditsPerMonth) return run;
			run.StatusId = AiAgentRunStatus.Released;
			run.Credits = 0;
			mRepository.Update(run);
			await mRepository.SaveAsync(cancellationToken);
			return null;
		}

		public async Task CommitAsync(AiAgentRun run, short modeId, int charged, string answerJson, long aiRequestId, CancellationToken cancellationToken)
		{
			run.StatusId = AiAgentRunStatus.Done;
			run.ModeId = modeId;
			run.Credits = Math.Min(Math.Max(0, charged), run.Credits); // never more than was held
			run.AnswerJson = cut(answerJson, AiAgentLimits.Answer);
			run.AiRequestId = aiRequestId;
			mRepository.Update(run);
			await mRepository.SaveAsync(cancellationToken);
		}

		public async Task ReleaseAsync(AiAgentRun run, CancellationToken cancellationToken)
		{
			run.StatusId = AiAgentRunStatus.Released;
			run.Credits = 0;
			mRepository.Update(run);
			await mRepository.SaveAsync(cancellationToken);
		}

		/// <summary>The rows that count against this month's allowance.</summary>
		private IQueryable<AiAgentRun> countedRows(int companyId, DateTime now)
		{
			var start = monthStart(now);
			var staleBefore = now.AddMinutes(-Math.Max(1, mOptions.HoldMinutes));
			return mRepository.GetQueryable<AiAgentRun>(r => r.CompanyId == companyId && r.CreationDate >= start
				&& (r.StatusId == AiAgentRunStatus.Done || (r.StatusId == AiAgentRunStatus.Held && r.CreationDate > staleBefore))).AsNoTracking();
		}

		private static DateTime monthStart(DateTime utc) => new(utc.Year, utc.Month, 1, 0, 0, 0, DateTimeKind.Utc);
		private static string cut(string text, int max) => text.Length <= max ? text : text[..max];

		private readonly IRepository mRepository;
		private readonly AiAgentOptions mOptions;
		private readonly TimeProvider mClock;
	}
}
