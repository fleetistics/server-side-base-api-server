using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using api_server.AiAgent;
using api_server.AiCore;
using api_server.Controllers.Fleet.Services;
using db_model.AiAssistance;
using db_model.Companies;
using db_model.Gps;
using db_model.Map;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using static api_server.IntegrationTests.BartTestSupport;

namespace api_server.IntegrationTests;

/// <summary>The AI Agent against PostgreSQL: credits (hold, charge, refuse, month), the model path and its free fallback, skills, settings, the data it reads. The model is scripted.</summary>
[Collection(ApiCollection.Name)]
public sealed class AgentServiceTests : IAsyncLifetime
{
	private readonly ApiFixture _fixture;

	public AgentServiceTests(ApiFixture fixture) => _fixture = fixture;

	public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	private const string Reply = """{"summary":"Nothing to report yet.","findings":["There are no vehicles."],"actions":[{"text":"Connect a vehicle.","impact":"Measured fuel"}]}""";

	private async Task<T> WithServiceAsync<T>(IChatModelClient model, Func<IAgentService, IAgentLedgerService, IRepository, Task<T>> action, int freeCredits = 1000, bool mask = true)
	{
		using var scope = _fixture.Services.CreateScope();
		var repository = scope.ServiceProvider.GetRequiredService<IRepository>();
		var clock = TimeProvider.System;
		var options = Options.Create(new AiOptions { MaskEntities = new AiMaskingOptions { Agent = mask }, Agent = new AiAgentOptions { FreeCreditsPerMonth = freeCredits } });
		var ledger = new AgentLedgerService(repository, options, clock);
		var data = new AgentDataService(repository, new FuelEconomyService(repository, Options.Create(new FuelEconomyOptions())), options, clock);
		var service = new AgentService(repository, model, ledger, data, new AiRequestLogService(repository, clock), options, clock, new NoTopics(), new NoTraining());
		return await action(service, ledger, repository);
	}

	private sealed class NoTopics : IAgentTopicDataService
	{
		public Task<AgentData> AddAsync(AgentData data, int userId, int companyId, IReadOnlyCollection<short> topics, CancellationToken cancellationToken) => Task.FromResult(data);
	}

	private sealed class NoTraining : api_server.Training.ITrainingAccess
	{
		public Task<api_server.Training.TrainingCaller> GetCallerAsync(int userId, int companyId, CancellationToken cancellationToken) => throw new NotSupportedException();
		public Task<bool> IsAdminAsync(int userId, int companyId, CancellationToken cancellationToken) => Task.FromResult(false);
	}

	private Task<int> AddCompanyAsync(string name = "Agent Co") => _fixture.QueryDbAsync(async db =>
	{
		var company = new Company { Name = name, StatusId = 1 };
		db.Set<Company>().Add(company);
		await db.SaveChangesAsync();
		return company.Id;
	});

	private static AgentAskDto Q(string question) => new() { Question = question };
	private static AgentAskDto Fleet() => new() { Question = "Fleet", TopicId = AiAgentTopic.Fleet };

	// ---- the model path and the free fallback ----

	[Fact]
	public async Task A_model_answer_is_charged_and_logged_and_the_balance_drops()
	{
		var company = await AddCompanyAsync();
		var model = new ScriptedModel(Reply);

		var result = await WithServiceAsync(model, (s, _, _) => s.AskAsync(_fixture.TestUserId, company, Fleet(), default));

		result.Outcome.ShouldBe(AgentOutcome.Done);
		var dto = result.Value!;
		dto.Mode.ShouldBe("model");
		dto.Credits.ShouldBe(50);
		dto.Balance!.Left.ShouldBe(950);
		dto.Answer!.Summary.ShouldBe("Nothing to report yet.");
		dto.Answer.Kpis.Select(k => k.Label).ShouldBe(["Vehicles", "Idling now", "Need attention", "Idle fuel / mo"]);
		dto.Skills.Single().Key.ShouldBe("fleet-savings");
		var log = await _fixture.QueryDbAsync(db => db.Set<AiRequest>().SingleAsync());
		log.AssistantId.ShouldBe(AiAssistant.Agent);
		log.OutcomeId.ShouldBe(AiRequestOutcome.ModelAnswer);
		log.PromptVersion.ShouldBe(AgentPrompt.Version);
		log.InputTokens.ShouldBe(1200);
		var run = await _fixture.QueryDbAsync(db => db.Set<AiAgentRun>().SingleAsync());
		(run.StatusId, run.ModeId, run.Credits, run.AiRequestId).ShouldBe((AiAgentRunStatus.Done, (short?)AiAgentMode.Model, 50, (long?)log.Id));
	}

