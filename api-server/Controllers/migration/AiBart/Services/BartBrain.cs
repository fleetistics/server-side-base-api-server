using api_server.AiCore;
using db_model.AiAssistance;

namespace api_server.AiBart
{
	/// <summary>What Bart needs to answer one question.</summary>
	/// <param name="History">Earlier messages of this conversation, oldest first (sent by the browser).</param>
	/// <param name="Screens">The screens this user can see.</param>
	/// <param name="Training">Staff corrections switched on, newest first.</param>
	public sealed record BartAskContext(string Question, IReadOnlyList<BartTurn> History, IReadOnlyList<BartScreen> Screens, IReadOnlyList<BartTrainingItem> Training, int CompanyId);

	public interface IBartBrain
	{
		Task<BartAnswer> AnswerAsync(BartAskContext context, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Bart's answer order, as in the prototype:
	/// 1. a verified answer (a staff correction at least 50 % similar): its text, no model call;
	/// 2. small talk: a canned reply, no model call;
	/// 3. the model, told the user's screens, the most similar corrections and the last 8 messages;
	/// 4. the built-in answer (topics, screen names, "not certain"), also when the model is off, failed or replied badly.
	/// When the model and a built-in topic point at the same screen, or the model names none, the topic's precise target is used.
	/// The model gets no portal data and no names beyond what the user typed: <c>Ai:MaskEntities:Bart</c> is off by design (see the AI assistance memory) and is not read here.
	/// </summary>
	public sealed class BartBrain : IBartBrain
	{
		/// <summary>Model calls for one question: one retry after a bad reply or a transient error, none after a timeout.</summary>
		public const int Attempts = 2;
		public const int MaxOutputTokens = 600;

		public BartBrain(IChatModelClient model)
		{
			mModel = model;
		}

		public async Task<BartAnswer> AnswerAsync(BartAskContext context, CancellationToken cancellationToken)
		{
			var question = context.Question.Trim();
			var usable = BartKb.UsableCorrections(context.Training, context.Screens, context.CompanyId);
			var verified = BartKb.MatchCorrection(question, usable);
			var local = BartKb.LocalAnswer(question, context.Screens);

			if (verified != null)
			{
				// The correction's own screen when it names one, otherwise whatever the built-in rules found.
				var screen = BartScreens.Find(context.Screens, verified.ScreenPath);
				return local with
				{
					Text = verified.CorrectionText, SourceId = AiBartSource.Verified, Escalate = false, VerifiedFromEntryId = verified.EntryId,
					Capture = local.Capture || BartKb.HelpRx.IsMatch(question),
					ScreenPath = screen?.Breadcrumb ?? local.ScreenPath, ScreenRoute = screen?.Path ?? local.ScreenRoute,
				};
			}
			if (BartKb.SmallTalkRx.IsMatch(question)) return local;

			var (answer, calls, inTokens, outTokens, error) = await askModelAsync(question, context, usable, cancellationToken);
			if (answer == null) return local with { ModelCalls = calls, InputTokens = inTokens, OutputTokens = outTokens, ErrorCode = error };

			// Merge: the built-in topic knows the precise control, the model knows the wording.
			if (local.Capture && (answer.ScreenPath == null || answer.ScreenPath == local.ScreenPath))
				return answer with { ScreenPath = local.ScreenPath, ScreenRoute = local.ScreenRoute, Target = local.Target, Capture = true, TopicId = local.TopicId };
			if (!answer.Capture && local.Capture && BartKb.HelpRx.IsMatch(question))
				return answer with { ScreenPath = local.ScreenPath, ScreenRoute = local.ScreenRoute, Target = local.Target, Capture = true, TopicId = local.TopicId };
			return answer;
		}

		private async Task<(BartAnswer? Answer, short Calls, int InputTokens, int OutputTokens, string? Error)> askModelAsync(
			string question, BartAskContext context, IReadOnlyList<BartTrainingItem> usable, CancellationToken cancellationToken)
		{
			var request = new ChatRequest(
				[ChatMessage.System(BartPrompt.SystemPrompt), ChatMessage.User(BartPrompt.BuildUserMessage(question, context.Screens, BartPrompt.PickVerified(question, usable), context.History))],
				MaxOutputTokens: MaxOutputTokens, JsonSchema: BartPrompt.ReplySchema);
			var calls = (short)0;
			int inTokens = 0, outTokens = 0;
			string? error = null;
			for (var attempt = 0; attempt < Attempts; attempt++)
			{
				try
				{
					calls++;
					var reply = await mModel.CompleteAsync(request, cancellationToken);
					inTokens += reply.PromptTokens;
					outTokens += reply.CompletionTokens;
					var parsed = BartPrompt.ParseReply(reply.Content, context.Screens);
					if (parsed == null) { error = "bad_reply"; continue; }
					var screen = parsed.Screen == null ? null : context.Screens.First(s => s.Id == parsed.Screen);
					var answer = new BartAnswer(parsed.Answer, screen?.Breadcrumb, screen?.Path, parsed.Target, parsed.Help && (screen != null || parsed.Target != null), parsed.Escalate,
						AiBartSource.Model, Model: reply.Model, Provider: reply.Provider, ModelCalls: calls, InputTokens: inTokens, OutputTokens: outTokens);
					return (answer, calls, inTokens, outTokens, null);
				}
				catch (ChatModelException ex)
				{
					error = ex.IsNotConfigured ? "not_configured" : ex.IsTimeout ? "timeout" : ex.IsTransient ? "unreachable" : "refused";
					// Not configured, a refusal and a timeout are not worth a second try; the built-in answer is quicker than waiting again.
					if (ex.IsNotConfigured || ex.IsTimeout || !ex.IsTransient) break;
				}
			}
			return (null, calls, inTokens, outTokens, error);
		}

		private readonly IChatModelClient mModel;
	}
}
