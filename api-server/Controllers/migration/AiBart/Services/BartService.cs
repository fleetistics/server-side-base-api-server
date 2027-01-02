using System.Diagnostics;
using api_server.AiCore;
using api_server.Controllers.Menu.Services;
using api_server.PortalAdminDocumentation;
using db_model.AiAssistance;
using db_model.Companies;
using db_model.SupportCases;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.AiBart
{
	public enum BartOutcome { Done, NotFound, InvalidQuestion, InvalidRating }

	public sealed record BartResult<T>(BartOutcome Outcome, T? Value = default);

	public interface IBartService
	{
		Task<BartResult<BartAskResultDto>> AskAsync(int userId, int companyId, BartAskDto request, CancellationToken cancellationToken);
		/// <summary>The caller rates their own answer; the same value again clears it.</summary>
		Task<BartResult<BartRatingDto>> RateAsync(int userId, long entryId, string value, CancellationToken cancellationToken);
		Task<BartOutcome> LogActionAsync(int userId, int companyId, BartActionDto request, CancellationToken cancellationToken);

		// Staff (the caller has been checked by the controller).
		Task<BartLogPageDto> GetLogAsync(string? search, string? rating, int offset, int limit, CancellationToken cancellationToken);
		Task<BartStatsDto> GetStatsAsync(CancellationToken cancellationToken);
		/// <summary>NotFound when the user has no entry in the log.</summary>
		Task<BartResult<BartUserDto>> GetUserAsync(int callerCompanyId, int userId, CancellationToken cancellationToken);
		Task<List<BartLogRowDto>> GetTrainingAsync(CancellationToken cancellationToken);
		Task<List<BartLogRowDto>> GetConversationAsync(string conversationId, CancellationToken cancellationToken);
		/// <summary>Sets, changes or (empty text) removes the correction on an entry.</summary>
		Task<BartOutcome> SetCorrectionAsync(int staffUserId, long entryId, BartCorrectionPutDto request, CancellationToken cancellationToken);
	}

	/// <summary>Ask Bart: answers, ratings, the chat log and the staff corrections that become verified answers.</summary>
	public sealed class BartService : IBartService
	{
		/// <summary>The most corrections Bart loads for one question (newest first); the similar ones are picked from these.</summary>
		public const int MaxTraining = 500;

		public BartService(IRepository repository, IBartBrain brain, IMenuService menu, IAiRequestLogService requestLog, TimeProvider clock, IPortalAdminDocumentationService docs)
		{
			mDocs = docs;
			mRepository = repository;
			mBrain = brain;
			mMenu = menu;
			mRequestLog = requestLog;
			mClock = clock;
		}

		public async Task<BartResult<BartAskResultDto>> AskAsync(int userId, int companyId, BartAskDto request, CancellationToken cancellationToken)
		{
			var question = (request.Question ?? "").Trim();
			if (question.Length == 0) return new(BartOutcome.InvalidQuestion);
			if (question.Length > AiBartEntryLimits.Query) question = question[..AiBartEntryLimits.Query];
			var conversationId = string.IsNullOrWhiteSpace(request.ConversationId) ? "cv-" + Guid.NewGuid().ToString("N")[..16] : request.ConversationId.Trim();

			var watch = Stopwatch.StartNew();
			var screens = BartScreens.Flatten((await mMenu.GetMyMenuAsync(userId, companyId, cancellationToken)).Items);
			// Authored guidance, only for screens of this caller's menu (the service also withholds Portal Admin guidance from other companies).
			var guidance = await mDocs.GetBartGuidanceAsync(companyId, screens.Where(s => s.Path != null).Select(s => s.Path!).ToList(), cancellationToken);
			screens = screens.Select(s => s.Path != null && guidance.TryGetValue(s.Path, out var g) && (!string.IsNullOrWhiteSpace(g.Overview) || g.Steps.Count > 0) ? s with { Doc = new BartScreenDoc(g.Overview, g.Steps) } : s).ToList();
			var history = (request.History ?? []).Select(t => new BartTurn(t.From, t.Text)).ToList();
			var training = await LoadTrainingAsync(cancellationToken);
			var answer = await mBrain.AnswerAsync(new BartAskContext(question, history, screens, training, companyId), cancellationToken);
			watch.Stop();

			var outcome = answer.SourceId == AiBartSource.Verified ? AiRequestOutcome.Verified
				: answer.SourceId == AiBartSource.Model ? AiRequestOutcome.ModelAnswer
				: answer.ErrorCode != null ? AiRequestOutcome.Fallback : AiRequestOutcome.BuiltIn;
			var requestId = await mRequestLog.WriteAsync(new AiRequestRecord(AiAssistant.Bart, companyId, userId, question, outcome, answer.ErrorCode, answer.Model, answer.Provider,
				BartPrompt.Version, answer.ModelCalls, answer.InputTokens, answer.OutputTokens, (int)watch.ElapsedMilliseconds), cancellationToken);

			var entry = new AiBartEntry
			{
				CompanyId = companyId,
				UserId = userId,
				ConversationId = conversationId,
				CreationDate = mClock.GetUtcNow().UtcDateTime,
				KindId = AiBartEntryKind.Question,
				Query = question,
				Response = cut(answer.Text, AiBartEntryLimits.Response)!,
				SourceId = answer.SourceId,
				ScreenPath = cut(answer.ScreenPath, AiBartEntryLimits.ScreenPath),
				TargetLabel = cut(answer.Target, AiBartEntryLimits.TargetLabel),
				TopicId = cut(answer.TopicId, AiBartEntryLimits.TopicId),
				AiRequestId = requestId,
			};
			mRepository.Create(entry);
			await mRepository.SaveAsync(cancellationToken);

			return new(BartOutcome.Done, new BartAskResultDto { EntryId = entry.Id, ConversationId = conversationId, Answer = ToDto(answer, answer.ScreenRoute != null && guidance.TryGetValue(answer.ScreenRoute, out var docGuidance) ? docGuidance.DocRoute : null) });
		}

		public async Task<BartResult<BartRatingDto>> RateAsync(int userId, long entryId, string value, CancellationToken cancellationToken)
		{
			short? wanted = value switch { "up" => AiBartRating.Up, "down" => AiBartRating.Down, _ => null };
			if (wanted == null) return new(BartOutcome.InvalidRating);
			// Another user's entry is "not found", not "forbidden": a guessed id says nothing.
			var entry = await mRepository.GetQueryable<AiBartEntry>(e => e.Id == entryId && e.UserId == userId && e.KindId == AiBartEntryKind.Question).SingleOrDefaultAsync(cancellationToken);
			if (entry == null) return new(BartOutcome.NotFound);
			entry.RatingId = entry.RatingId == wanted ? null : wanted;
			mRepository.Update(entry);
			await mRepository.SaveAsync(cancellationToken);
			return new(BartOutcome.Done, new BartRatingDto { Rating = RatingName(entry.RatingId) });
		}

		public async Task<BartOutcome> LogActionAsync(int userId, int companyId, BartActionDto request, CancellationToken cancellationToken)
		{
			mRepository.Create(new AiBartEntry
			{
				CompanyId = companyId,
				UserId = userId,
				ConversationId = request.ConversationId.Trim(),
				CreationDate = mClock.GetUtcNow().UtcDateTime,
				KindId = AiBartEntryKind.Action,
				Query = cut(request.Label.Trim(), 200)!,
				Response = cut(request.Detail, AiBartEntryLimits.Response) ?? "",
				SourceId = AiBartSource.BuiltIn,
			});
			await mRepository.SaveAsync(cancellationToken);
			return BartOutcome.Done;
		}

		public async Task<BartLogPageDto> GetLogAsync(string? search, string? rating, int offset, int limit, CancellationToken cancellationToken)
		{
			var query = RowsQuery();
			if (!string.IsNullOrWhiteSpace(search))
			{
				// LIKE wildcards in the text are escaped (with an explicit escape character: Npgsql otherwise sends ESCAPE ''): the search is for words, not patterns.
				var like = "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
				query = query.Where(r => EF.Functions.ILike(r.Entry.Query, like, "\\") || EF.Functions.ILike(r.Entry.Response, like, "\\") || (r.Entry.CorrectionText != null && EF.Functions.ILike(r.Entry.CorrectionText, like, "\\"))
					|| EF.Functions.ILike(r.UserName ?? "", like, "\\") || EF.Functions.ILike(r.UserEmail ?? "", like, "\\") || EF.Functions.ILike(r.CompanyName ?? "", like, "\\"));
			}
			// The counts of the three filters come from the same search, before the rating narrows it.
			var all = await query.CountAsync(cancellationToken);
			var up = await query.CountAsync(r => r.Entry.RatingId == AiBartRating.Up, cancellationToken);
			var down = await query.CountAsync(r => r.Entry.RatingId == AiBartRating.Down, cancellationToken);
			var total = all;
			if (rating == "up") (query, total) = (query.Where(r => r.Entry.RatingId == AiBartRating.Up), up);
			else if (rating == "down") (query, total) = (query.Where(r => r.Entry.RatingId == AiBartRating.Down), down);
			limit = Math.Clamp(limit, 1, 100);
			var rows = await query.OrderByDescending(r => r.Entry.CreationDate).ThenByDescending(r => r.Entry.Id).Skip(Math.Max(0, offset)).Take(limit).ToListAsync(cancellationToken);
			return new BartLogPageDto { Rows = await ToRowsAsync(rows, cancellationToken), Total = total, AllCount = all, UpCount = up, DownCount = down };
		}

		public async Task<BartStatsDto> GetStatsAsync(CancellationToken cancellationToken)
		{
			IQueryable<AiBartEntry> entries() => mRepository.GetQueryable<AiBartEntry>().AsNoTracking();
			return new BartStatsDto
			{
				Queries = await entries().CountAsync(e => e.KindId == AiBartEntryKind.Question, cancellationToken),
				ThumbsUp = await entries().CountAsync(e => e.RatingId == AiBartRating.Up, cancellationToken),
				ThumbsDown = await entries().CountAsync(e => e.RatingId == AiBartRating.Down, cancellationToken),
				Corrections = await entries().CountAsync(e => e.CorrectionText != null && e.CorrectionTrain, cancellationToken),
				Actions = await entries().CountAsync(e => e.KindId == AiBartEntryKind.Action, cancellationToken),
			};
		}

		public async Task<BartResult<BartUserDto>> GetUserAsync(int callerCompanyId, int userId, CancellationToken cancellationToken)
		{
			IQueryable<AiBartEntry> entries() => mRepository.GetQueryable<AiBartEntry>(e => e.UserId == userId).AsNoTracking();
			if (!await entries().AnyAsync(cancellationToken)) return new(BartOutcome.NotFound);
			var questions = entries().Where(e => e.KindId == AiBartEntryKind.Question);
			var last = await questions.OrderByDescending(e => e.CreationDate).ThenByDescending(e => e.Id).Select(e => new { e.Query, e.CreationDate }).FirstOrDefaultAsync(cancellationToken);
			return new(BartOutcome.Done, new BartUserDto
			{
				Questions = await questions.CountAsync(cancellationToken),
				ThumbsDown = await entries().CountAsync(e => e.RatingId == AiBartRating.Down, cancellationToken),
				Corrections = await entries().CountAsync(e => e.CorrectionText != null, cancellationToken),
				LastQuestion = last?.Query,
				LastQuestionDate = last?.CreationDate,
				InCallerCompany = await mRepository.GetQueryable<User2Company>(m => m.UserId == userId && m.CompanyId == callerCompanyId).AsNoTracking().AnyAsync(cancellationToken),
			});
		}

		public async Task<List<BartLogRowDto>> GetTrainingAsync(CancellationToken cancellationToken)
		{
			var rows = await RowsQuery().Where(r => r.Entry.CorrectionText != null && r.Entry.CorrectionTrain).OrderByDescending(r => r.Entry.CorrectionDate).Take(MaxTraining).ToListAsync(cancellationToken);
			return await ToRowsAsync(rows, cancellationToken);
		}

		public async Task<List<BartLogRowDto>> GetConversationAsync(string conversationId, CancellationToken cancellationToken)
		{
			var rows = await RowsQuery().Where(r => r.Entry.ConversationId == conversationId).OrderBy(r => r.Entry.CreationDate).ThenBy(r => r.Entry.Id).ToListAsync(cancellationToken);
			return await ToRowsAsync(rows, cancellationToken);
		}

		public async Task<BartOutcome> SetCorrectionAsync(int staffUserId, long entryId, BartCorrectionPutDto request, CancellationToken cancellationToken)
		{
			var entry = await mRepository.GetQueryable<AiBartEntry>(e => e.Id == entryId && e.KindId == AiBartEntryKind.Question).SingleOrDefaultAsync(cancellationToken);
			if (entry == null) return BartOutcome.NotFound;
			var text = request.Text?.Trim();
			if (string.IsNullOrEmpty(text))
			{
				entry.CorrectionText = null;
				entry.CorrectionByUserId = null;
				entry.CorrectionDate = null;
				entry.CorrectionTrain = true;
				entry.CorrectionCompanyId = null;
			}
			else
			{
				entry.CorrectionText = cut(text, AiBartEntryLimits.Correction);
				entry.CorrectionByUserId = staffUserId;
				entry.CorrectionDate = mClock.GetUtcNow().UtcDateTime;
				entry.CorrectionTrain = request.Train != false;
				entry.CorrectionCompanyId = request.CompanyId;
			}
			mRepository.Update(entry);
			await mRepository.SaveAsync(cancellationToken);
			return BartOutcome.Done;
		}

		/// <summary>The corrections Bart may use, newest first. The question each answers is the entry's query; its screen is the screen Bart pointed at.</summary>
		private async Task<IReadOnlyList<BartTrainingItem>> LoadTrainingAsync(CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<AiBartEntry>(e => e.CorrectionText != null && e.CorrectionTrain).AsNoTracking()
				.OrderByDescending(e => e.CorrectionDate).Take(MaxTraining)
				.Select(e => new BartTrainingItem(e.Id, e.Query, e.ScreenPath, e.CorrectionText!, e.CorrectionCompanyId)).ToListAsync(cancellationToken);

		// An object initializer, not a positional record: EF translates a filter on a member of a projection only when the members are bound by name.
		private sealed class EntryRow
		{
			public AiBartEntry Entry { get; init; } = default!;
			public string? UserName { get; init; }
			public string? UserEmail { get; init; }
			public string? CompanyName { get; init; }
		}

		private IQueryable<EntryRow> RowsQuery() =>
			from e in mRepository.GetQueryable<AiBartEntry>().AsNoTracking()
			join u in mRepository.GetQueryable<User>().AsNoTracking() on e.UserId equals u.Id
			join c in mRepository.GetQueryable<Company>().AsNoTracking() on e.CompanyId equals c.Id
			select new EntryRow { Entry = e, UserName = u.DisplayName, UserEmail = u.Email, CompanyName = c.Name };

		private async Task<List<BartLogRowDto>> ToRowsAsync(List<EntryRow> rows, CancellationToken cancellationToken)
		{
			var requestIds = rows.Where(r => r.Entry.AiRequestId != null).Select(r => r.Entry.AiRequestId!.Value).Distinct().ToList();
			var requests = requestIds.Count == 0 ? [] : await mRepository.GetQueryable<AiRequest>(r => requestIds.Contains(r.Id)).AsNoTracking()
				.Select(r => new { r.Id, r.Model, r.InputTokens, r.OutputTokens }).ToDictionaryAsync(r => r.Id, cancellationToken);
			var staffIds = rows.Where(r => r.Entry.CorrectionByUserId != null).Select(r => r.Entry.CorrectionByUserId!.Value).Distinct().ToList();
			var staff = staffIds.Count == 0 ? [] : await mRepository.GetQueryable<User>(u => staffIds.Contains(u.Id)).AsNoTracking().Select(u => new { u.Id, u.DisplayName }).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
			var caseIds = rows.Where(r => r.Entry.SupportCaseId != null).Select(r => r.Entry.SupportCaseId!.Value).Distinct().ToList();
			var cases = caseIds.Count == 0 ? [] : await mRepository.GetQueryable<SupportCase>(c => caseIds.Contains(c.Id)).AsNoTracking().Select(c => new { c.Id, c.Number }).ToDictionaryAsync(c => c.Id, c => c.Number, cancellationToken);
			return rows.Select(r =>
			{
				var e = r.Entry;
				var call = e.AiRequestId != null && requests.TryGetValue(e.AiRequestId.Value, out var found) ? found : null;
				return new BartLogRowDto
				{
					Id = e.Id, ConversationId = e.ConversationId, CreationDate = e.CreationDate, IsAction = e.KindId == AiBartEntryKind.Action,
					UserId = e.UserId, UserName = r.UserName, UserEmail = r.UserEmail, CompanyId = e.CompanyId, CompanyName = r.CompanyName,
					Query = e.Query, Response = e.Response, Source = SourceName(e.SourceId), Rating = RatingName(e.RatingId),
					ScreenPath = e.ScreenPath, TargetLabel = e.TargetLabel, TopicId = e.TopicId,
					Model = call?.Model, InputTokens = call?.InputTokens ?? 0, OutputTokens = call?.OutputTokens ?? 0,
					CorrectionText = e.CorrectionText, CorrectionBy = e.CorrectionByUserId != null && staff.TryGetValue(e.CorrectionByUserId.Value, out var name) ? name : null,
					CorrectionDate = e.CorrectionDate, CorrectionTrain = e.CorrectionTrain, CorrectionCompanyId = e.CorrectionCompanyId,
					SupportCaseNumber = e.SupportCaseId != null && cases.TryGetValue(e.SupportCaseId.Value, out var number) ? number : null,
				};
			}).ToList();
		}

		private static BartAnswerDto ToDto(BartAnswer a, string? docRoute) => new() { DocRoute = docRoute, Text = a.Text, ScreenPath = a.ScreenPath, ScreenRoute = a.ScreenRoute, Target = a.Target, Capture = a.Capture, Escalate = a.Escalate, Source = SourceName(a.SourceId) };

		public static string SourceName(short sourceId) => sourceId == AiBartSource.Verified ? "verified" : sourceId == AiBartSource.Model ? "ai" : "kb";

		public static string? RatingName(short? ratingId) => ratingId == AiBartRating.Up ? "up" : ratingId == AiBartRating.Down ? "down" : null;

		private static string? cut(string? text, int max) => text == null ? null : text.Length <= max ? text : text[..max];

		private readonly IRepository mRepository;
		private readonly IBartBrain mBrain;
		private readonly IMenuService mMenu;
		private readonly IAiRequestLogService mRequestLog;
		private readonly TimeProvider mClock;
		private readonly IPortalAdminDocumentationService mDocs;
	}
}