	[Fact]
	public async Task When_the_model_is_not_configured_the_facts_answer_for_free()
	{
		var company = await AddCompanyAsync();
		var model = new ScriptedModel(new ChatModelException("no key", isNotConfigured: true));

		var dto = (await WithServiceAsync(model, (s, _, _) => s.AskAsync(_fixture.TestUserId, company, Fleet(), default))).Value!;

		dto.Mode.ShouldBe("fallback");
		dto.Credits.ShouldBe(0);
		dto.Balance!.Left.ShouldBe(1000);
		dto.Answer!.Summary.ShouldContain("basic analysis");
		dto.Answer.Findings.ShouldContain("There are no active vehicles on this account.");
		var log = await _fixture.QueryDbAsync(db => db.Set<AiRequest>().SingleAsync());
		(log.OutcomeId, log.ErrorCode).ShouldBe((AiRequestOutcome.Fallback, "not_configured"));
		model.Calls.ShouldBe(1); // not configured: no retry
	}

	[Fact]
	public async Task A_bad_reply_is_retried_once_and_then_the_facts_answer_for_free()
	{
		var company = await AddCompanyAsync();
		var model = new ScriptedModel("I cannot do that.", "still not json");

		var dto = (await WithServiceAsync(model, (s, _, _) => s.AskAsync(_fixture.TestUserId, company, Fleet(), default))).Value!;

		(dto.Mode, dto.Credits, dto.Balance!.Left).ShouldBe(("fallback", 0, 1000));
		model.Calls.ShouldBe(2);
		(await _fixture.QueryDbAsync(db => db.Set<AiRequest>().SingleAsync())).ErrorCode.ShouldBe("bad_reply");
	}

	[Fact]
	public async Task An_invented_dollar_amount_is_a_bad_reply()
	{
		var company = await AddCompanyAsync();
		var invented = Reply.Replace("Nothing to report yet.", "You will save $12,345 a month.");
		var model = new ScriptedModel(invented, Reply);

		var dto = (await WithServiceAsync(model, (s, _, _) => s.AskAsync(_fixture.TestUserId, company, Fleet(), default))).Value!;

		dto.Mode.ShouldBe("model"); // the second reply is fine
		model.Calls.ShouldBe(2);
		(await _fixture.QueryDbAsync(db => db.Set<AiRequest>().SingleAsync())).ModelCalls.ShouldBe((short)2);
	}

	[Fact]
	public async Task A_typed_question_is_routed_and_the_question_reaches_the_model_inside_its_block()
	{
		var company = await AddCompanyAsync();
		var model = new ScriptedModel(Reply);

		var dto = (await WithServiceAsync(model, (s, _, _) => s.AskAsync(_fixture.TestUserId, company, Q("Which vehicles idle the most?"), default))).Value!;

		dto.Skills.Select(s => s.Key).ShouldBe(["fleet-savings"]);
		var user = model.LastRequest!.Messages.Last().Content!;
		user.ShouldContain("<question>Which vehicles idle the most?</question>");
		user.ShouldContain("fleet-savings");
	}

	[Fact]
	public async Task A_blank_question_and_a_topic_without_data_are_refused_before_any_credit_is_held()
	{
		var company = await AddCompanyAsync();
		var model = new ScriptedModel();

		(await WithServiceAsync(model, (s, _, _) => s.AskAsync(_fixture.TestUserId, company, Q("   "), default))).Outcome.ShouldBe(AgentOutcome.InvalidQuestion);
		(await WithServiceAsync(model, (s, _, _) => s.AskAsync(_fixture.TestUserId, company, new AgentAskDto { Question = "Training", TopicId = AiAgentTopic.Training }, default))).Outcome.ShouldBe(AgentOutcome.NotAvailable);

		model.Calls.ShouldBe(0);
		(await _fixture.QueryDbAsync(db => db.Set<AiAgentRun>().CountAsync())).ShouldBe(0);
	}

	// ---- credits ----

