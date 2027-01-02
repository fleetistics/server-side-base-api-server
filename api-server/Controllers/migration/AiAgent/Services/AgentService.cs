using System.Text.Json;
using api_server.AiCore;
using api_server.Training;
using db_model.AiAssistance;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_server.AiAgent
{
	public enum AgentOutcome { Done, InvalidQuestion, NotAvailable, NotFound, InvalidSkill, InvalidSetting }
	public sealed record AgentResult<T>(AgentOutcome Outcome, T? Value = default);

	public interface IAgentService
	{
		Task<AgentStateDto> GetStateAsync(int userId, int companyId, bool canAdminister, CancellationToken cancellationToken);
		Task<AgentResult<AgentResultDto>> AskAsync(int userId, int companyId, AgentAskDto request, CancellationToken cancellationToken);
		Task<AgentResult<AgentResultDto>> GetRunAsync(int userId, int companyId, long runId, CancellationToken cancellationToken);
		Task<AgentResult<AgentSkillDto>> SaveSkillAsync(int userId, int companyId, string key, AgentSkillPutDto request, CancellationToken cancellationToken);
		Task<AgentResult<AgentSkillDto>> CreateSkillAsync(int companyId, AgentSkillPutDto request, CancellationToken cancellationToken);
		Task<AgentOutcome> DeleteSkillAsync(int companyId, string key, CancellationToken cancellationToken);
		Task<AgentOutcome> SaveSettingsAsync(int companyId, AgentSettingsPutDto request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The AI Agent: route a question to skills, hold credits, calculate the facts from the company's data, let the model write the words around them, check the
	/// reply, charge only for a model answer. Numbers come from code; words from the model; the facts themselves are the free fallback.
	/// </summary>
	public sealed class AgentService : IAgentService
	{
		public AgentService(IRepository repository, IChatModelClient model, IAgentLedgerService ledger, IAgentDataService data, IAiRequestLogService requestLog,
			IOptions<AiOptions> options, TimeProvider clock, IAgentTopicDataService topicData, ITrainingAccess training, api_server.OrgAccess.IOrgAccessService access)
		{
			mTopicData = topicData;
			mTraining = training;
			mAccess = access;
			mRepository = repository;
			mModel = model;
			mLedger = ledger;
			mData = data;
			mRequestLog = requestLog;
			mOptions = options.Value;
			mClock = clock;
		}

		// ---------------- state and skills ----------------

		public async Task<AgentStateDto> GetStateAsync(int userId, int companyId, bool canAdminister, CancellationToken cancellationToken)
		{
			var balance = await mLedger.GetBalanceAsync(companyId, cancellationToken);
			var trainer = await mTraining.IsAdminAsync(userId, companyId, cancellationToken);
			var skills = await skillsAsync(companyId, trainer, cancellationToken);
			var monthStart = new DateTime(mClock.GetUtcNow().Year, mClock.GetUtcNow().Month, 1, 0, 0, 0, DateTimeKind.Utc);
			var done = mRepository.GetQueryable<AiAgentRun>(r => r.CompanyId == companyId && r.StatusId == AiAgentRunStatus.Done).AsNoTracking();
			// A training answer is listed for training administrators only. (The column's collation does not allow a text search, hence the explicit one.)
			var listed = trainer ? done : done.Where(r => !EF.Functions.Collate(r.SkillKeys, "default").Contains(AgentSkills.TrainingKey));
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			if (!reach.IsAll)
			{
				// An answer may name anything its asker could see then: only one's own, and none made with more than one sees now.
				var units = reach.UnitIds!;
				listed = listed.Where(r => r.UserId == userId && r.ReachUnitIds != null && r.ReachUnitIds.All(u => units.Contains(u)));
			}
			var recent = await listed.OrderByDescending(r => r.Id).Take(10).ToListAsync(cancellationToken);
			return new AgentStateDto
			{
				Balance = toDto(balance),
				QuestionsThisMonth = await done.CountAsync(r => r.CreationDate >= monthStart, cancellationToken),
				Skills = skills.Select(toDto).ToList(),
				Queries = AgentSkills.DefaultQueries.Select(q => new AgentQueryDto { TopicId = q.TopicId, Label = q.Label, Icon = q.Icon, Prompt = q.Prompt, Available = AgentSkills.HasData(q.TopicId) && (q.TopicId != AiAgentTopic.Training || trainer) }).ToList(),
				SavingsPrompts = AgentSkills.SavingsPrompts.ToList(),
				Recent = recent.Select(r => new AgentRunRowDto { Id = r.Id, Label = r.Label, Mode = r.ModeId == AiAgentMode.Model ? "model" : "fallback", Credits = r.Credits, Skills = r.SkillKeys.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList(), CreationDate = unix(r.CreationDate) }).ToList(),
				FuelPricePerGallon = await mData.FuelPriceAsync(companyId, cancellationToken),
				DefaultFuelPricePerGallon = mOptions.Agent.DefaultFuelPricePerGallon,
				CanAdminister = canAdminister,
				NewSkillTemplate = AgentSkills.NewSkillTemplate,
				MaxSkillMdLength = AgentSkills.MaxSkillMdLength,
			};
		}

		/// <summary>The built-in skills with the company's edits applied, then its custom skills.</summary>
		private async Task<List<AgentSkill>> skillsAsync(int companyId, bool trainer, CancellationToken cancellationToken)
		{
			var rows = await mRepository.GetQueryable<AiAgentSkill>(s => s.CompanyId == companyId).AsNoTracking().ToListAsync(cancellationToken);
			var list = new List<AgentSkill>();
			foreach (var b in AgentSkills.BuiltIn)
			{
				var edit = rows.FirstOrDefault(r => !r.IsCustom && r.SkillKey == b.Key);
				// An edit is ignored for a built-in skill that is switched off (it cannot be edited, so a row would be stale anyway).
				list.Add(edit != null && b.Available ? b with { Triggers = AgentSkills.ParseTriggers(edit.Triggers), SkillMd = edit.SkillMd, Edited = true } : b);
			}
			foreach (var c in rows.Where(r => r.IsCustom).OrderBy(r => r.Id))
				list.Add(new AgentSkill(c.SkillKey, c.Name, "Sparkles", c.TopicId, AgentSkills.ParseTriggers(c.Triggers), [TopicName(c.TopicId)], c.SkillMd, false, false, AgentSkills.CustomTopic(c.TopicId)));
			// Without training administration the training topic is not offered, not routed to and not answered.
			return trainer ? list : list.Select(s => s.TopicId == AiAgentTopic.Training ? s with { Available = false } : s).ToList();
		}

		public async Task<AgentResult<AgentSkillDto>> SaveSkillAsync(int userId, int companyId, string key, AgentSkillPutDto request, CancellationToken cancellationToken)
		{
			var trainer = await mTraining.IsAdminAsync(userId, companyId, cancellationToken);
			var skillMd = request.SkillMd?.Trim() ?? "";
			if (skillMd.Length == 0 || skillMd.Length > AgentSkills.MaxSkillMdLength) return new(AgentOutcome.InvalidSkill);
			var builtIn = AgentSkills.BuiltIn.FirstOrDefault(s => s.Key == key);
			var row = await mRepository.GetQueryable<AiAgentSkill>(s => s.CompanyId == companyId && s.SkillKey == key).SingleOrDefaultAsync(cancellationToken);
			var triggers = string.Join(", ", AgentSkills.ParseTriggers(request.Triggers));

			if (builtIn != null)
			{
				if (!builtIn.Available || (builtIn.TopicId == AiAgentTopic.Training && !trainer)) return new(AgentOutcome.NotAvailable);
				if (row == null) { row = new AiAgentSkill { CompanyId = companyId, SkillKey = key, IsCustom = false, Name = builtIn.Name, TopicId = builtIn.TopicId, Triggers = triggers, SkillMd = skillMd }; mRepository.Create(row); }
				else { row.Triggers = triggers; row.SkillMd = skillMd; mRepository.Update(row); }
			}
			else
			{
				if (row == null || !row.IsCustom) return new(AgentOutcome.NotFound);
				var name = request.Name?.Trim();
				if (string.IsNullOrEmpty(name)) return new(AgentOutcome.InvalidSkill);
				if (request.TopicId is { } topic) { if (!AgentSkills.CustomTopic(topic)) return new(AgentOutcome.InvalidSkill); row.TopicId = topic; }
				row.Name = name; row.Triggers = triggers; row.SkillMd = skillMd;
				mRepository.Update(row);
			}
			await mRepository.SaveAsync(cancellationToken);
			return new(AgentOutcome.Done, toDto((await skillsAsync(companyId, trainer, cancellationToken)).First(s => s.Key == key)));
		}

		public async Task<AgentResult<AgentSkillDto>> CreateSkillAsync(int companyId, AgentSkillPutDto request, CancellationToken cancellationToken)
		{
			var name = request.Name?.Trim();
			var skillMd = request.SkillMd?.Trim() ?? "";
			if (string.IsNullOrEmpty(name) || skillMd.Length == 0 || skillMd.Length > AgentSkills.MaxSkillMdLength) return new(AgentOutcome.InvalidSkill);
			var topic = request.TopicId ?? AiAgentTopic.Savings;
			if (!AgentSkills.CustomTopic(topic)) return new(AgentOutcome.InvalidSkill);
			var key = "custom-" + Guid.NewGuid().ToString("N")[..8];
			mRepository.Create(new AiAgentSkill { CompanyId = companyId, SkillKey = key, IsCustom = true, Name = name, TopicId = topic, Triggers = string.Join(", ", AgentSkills.ParseTriggers(request.Triggers)), SkillMd = skillMd });
			await mRepository.SaveAsync(cancellationToken);
			// A custom skill never uses Training, so the caller's training access does not matter here.
			return new(AgentOutcome.Done, toDto((await skillsAsync(companyId, false, cancellationToken)).First(s => s.Key == key)));
		}

		/// <summary>Deletes a custom skill, or resets an edited built-in one to its original text.</summary>
		public async Task<AgentOutcome> DeleteSkillAsync(int companyId, string key, CancellationToken cancellationToken)
		{
			var row = await mRepository.GetQueryable<AiAgentSkill>(s => s.CompanyId == companyId && s.SkillKey == key).SingleOrDefaultAsync(cancellationToken);
			if (row == null) return AgentSkills.BuiltIn.Any(s => s.Key == key) ? AgentOutcome.Done : AgentOutcome.NotFound; // an unedited built-in skill is already at its original text
			mRepository.Delete(row);
			await mRepository.SaveAsync(cancellationToken);
			return AgentOutcome.Done;
		}

		public async Task<AgentOutcome> SaveSettingsAsync(int companyId, AgentSettingsPutDto request, CancellationToken cancellationToken)
		{
			if (request.FuelPricePerGallon is { } p && (p <= 0 || p >= 100)) return AgentOutcome.InvalidSetting;
			var row = await mRepository.GetQueryable<AiCompanySetting>(s => s.CompanyId == companyId).SingleOrDefaultAsync(cancellationToken);
			if (row == null) { mRepository.Create(new AiCompanySetting { CompanyId = companyId, FuelPricePerGallon = request.FuelPricePerGallon }); }
			else { row.FuelPricePerGallon = request.FuelPricePerGallon; mRepository.Update(row); }
			await mRepository.SaveAsync(cancellationToken);
			return AgentOutcome.Done;
		}

		// ---------------- asking ----------------

		public async Task<AgentResult<AgentResultDto>> GetRunAsync(int userId, int companyId, long runId, CancellationToken cancellationToken)
		{
			var run = await mRepository.GetQueryable<AiAgentRun>(r => r.Id == runId && r.CompanyId == companyId && r.StatusId == AiAgentRunStatus.Done).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (run?.AnswerJson == null) return new(AgentOutcome.NotFound);
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			if (!reach.IsAll && (run.UserId != userId || !reach.Covers(run.ReachUnitIds))) return new(AgentOutcome.NotFound);
			if (run.SkillKeys.Contains(AgentSkills.TrainingKey) && !await mTraining.IsAdminAsync(userId, companyId, cancellationToken)) return new(AgentOutcome.NotFound);
			var result = JsonSerializer.Deserialize<AgentResultDto>(run.AnswerJson);
			if (result == null) return new(AgentOutcome.NotFound);
			result.Balance = toDto(await mLedger.GetBalanceAsync(companyId, cancellationToken));
			return new(AgentOutcome.Done, result);
		}

		public async Task<AgentResult<AgentResultDto>> AskAsync(int userId, int companyId, AgentAskDto request, CancellationToken cancellationToken)
		{
			var question = request.Question?.Trim() ?? "";
			if (question.Length == 0) return new(AgentOutcome.InvalidQuestion);
			if (question.Length > AiRequestLimits.Question) question = question[..AiRequestLimits.Question];
			var started = mClock.GetTimestamp();

			var all = await skillsAsync(companyId, await mTraining.IsAdminAsync(userId, companyId, cancellationToken), cancellationToken);
			IReadOnlyList<AgentSkill> skills;
			string label;
			if (request.TopicId is { } topicId)
			{
				if (!AgentSkills.HasData(topicId)) return new(AgentOutcome.NotAvailable);
				var skill = all.FirstOrDefault(s => s.TopicId == topicId && s.BuiltIn && s.Available);
				if (skill == null) return new(AgentOutcome.NotAvailable);
				skills = [skill];
				label = AgentSkills.DefaultQueries.FirstOrDefault(q => q.TopicId == topicId).Label ?? skill.Name;
			}
			else
			{
				skills = AgentSkills.Route(question, all);
				if (skills.Count == 0) return new(AgentOutcome.NotAvailable);
				label = question.Length > 60 ? question[..57] + "…" : question;
			}

			var run = await mLedger.ReserveAsync(companyId, userId, label, string.Join(',', skills.Select(s => s.Key)), cancellationToken);
			if (run == null)
				return new(AgentOutcome.Done, new AgentResultDto { Mode = "refused", Label = label, Credits = 0, Sources = [], Skills = refs(skills), Followups = AgentSkills.Followups(skills[0].TopicId).ToList(), Balance = toDto(await mLedger.GetBalanceAsync(companyId, cancellationToken)), CreationDate = unix(mClock.GetUtcNow().UtcDateTime) });

			try
			{
				return new(AgentOutcome.Done, await answerAsync(run, userId, companyId, question, label, skills, started, cancellationToken));
			}
			catch
			{
				// Data failed to load or the save failed: nothing is charged and nothing is recorded as an answer. (A cancelled request lands here too.)
				await mLedger.ReleaseAsync(run, CancellationToken.None);
				throw;
			}
		}

		private async Task<AgentResultDto> answerAsync(AiAgentRun run, int userId, int companyId, string question, string label, IReadOnlyList<AgentSkill> skills, long started, CancellationToken cancellationToken)
		{
			var topics = skills.Select(s => s.TopicId).Distinct().ToList();
			// Only the data of the asked topics is read. The Savings finder reads the ones that have amounts.
			var read = topics.Contains(AiAgentTopic.Savings) ? topics.Union(SavingsTopics).ToList() : topics;
			var needFleet = read.Contains(AiAgentTopic.Fleet);
			var needTeam = read.Contains(AiAgentTopic.Employees);
			var data = await mData.LoadAsync(companyId, userId, cancellationToken, needFleet, needTeam);
			data = await mTopicData.AddAsync(data, userId, companyId, read, cancellationToken);
			var byTopic = new Dictionary<short, AgentFacts>();
			foreach (var t in topics.Where(t => t != AiAgentTopic.Savings)) byTopic[t] = factsFor(t, data);
			if (topics.Contains(AiAgentTopic.Savings))
				foreach (var t in SavingsTopics) if (!byTopic.ContainsKey(t)) byTopic[t] = factsFor(t, data);
			var parts = topics.Select(t => t == AiAgentTopic.Savings ? AgentFactsCalculator.Savings(data, byTopic) : byTopic[t]).ToList();
			var facts = AgentFactsCalculator.Merge(parts);

			EntityMasker? masker = null;
			if (mOptions.MaskEntities.Agent)
			{
				// The typed question may name a vehicle or a colleague even when their data is not read.
				// A limited person's data has not every name: the typed question is masked with all of them.
				var whole = (await mAccess.ReachAsync(companyId, userId, cancellationToken)).IsAll;
				var names = needFleet && needTeam && whole ? default : await mData.NamesAsync(companyId, cancellationToken);
				masker = buildMasker(data,
					needFleet && whole ? data.Vehicles.Select(v => (v.DeviceId, v.Name)) : names.Vehicles,
					needTeam && whole ? data.Members.Select(m => (m.UserId, m.Name)) : names.Members);
			}
			var (system, user) = AgentPrompt.Build(question, skills, facts, byTopic, data, masker);
			var agent = mOptions.Agent;

			AgentModelAnswer? model = null;
			var errorCode = (string?)null;
			string? modelName = null, provider = null;
			int inTokens = 0, outTokens = 0, calls = 0;
			for (var attempt = 0; attempt < Math.Max(1, agent.ModelAttempts) && model == null; attempt++)
			{
				using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
				timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, agent.ModelTimeoutSeconds)));
				try
				{
					calls++;
					var reply = await mModel.CompleteAsync(new ChatRequest([ChatMessage.System(system), ChatMessage.User(user)], MaxOutputTokens: agent.MaxOutputTokens, JsonSchema: AgentPrompt.ReplySchema), timeout.Token);
					inTokens += reply.PromptTokens; outTokens += reply.CompletionTokens; modelName = reply.Model ?? modelName; provider = reply.Provider ?? provider;
					var parsed = AgentPrompt.Validate(AgentPrompt.ExtractJson(reply.Content));
					if (parsed == null) { errorCode = "bad_reply"; continue; }
					if (masker != null && unknownPlaceholders(masker, parsed)) { errorCode = "bad_placeholder"; continue; }
					if (AgentPrompt.UngroundedAmounts(parsed, user).Count > 0) { errorCode = "ungrounded"; continue; }
					model = masker == null ? parsed : restore(masker, parsed);
				}
				catch (ChatModelException e)
				{
					errorCode = e.IsNotConfigured ? "not_configured" : e.IsTimeout ? "timeout" : e.StatusCode is >= 400 and < 500 ? "refused" : "unreachable";
					if (e.IsNotConfigured || !e.IsTransient) break;
				}
				catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
				{
					errorCode = "timeout";
				}
			}

			var answered = model != null;
			var answer = answered
				? new AgentAnswerDto { Summary = model!.Summary, Kpis = kpis(facts), Findings = model.Findings.ToList(), Actions = model.Actions.Select(a => new AgentActionDto { Text = a.Text, Impact = a.Impact }).ToList(), Savings = savings(facts) }
				: new AgentAnswerDto { Summary = facts.Summary, Kpis = kpis(facts), Findings = facts.Findings.ToList(), Actions = facts.Actions.Select(a => new AgentActionDto { Text = a.Text, Impact = a.Impact }).ToList(), Savings = savings(facts) };
			if (!answered) answer.Summary += " (This is the basic analysis: the AI service did not answer, so no credits were used.)";

			var charged = answered ? mOptions.Agent.CreditsPerQuestion : 0;
			var requestId = await mRequestLog.WriteAsync(new AiRequestRecord(AiAssistant.Agent, companyId, userId, question,
				answered ? AiRequestOutcome.ModelAnswer : AiRequestOutcome.Fallback, answered ? null : errorCode, modelName, provider, AgentPrompt.Version,
				(short)calls, inTokens, outTokens, (int)mClock.GetElapsedTime(started).TotalMilliseconds, masker?.PlaceholderCount), CancellationToken.None);

			var result = new AgentResultDto
			{
				RunId = run.Id, Mode = answered ? "model" : "fallback", Label = label, Question = question, Credits = Math.Min(charged, run.Credits), Answer = answer,
				Skills = refs(skills), Sources = sources(topics, data), Followups = AgentSkills.Followups(skills[0].TopicId).ToList(), CreationDate = unix(run.CreationDate),
			};
			run.ReachUnitIds = (await mAccess.ReachAsync(companyId, userId, CancellationToken.None)).Stamp;
			await mLedger.CommitAsync(run, answered ? AiAgentMode.Model : AiAgentMode.Fallback, charged, JsonSerializer.Serialize(result), requestId, CancellationToken.None);
			result.Credits = answered ? run.Credits : 0;
			result.Balance = toDto(await mLedger.GetBalanceAsync(companyId, CancellationToken.None));
			return result;
		}

		private static AgentFacts factsFor(short topic, AgentData data)
		{
			try
			{
				return topic switch
				{
					AiAgentTopic.Fleet => AgentFactsCalculator.Fleet(data),
					AiAgentTopic.Employees => AgentFactsCalculator.Employees(data),
					AiAgentTopic.Inventory => AgentFactsCalculator.Inventory(data),
					AiAgentTopic.Jobs => AgentFactsCalculator.Jobs(data),
					AiAgentTopic.Cases => AgentFactsCalculator.Cases(data),
					AiAgentTopic.Training => AgentFactsCalculator.Training(data),
					_ => new AgentFacts("This skill has no data yet.", [], [], []),
				};
			}
			catch (Exception e)
			{
				return new AgentFacts("This skill could not run: " + e.GetType().Name, [], [], []);
			}
		}

		/// <summary>Vehicles, colleagues, case assignees and customer or supplier companies, by name: what the data block and the question may contain.</summary>
		private static EntityMasker buildMasker(AgentData data, IEnumerable<(int Id, string Name)> vehicles, IEnumerable<(int Id, string Name)> members)
		{
			static MaskEntity Person(string key, string name) => new()
			{
				Key = key, Kind = MaskKind.Person, Name = name,
				Partials = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => p.Length >= 3).ToList(),
			};
			var people = members.Where(m => m.Name != AgentDataService.UnnamedMember).Select(m => (Key: m.Id.ToString(), m.Name)).ToList();
			var known = people.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
			var assignees = (data.Cases ?? []).Select(c => c.Assignee).OfType<string>().Where(n => n != AgentDataService.UnnamedMember && known.Add(n));
			var companies = (data.Jobs?.Quotes.Select(q => q.Company) ?? []).Concat(data.Inventory?.Items.Select(i => i.Vendor) ?? [])
				.OfType<string>().Where(n => n != "a supplier").Distinct(StringComparer.OrdinalIgnoreCase);
			return new EntityMasker(
				vehicles.Select(v => new MaskEntity { Key = v.Id.ToString(), Kind = MaskKind.Vehicle, Name = v.Name })
					.Concat(people.Select(p => Person(p.Key, p.Name)))
					.Concat(assignees.Select(n => Person("case:" + n, n)))
					.Concat(companies.Select(n => new MaskEntity { Key = n, Kind = MaskKind.Company, Name = n })),
				EntityMaskerOptions.Recommended);
		}

		private static bool unknownPlaceholders(EntityMasker masker, AgentModelAnswer a) =>
			new[] { a.Summary }.Concat(a.Findings).Concat(a.Actions.SelectMany(x => new[] { x.Text, x.Impact })).Any(t => masker.UnknownPlaceholders(t).Count > 0);

		private static AgentModelAnswer restore(EntityMasker masker, AgentModelAnswer a) =>
			new(masker.Restore(a.Summary), a.Findings.Select(masker.Restore).ToList(), a.Actions.Select(x => new AgentAction(masker.Restore(x.Text), x.Impact == null ? null : masker.Restore(x.Impact))).ToList());

		private static List<AgentSourceDto> sources(IReadOnlyList<short> topics, AgentData d)
		{
			var list = new List<AgentSourceDto>();
			if (topics.Any(t => t is AiAgentTopic.Fleet or AiAgentTopic.Savings))
			{
				list.Add(new() { Label = "Vehicles", Count = d.Vehicles.Count });
				list.Add(new() { Label = "Vehicles with fuel readings", Count = d.Vehicles.Count(v => v.FuelLitres != null) });
			}
			if (topics.Any(t => t is AiAgentTopic.Employees or AiAgentTopic.Savings))
			{
				list.Add(new() { Label = "Team members", Count = d.Members.Count });
				list.Add(new() { Label = "Join requests", Count = d.PendingJoinRequests });
			}
			if (d.Inventory is { } stock) list.Add(new() { Label = "Stock items", Count = stock.Tracked });
			if (d.Jobs is { } jobs)
			{
				list.Add(new() { Label = "Jobs needing action", Count = jobs.Late.Count + jobs.ToInvoice.Count + jobs.Unscheduled.Count + jobs.Action.Count });
				list.Add(new() { Label = "Open quotes", Count = jobs.OpenQuotes });
			}
			if (d.Cases is { } cases) list.Add(new() { Label = "Open support cases", Count = cases.Count });
			if (d.Training is { } training) list.Add(new() { Label = "People in training", Count = training.People });
			return list;
		}

		private static List<AgentKpiDto> kpis(AgentFacts f) => f.Kpis.Select(k => new AgentKpiDto { Label = k.Label, Value = k.Value }).ToList();
		private static AgentSavingsDto? savings(AgentFacts f) => f.Savings == null ? null : new AgentSavingsDto { Monthly = f.Savings.Monthly, OneTime = f.Savings.OneTime, Label = f.Savings.Label };
		private static List<AgentSkillRefDto> refs(IReadOnlyList<AgentSkill> skills) => skills.Select(s => new AgentSkillRefDto { Key = s.Key, Name = s.Name }).ToList();
		private static long unix(DateTime utc) => new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeSeconds();

		private static AgentBalanceDto toDto(AgentBalance b) => new() { FreeCredits = b.Free, Used = b.Used, Left = b.Left, PerQuestion = b.PerQuestion, QuestionsLeft = b.QuestionsLeft, ResetsOn = unix(b.ResetsOnUtc) };

		private static AgentSkillDto toDto(AgentSkill s) => new()
		{
			Key = s.Key, Name = s.Name, Icon = s.Icon, TopicId = s.TopicId, Topic = TopicName(s.TopicId), Triggers = s.Triggers.ToList(), Sources = s.Sources.ToList(),
			SkillMd = s.SkillMd, BuiltIn = s.BuiltIn, Edited = s.Edited, Available = s.Available,
		};

		public static string TopicName(short id) => id switch
		{
			AiAgentTopic.Savings => "Savings finder", AiAgentTopic.Fleet => "Fleet & fuel", AiAgentTopic.Employees => "Employees", AiAgentTopic.Inventory => "Inventory",
			AiAgentTopic.Jobs => "Jobs & revenue", AiAgentTopic.Cases => "Support cases", AiAgentTopic.Training => "Training", _ => "Unknown",
		};

		private static readonly short[] SavingsTopics = [AiAgentTopic.Fleet, AiAgentTopic.Employees, AiAgentTopic.Inventory, AiAgentTopic.Jobs];

		private readonly IAgentTopicDataService mTopicData;
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;
		private readonly ITrainingAccess mTraining;
		private readonly IRepository mRepository;
		private readonly IChatModelClient mModel;
		private readonly IAgentLedgerService mLedger;
		private readonly IAgentDataService mData;
		private readonly IAiRequestLogService mRequestLog;
		private readonly AiOptions mOptions;
		private readonly TimeProvider mClock;
	}
}