	[Fact]
	public async Task When_the_credits_are_used_up_the_question_is_refused_and_the_model_is_not_called()
	{
		var company = await AddCompanyAsync();
		var model = new ScriptedModel(Reply);

		var results = new List<AgentResultDto>();
		for (var i = 0; i < 2; i++) // 50 credits a month and 50 a question: the second is refused
			results.Add((await WithServiceAsync(model, (s, _, _) => s.AskAsync(_fixture.TestUserId, company, Fleet(), default), freeCredits: 50)).Value!);

		results[0].Mode.ShouldBe("model");
		results[1].Mode.ShouldBe("refused");
		results[1].Answer.ShouldBeNull();
		results[1].Balance!.Left.ShouldBe(0);
		model.Calls.ShouldBe(1);
		(await _fixture.QueryDbAsync(db => db.Set<AiAgentRun>().Where(r => r.StatusId == AiAgentRunStatus.Done).CountAsync())).ShouldBe(1);
	}

	[Fact]
	public async Task A_hold_blocks_credits_until_it_is_released_and_a_stale_hold_is_ignored()
	{
		var company = await AddCompanyAsync();
		await WithServiceAsync(new ScriptedModel(), async (_, ledger, _) =>
		{
			var first = await ledger.ReserveAsync(company, _fixture.TestUserId, "a", "fleet-savings", default);
			first.ShouldNotBeNull();
			(await ledger.GetBalanceAsync(company, default)).Left.ShouldBe(0);                       // 50 of 50 held
			(await ledger.ReserveAsync(company, _fixture.TestUserId, "b", "fleet-savings", default)).ShouldBeNull(); // nothing left for a parallel question
			await ledger.ReleaseAsync(first!, default);
			(await ledger.GetBalanceAsync(company, default)).Left.ShouldBe(50);
			(await ledger.ReserveAsync(company, _fixture.TestUserId, "c", "fleet-savings", default)).ShouldNotBeNull();
			return 0;
		}, freeCredits: 50);

		// A hold older than Ai:Agent:HoldMinutes (the request died) stops counting.
		await _fixture.QueryDbAsync(async db =>
		{
			foreach (var run in await db.Set<AiAgentRun>().Where(r => r.StatusId == AiAgentRunStatus.Held).ToListAsync()) run.CreationDate = DateTime.UtcNow.AddMinutes(-30);
			await db.SaveChangesAsync();
			return 0;
		});
		(await WithServiceAsync(new ScriptedModel(), (_, ledger, _) => ledger.GetBalanceAsync(company, default), freeCredits: 50)).Left.ShouldBe(50);
	}

	[Fact]
	public async Task Free_credits_are_per_month_and_per_company()
	{
		var company = await AddCompanyAsync("A");
		var other = await AddCompanyAsync("B");
		await _fixture.QueryDbAsync(async db =>
		{
			var lastMonth = DateTime.UtcNow.AddMonths(-1);
			db.Set<AiAgentRun>().Add(new AiAgentRun { CompanyId = company, UserId = _fixture.TestUserId, CreationDate = lastMonth, StatusId = AiAgentRunStatus.Done, ModeId = AiAgentMode.Model, Credits = 500, Label = "old", SkillKeys = "fleet-savings" });
			db.Set<AiAgentRun>().Add(new AiAgentRun { CompanyId = other, UserId = _fixture.TestUserId, CreationDate = DateTime.UtcNow, StatusId = AiAgentRunStatus.Done, ModeId = AiAgentMode.Model, Credits = 200, Label = "now", SkillKeys = "fleet-savings" });
			await db.SaveChangesAsync();
			return 0;
		});

		var model = new ScriptedModel();
		(await WithServiceAsync(model, (_, l, _) => l.GetBalanceAsync(company, default))).Left.ShouldBe(1000); // last month's questions do not count
		(await WithServiceAsync(model, (_, l, _) => l.GetBalanceAsync(other, default))).Left.ShouldBe(800);
	}

	[Fact]
	public async Task A_caller_that_goes_away_releases_the_hold_and_charges_nothing()
	{
		var company = await AddCompanyAsync();
		using var gone = new CancellationTokenSource();
		var model = new CancellingModel(gone);   // the caller goes away while the model is running

		await Should.ThrowAsync<OperationCanceledException>(() => WithServiceAsync(model, (s, _, _) => s.AskAsync(_fixture.TestUserId, company, Fleet(), gone.Token), freeCredits: 100));

		var run = await _fixture.QueryDbAsync(db => db.Set<AiAgentRun>().SingleAsync());
		(run.StatusId, run.Credits).ShouldBe((AiAgentRunStatus.Released, 0));
		(await WithServiceAsync(new ScriptedModel(), (_, l, _) => l.GetBalanceAsync(company, default), freeCredits: 100)).Left.ShouldBe(100);
		(await _fixture.QueryDbAsync(db => db.Set<AiRequest>().CountAsync())).ShouldBe(0); // no answer, no log row
	}

	private sealed class CancellingModel : IChatModelClient
	{
		private readonly CancellationTokenSource _source;
		public CancellingModel(CancellationTokenSource source) => _source = source;
		public Task<ChatReply> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
		{
			_source.Cancel();
			cancellationToken.ThrowIfCancellationRequested();
			throw new InvalidOperationException("unreachable");
		}
	}

	// ---- recent questions ----

	[Fact]
	public async Task A_finished_question_can_be_opened_again_by_its_company_only()
	{
		var company = await AddCompanyAsync("Mine");
		var other = await AddCompanyAsync("Theirs");
		var dto = (await WithServiceAsync(new ScriptedModel(Reply), (s, _, _) => s.AskAsync(_fixture.TestUserId, company, Fleet(), default))).Value!;

		var again = await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.GetRunAsync(_fixture.TestUserId, company, dto.RunId!.Value, default));
		var stranger = await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.GetRunAsync(_fixture.TestUserId, other, dto.RunId!.Value, default));

		again.Value!.Answer!.Summary.ShouldBe("Nothing to report yet.");
		stranger.Outcome.ShouldBe(AgentOutcome.NotFound);
		var state = await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.GetStateAsync(_fixture.TestUserId, company, true, default));
		state.Recent.Single().Label.ShouldBe("Fleet");
		state.QuestionsThisMonth.ShouldBe(1);
	}

	// ---- skills and settings ----

	[Fact]
	public async Task An_edited_skill_is_what_the_model_is_told_and_reset_brings_the_original_back()
	{
		var company = await AddCompanyAsync();
		var edit = new AgentSkillPutDto { Triggers = "fuel, gas", SkillMd = "# fleet\nAnswer in one sentence." };

		await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.SaveSkillAsync(_fixture.TestUserId, company, "fleet-savings", edit, default));
		var model = new ScriptedModel(Reply);
		await WithServiceAsync(model, (s, _, _) => s.AskAsync(_fixture.TestUserId, company, Fleet(), default));
		model.LastRequest!.Messages.Last().Content!.ShouldContain("Answer in one sentence.");

		var state = await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.GetStateAsync(_fixture.TestUserId, company, true, default));
		var skill = state.Skills.Single(x => x.Key == "fleet-savings");
		skill.Edited.ShouldBeTrue();
		skill.Triggers.ShouldBe(["fuel", "gas"]);

		(await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.DeleteSkillAsync(company, "fleet-savings", default))).ShouldBe(AgentOutcome.Done);
		state = await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.GetStateAsync(_fixture.TestUserId, company, true, default));
		state.Skills.Single(x => x.Key == "fleet-savings").Edited.ShouldBeFalse();
		state.Skills.Single(x => x.Key == "fleet-savings").SkillMd.ShouldContain("Add up the fuel used");
	}

	[Fact]
	public async Task Skills_are_per_company()
	{
		var company = await AddCompanyAsync("A");
		var other = await AddCompanyAsync("B");
		await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.SaveSkillAsync(_fixture.TestUserId, company, "fleet-savings", new AgentSkillPutDto { Triggers = "x", SkillMd = "mine" }, default));

		var state = await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.GetStateAsync(_fixture.TestUserId, other, true, default));

		state.Skills.Single(x => x.Key == "fleet-savings").Edited.ShouldBeFalse();
	}

	[Fact]
	public async Task A_custom_skill_uses_a_topic_that_has_data_and_a_skill_without_data_cannot_be_edited_or_made()
	{
		var company = await AddCompanyAsync();
		var created = (await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.CreateSkillAsync(company, new AgentSkillPutDto { Name = "Idle coach", Triggers = "coach, Idle", SkillMd = "Coach the top idlers.", TopicId = AiAgentTopic.Fleet }, default))).Value!;

		created.Key.ShouldStartWith("custom-");
		(created.BuiltIn, created.Available).ShouldBe((false, true));
		created.Triggers.ShouldBe(["coach", "idle"]);
		(await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.CreateSkillAsync(company, new AgentSkillPutDto { Name = "x", SkillMd = "x", TopicId = AiAgentTopic.Training }, default))).Outcome.ShouldBe(AgentOutcome.InvalidSkill);
		(await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.SaveSkillAsync(_fixture.TestUserId, company, "training-coach", new AgentSkillPutDto { SkillMd = "x" }, default))).Outcome.ShouldBe(AgentOutcome.NotAvailable);
		(await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.SaveSkillAsync(_fixture.TestUserId, company, "fleet-savings", new AgentSkillPutDto { SkillMd = new string('x', AgentSkills.MaxSkillMdLength + 1) }, default))).Outcome.ShouldBe(AgentOutcome.InvalidSkill);
		(await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.DeleteSkillAsync(company, created.Key, default))).ShouldBe(AgentOutcome.Done);
		(await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.DeleteSkillAsync(company, created.Key, default))).ShouldBe(AgentOutcome.NotFound);
	}

	[Fact]
	public async Task The_fuel_price_is_a_company_setting_with_a_default_and_limits()
	{
		var company = await AddCompanyAsync();
		decimal price(IAgentService s) => s.GetStateAsync(_fixture.TestUserId, company, true, default).Result.FuelPricePerGallon;

		(await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.GetStateAsync(_fixture.TestUserId, company, true, default))).FuelPricePerGallon.ShouldBe(3.75m);
		(await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.SaveSettingsAsync(company, new AgentSettingsPutDto { FuelPricePerGallon = 4.2m }, default))).ShouldBe(AgentOutcome.Done);
		(await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.GetStateAsync(_fixture.TestUserId, company, true, default))).FuelPricePerGallon.ShouldBe(4.2m);
		foreach (var bad in new[] { 0m, -1m, 100m }) (await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.SaveSettingsAsync(company, new AgentSettingsPutDto { FuelPricePerGallon = bad }, default))).ShouldBe(AgentOutcome.InvalidSetting);
		(await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.SaveSettingsAsync(company, new AgentSettingsPutDto { FuelPricePerGallon = null }, default))).ShouldBe(AgentOutcome.Done);
		(await WithServiceAsync(new ScriptedModel(), (s, _, _) => s.GetStateAsync(_fixture.TestUserId, company, true, default))).FuelPricePerGallon.ShouldBe(3.75m);
		(await _fixture.QueryDbAsync(db => db.Set<AiCompanySetting>().CountAsync())).ShouldBe(1); // one row per company, updated in place
	}

	// ---- the data ----

	[Fact]
	public async Task The_data_loader_measures_idle_fuel_from_the_readings_and_reads_only_the_asking_company()
	{
		var company = await AddCompanyAsync("Fleet Co");
		var other = await AddCompanyAsync("Other Co");
		var now = DateTime.UtcNow;
		var hour = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Utc);
		await _fixture.QueryDbAsync(async db =>
		{
			var mine = new GpsDevice { SerialNumber = "S1", Name = "Atlas Truck 7", CompanyId = company, ProviderId = GpsDeviceProvider.Geotab, StatusId = GpsDeviceStatus.Active };
			var theirs = new GpsDevice { SerialNumber = "S2", Name = "Their Van", CompanyId = other, ProviderId = GpsDeviceProvider.Geotab, StatusId = GpsDeviceStatus.Active };
			var inactive = new GpsDevice { SerialNumber = "S3", Name = "Retired", CompanyId = company, ProviderId = GpsDeviceProvider.Geotab, StatusId = GpsDeviceStatus.Inactive };
			db.Set<GpsDevice>().AddRange(mine, theirs, inactive);
			await db.SaveChangesAsync();
			db.Set<GpsDeviceHourlyTotal>().Add(new GpsDeviceHourlyTotal { GpsDeviceId = mine.Id, HourUtc = hour.AddDays(-20), Odometer = 1_000_000, FuelTotal = 1000, FuelIdleTotal = 100 });
			db.Set<GpsDeviceHourlyTotal>().Add(new GpsDeviceHourlyTotal { GpsDeviceId = mine.Id, HourUtc = hour.AddDays(-5), Odometer = 1_500_000, FuelTotal = 1400, FuelIdleTotal = 160 });
			var invitation = new UserJoinInvitation { CompanyId = company, CreatedByUserId = _fixture.TestUserId, JoinCode = "AGENT1", JoinQrCodeImageName = "none", TypeId = UserJoinInvitationType.Company, StatusId = UserJoinInvitationStatus.Active, DoesNotRequireAdminApproval = true, CreationDate = now, ExpirationDate = now.AddYears(1), LatestUpdate = now };
			db.Set<UserJoinInvitation>().Add(invitation);
			await db.SaveChangesAsync();
			db.Set<UserJoinRequest>().Add(new UserJoinRequest { CompanyId = company, UserJoinInvitationId = invitation.Id, UserId = _fixture.TestUserId, StatusId = UserJoinRequestStatus.RequestedByUser, CreationDate = now, HandledByCompanyUserId = _fixture.TestUserId });
			await db.SaveChangesAsync();
			return 0;
		});

		var data = await WithServiceAsync(new ScriptedModel(), (_, _, repo) =>
		{
			var clock = TimeProvider.System;
			var options = Options.Create(new AiOptions());
			return new AgentDataService(repo, new FuelEconomyService(repo, Options.Create(new FuelEconomyOptions())), options, clock).LoadAsync(company, default);
		});

		var vehicle = data.Vehicles.ShouldHaveSingleItem();
		vehicle.Name.ShouldBe("Atlas Truck 7");
		vehicle.FuelLitres.ShouldBe(400);
		vehicle.IdleFuelLitres.ShouldBe(60);
		vehicle.DistanceKm.ShouldBe(500);
		data.FuelPricePerGallon.ShouldBe(3.75m);
		data.PendingJoinRequests.ShouldBe(1);
		data.Members.ShouldBeEmpty(); // no membership rows were made for this company
	}

	// ---- HTTP ----

	[Fact]
	public async Task The_endpoints_need_a_token_and_only_the_administrator_edits_skills_and_settings()
	{
		var anonymous = _fixture.CreateClient();
		(await anonymous.GetAsync("/api/ai-agent/state")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		(await anonymous.PostAsJsonAsync("/api/ai-agent/ask", new { Question = "hi" })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

		var (member, _) = await CompanyTestClients.CreateAsync(_fixture, "Technician");
		var state = await member.GetFromJsonAsync<JsonElement>("/api/ai-agent/state");
		state.GetProperty("CanAdminister").GetBoolean().ShouldBeFalse();
		state.GetProperty("Skills").GetArrayLength().ShouldBe(7);
		state.GetProperty("Skills").EnumerateArray().Count(s => s.GetProperty("Available").GetBoolean()).ShouldBe(3);
		foreach (var response in new[]
		{
			await member.PutAsJsonAsync("/api/ai-agent/skills/fleet-savings", new { Triggers = "x", SkillMd = "x" }),
			await member.PostAsJsonAsync("/api/ai-agent/skills", new { Name = "x", SkillMd = "x" }),
			await member.DeleteAsync("/api/ai-agent/skills/fleet-savings"),
			await member.PutAsJsonAsync("/api/ai-agent/settings", new { FuelPricePerGallon = 4 }),
		})
		{
			response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
			(await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().ShouldBe("AdministratorOnly");
		}
		(await member.PostAsJsonAsync("/api/ai-agent/ask", new { Question = "Which vehicles idle the most?" })).StatusCode.ShouldBe(HttpStatusCode.OK); // any member asks; no model here: the free fallback
	}

	[Fact]
	public async Task The_administrator_edits_settings_over_HTTP_and_a_bad_price_is_a_field_error()
	{
		var (admin, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);

		(await admin.PutAsJsonAsync("/api/ai-agent/settings", new { FuelPricePerGallon = 4.5 })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
		(await admin.GetFromJsonAsync<JsonElement>("/api/ai-agent/state")).GetProperty("FuelPricePerGallon").GetDecimal().ShouldBe(4.5m);
		var bad = await admin.PutAsJsonAsync("/api/ai-agent/settings", new { FuelPricePerGallon = 500 });
		bad.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		(await bad.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().ShouldBe("InvalidSetting");
		(await admin.PostAsJsonAsync("/api/ai-agent/ask", new { Question = "" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		(await admin.PostAsJsonAsync("/api/ai-agent/ask", new { Question = "Training", TopicId = (int)AiAgentTopic.Training })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
	}
}
