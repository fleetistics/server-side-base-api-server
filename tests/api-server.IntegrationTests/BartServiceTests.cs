using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using api_server.AiBart;
using api_server.AiCore;
using api_server.PortalAdminDocumentation;
using db_model.AiAssistance;
using db_model.Companies;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using static api_server.IntegrationTests.BartTestSupport;

namespace api_server.IntegrationTests;

/// <summary>Ask Bart against PostgreSQL: the chat log, ratings, corrections that become verified answers, and the staff views. The model is scripted.</summary>
[Collection(ApiCollection.Name)]
public sealed class BartServiceTests : IAsyncLifetime
{
	private readonly ApiFixture _fixture;

	public BartServiceTests(ApiFixture fixture) => _fixture = fixture;

	public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	private async Task<T> WithServiceAsync<T>(ScriptedModel model, IReadOnlyList<api_server.Controllers.Menu.Dto.MenuItemDto> menu, Func<IBartService, Task<T>> action)
	{
		using var scope = _fixture.Services.CreateScope();
		var repository = scope.ServiceProvider.GetRequiredService<IRepository>();
		var clock = TimeProvider.System;
		var service = new BartService(repository, new BartBrain(model), new FixedMenu(menu), new AiRequestLogService(repository, clock), clock, new NoGuidance());
		return await action(service);
	}

	private Task<T> WithServiceAsync<T>(ScriptedModel model, Func<IBartService, Task<T>> action) => WithServiceAsync(model, FullMenu(), action);

	/// <summary>No authored screen guidance: Ask Bart answers as it did before guidance existed, so these tests stay about the chat itself.</summary>
	private sealed class NoGuidance : IPortalAdminDocumentationService
	{
		public Task<IReadOnlyDictionary<string, BartPageGuidance>> GetBartGuidanceAsync(int callerCompanyId, IReadOnlyCollection<string> visibleRoutes, CancellationToken cancellationToken)
			=> Task.FromResult<IReadOnlyDictionary<string, BartPageGuidance>>(new Dictionary<string, BartPageGuidance>());

		public Task<PortalAdminDocumentationResult<List<PortalAdminPageDocDto>>> ListAsync(int callerCompanyId, CancellationToken cancellationToken) => throw new NotSupportedException();

		public Task<PortalAdminDocumentationResult<PortalAdminPageDocDto>> UpsertAsync(int callerCompanyId, int callerUserId, int applicationPageId, UpsertPortalAdminPageDocDto request, CancellationToken cancellationToken) => throw new NotSupportedException();
	}

	private Task<int> AddCompanyAsync(string name) => _fixture.QueryDbAsync(async db =>
	{
		var company = new Company { Name = name, StatusId = 1 };
		db.Set<Company>().Add(company);
		await db.SaveChangesAsync();
		return company.Id;
	});

	private Task<int> AddUserAsync(string name) => _fixture.QueryDbAsync(async db =>
	{
		var user = new User
		{
			CompanyId = CompanyConsts.PublicCompanyId, UserName = name.ToLowerInvariant().Replace(' ', '.'), Password = "x", DisplayName = name, FirstName = name,
			Email = name.ToLowerInvariant().Replace(' ', '.') + "@example.test", Phone = "8135550101", StatusId = UserStatus.Active,
		};
		db.Set<User>().Add(user);
		await db.SaveChangesAsync();
		return user.Id;
	});

	private static BartAskDto Q(string question, string? conversation = null) => new() { Question = question, ConversationId = conversation };

	[Fact]
	public async Task An_answer_writes_a_chat_entry_and_a_request_log_row_with_the_model_and_tokens()
	{
		var company = await AddCompanyAsync("Asking Co");
		var model = new ScriptedModel(Reply("Open Reports.", screen: "140", target: "Export"));

		var result = await WithServiceAsync(model, s => s.AskAsync(_fixture.TestUserId, company, Q("how do I get my fuel numbers out", "cv-1"), default));

		result.Outcome.ShouldBe(BartOutcome.Done);
		result.Value!.ConversationId.ShouldBe("cv-1");
		result.Value.Answer.Source.ShouldBe("ai");
		result.Value.Answer.ScreenPath.ShouldBe("Reports › All Reports");
		var entry = await _fixture.QueryDbAsync(db => db.Set<AiBartEntry>().AsNoTracking().SingleAsync(e => e.Id == result.Value.EntryId));
		(entry.CompanyId, entry.UserId, entry.KindId, entry.SourceId).ShouldBe((company, _fixture.TestUserId, AiBartEntryKind.Question, AiBartSource.Model));
		entry.Query.ShouldBe("how do I get my fuel numbers out");
		entry.ScreenPath.ShouldBe("Reports › All Reports");
		var call = await _fixture.QueryDbAsync(db => db.Set<AiRequest>().AsNoTracking().SingleAsync(r => r.Id == entry.AiRequestId));
		(call.AssistantId, call.OutcomeId, call.ModelCalls, call.InputTokens, call.OutputTokens, call.Model, call.PromptVersion)
			.ShouldBe((AiAssistant.Bart, AiRequestOutcome.ModelAnswer, (short)1, 1200, 90, "test-model", BartPrompt.Version));
		call.MaskCount.ShouldBeNull();
	}

	[Fact]
	public async Task A_model_failure_still_answers_from_the_built_in_topics_and_is_logged_as_a_fallback_with_the_reason()
	{
		var company = await AddCompanyAsync("Fallback Co");
		var model = new ScriptedModel(new ChatModelException("down", isTransient: true, isTimeout: true));

		var result = await WithServiceAsync(model, s => s.AskAsync(_fixture.TestUserId, company, Q("how do I invite a new user"), default));

		result.Value!.Answer.Source.ShouldBe("kb");
		result.Value.Answer.ScreenPath.ShouldBe("Admin › User Management");
		var call = await _fixture.QueryDbAsync(db => db.Set<AiRequest>().AsNoTracking().SingleAsync());
		(call.OutcomeId, call.ErrorCode).ShouldBe((AiRequestOutcome.Fallback, "timeout"));
	}

	[Fact]
	public async Task An_empty_question_is_refused_and_a_long_one_is_cut_to_the_column()
	{
		var company = await AddCompanyAsync("Edge Co");
		(await WithServiceAsync(new ScriptedModel(), s => s.AskAsync(_fixture.TestUserId, company, Q("   "), default))).Outcome.ShouldBe(BartOutcome.InvalidQuestion);

		var long_ = new string('a', 2400);
		var result = await WithServiceAsync(new ScriptedModel(Reply("ok", help: false)), s => s.AskAsync(_fixture.TestUserId, company, Q(long_), default));
		var entry = await _fixture.QueryDbAsync(db => db.Set<AiBartEntry>().AsNoTracking().SingleAsync(e => e.Id == result.Value!.EntryId));
		entry.Query.Length.ShouldBe(AiBartEntryLimits.Query);
	}

	[Fact]
	public async Task Rating_sets_clears_and_changes_and_only_the_owner_can_rate()
	{
		var company = await AddCompanyAsync("Rate Co");
		var stranger = await AddUserAsync("Sam Stranger");
		var entryId = (await WithServiceAsync(new ScriptedModel(Reply("ok", help: false)), s => s.AskAsync(_fixture.TestUserId, company, Q("a question"), default))).Value!.EntryId;

		(await WithServiceAsync(new ScriptedModel(), s => s.RateAsync(_fixture.TestUserId, entryId, "up", default))).Value!.Rating.ShouldBe("up");
		(await WithServiceAsync(new ScriptedModel(), s => s.RateAsync(_fixture.TestUserId, entryId, "up", default))).Value!.Rating.ShouldBeNull();
		(await WithServiceAsync(new ScriptedModel(), s => s.RateAsync(_fixture.TestUserId, entryId, "up", default))).Value!.Rating.ShouldBe("up");
		(await WithServiceAsync(new ScriptedModel(), s => s.RateAsync(_fixture.TestUserId, entryId, "down", default))).Value!.Rating.ShouldBe("down");
		(await WithServiceAsync(new ScriptedModel(), s => s.RateAsync(_fixture.TestUserId, entryId, "meh", default))).Outcome.ShouldBe(BartOutcome.InvalidRating);
		(await WithServiceAsync(new ScriptedModel(), s => s.RateAsync(stranger, entryId, "up", default))).Outcome.ShouldBe(BartOutcome.NotFound);
		(await WithServiceAsync(new ScriptedModel(), s => s.RateAsync(_fixture.TestUserId, entryId + 999, "up", default))).Outcome.ShouldBe(BartOutcome.NotFound);
	}

	[Fact]
	public async Task A_correction_becomes_a_verified_answer_for_a_similar_question_with_no_model_call()
	{
		var company = await AddCompanyAsync("Corr Co");
		var first = (await WithServiceAsync(new ScriptedModel(Reply("A weak answer.", help: false)), s => s.AskAsync(_fixture.TestUserId, company, Q("how do I export invoices to pdf"), default))).Value!;
		(await WithServiceAsync(new ScriptedModel(), s => s.SetCorrectionAsync(_fixture.TestUserId, first.EntryId, new BartCorrectionPutDto { Text = "  Use Reports › All Reports, then Export.  " }, default))).ShouldBe(BartOutcome.Done);

		var model = new ScriptedModel();
		var second = (await WithServiceAsync(model, s => s.AskAsync(_fixture.TestUserId, company, Q("export invoices pdf please"), default))).Value!;

		second.Answer.Source.ShouldBe("verified");
		second.Answer.Text.ShouldBe("Use Reports › All Reports, then Export.");
		model.Calls.ShouldBe(0);
		var call = await _fixture.QueryDbAsync(db => db.Set<AiRequest>().AsNoTracking().OrderByDescending(r => r.Id).FirstAsync());
		(call.OutcomeId, call.ModelCalls).ShouldBe((AiRequestOutcome.Verified, (short)0));
		var corrected = await _fixture.QueryDbAsync(db => db.Set<AiBartEntry>().AsNoTracking().SingleAsync(e => e.Id == first.EntryId));
		(corrected.CorrectionByUserId, corrected.CorrectionTrain, corrected.CorrectionCompanyId).ShouldBe((_fixture.TestUserId, true, null));
		corrected.CorrectionDate.ShouldNotBeNull();
	}

	[Fact]
	public async Task A_correction_for_one_company_a_switched_off_one_and_a_removed_one_are_not_used()
	{
		var mine = await AddCompanyAsync("My Co");
		var other = await AddCompanyAsync("Other Co");
		var entryId = (await WithServiceAsync(new ScriptedModel(Reply("x", help: false)), s => s.AskAsync(_fixture.TestUserId, mine, Q("how do I export invoices to pdf"), default))).Value!.EntryId;
		async Task<string> askAs(int company) =>
			(await WithServiceAsync(new ScriptedModel(Reply("model", help: false)), s => s.AskAsync(_fixture.TestUserId, company, Q("export invoices pdf"), default))).Value!.Answer.Source;

		await WithServiceAsync(new ScriptedModel(), s => s.SetCorrectionAsync(_fixture.TestUserId, entryId, new BartCorrectionPutDto { Text = "Only for My Co.", CompanyId = mine }, default));
		(await askAs(mine)).ShouldBe("verified");
		(await askAs(other)).ShouldBe("ai");

		await WithServiceAsync(new ScriptedModel(), s => s.SetCorrectionAsync(_fixture.TestUserId, entryId, new BartCorrectionPutDto { Text = "Off.", Train = false }, default));
		(await askAs(mine)).ShouldBe("ai");

		await WithServiceAsync(new ScriptedModel(), s => s.SetCorrectionAsync(_fixture.TestUserId, entryId, new BartCorrectionPutDto { Text = "Back on." }, default));
		(await askAs(other)).ShouldBe("verified");
		await WithServiceAsync(new ScriptedModel(), s => s.SetCorrectionAsync(_fixture.TestUserId, entryId, new BartCorrectionPutDto { Text = "" }, default));
		(await askAs(other)).ShouldBe("ai");
		var removed = await _fixture.QueryDbAsync(db => db.Set<AiBartEntry>().AsNoTracking().SingleAsync(e => e.Id == entryId));
		(removed.CorrectionText, removed.CorrectionByUserId, removed.CorrectionDate).ShouldBe((null, null, null));
	}

	[Fact]
	public async Task A_correction_about_a_screen_the_user_cannot_see_is_not_used_for_them()
	{
		var company = await AddCompanyAsync("Menu Co");
		var entryId = (await WithServiceAsync(new ScriptedModel(Reply("x", screen: "205", help: true)), s => s.AskAsync(_fixture.TestUserId, company, Q("how do I invite someone to the portal"), default))).Value!.EntryId;
		await WithServiceAsync(new ScriptedModel(), s => s.SetCorrectionAsync(_fixture.TestUserId, entryId, new BartCorrectionPutDto { Text = "Invite Users, top right." }, default));

		var withAdmin = (await WithServiceAsync(new ScriptedModel(), FullMenu(), s => s.AskAsync(_fixture.TestUserId, company, Q("how do I invite someone to the portal"), default))).Value!;
		withAdmin.Answer.Source.ShouldBe("verified");
		var withoutAdmin = (await WithServiceAsync(new ScriptedModel(Reply("model", help: false)), MenuWithoutAdmin(), s => s.AskAsync(_fixture.TestUserId, company, Q("how do I invite someone to the portal"), default))).Value!;
		withoutAdmin.Answer.Source.ShouldBe("ai");
	}

	[Fact]
	public async Task Staff_see_the_log_with_user_company_model_and_can_filter_search_and_page_it()
	{
		var company = await AddCompanyAsync("Zeta Transport");
		await WithServiceAsync(new ScriptedModel(Reply("one", help: false), Reply("two", help: false), Reply("three", help: false)), async s =>
		{
			await s.AskAsync(_fixture.TestUserId, company, Q("first question about 100% fuel_use", "cv-a"), default);
			var second = (await s.AskAsync(_fixture.TestUserId, company, Q("second question", "cv-a"), default)).Value!;
			await s.AskAsync(_fixture.TestUserId, company, Q("third question", "cv-b"), default);
			await s.RateAsync(_fixture.TestUserId, second.EntryId, "down", default);
			await s.LogActionAsync(_fixture.TestUserId, company, new BartActionDto { ConversationId = "cv-a", Label = "Request a Call Back", Detail = "stub" }, default);
			return 0;
		});

		var page = await WithServiceAsync(new ScriptedModel(), s => s.GetLogAsync(null, null, 0, 2, default));
		page.Total.ShouldBe(4);
		page.Rows.Count.ShouldBe(2);
		page.Rows[0].IsAction.ShouldBeTrue();
		page.Rows[0].CompanyName.ShouldBe("Zeta Transport");
		page.Rows[1].Query.ShouldBe("third question");
		page.Rows[1].Model.ShouldBe("test-model");
		(await WithServiceAsync(new ScriptedModel(), s => s.GetLogAsync(null, "down", 0, 20, default))).Rows.Select(r => r.Query).ShouldBe(["second question"]);
		(await WithServiceAsync(new ScriptedModel(), s => s.GetLogAsync("zeta", null, 0, 20, default))).Total.ShouldBe(4);
		(await WithServiceAsync(new ScriptedModel(), s => s.GetLogAsync("100% fuel_use", null, 0, 20, default))).Rows.Select(r => r.Query).ShouldBe(["first question about 100% fuel_use"]);
		(await WithServiceAsync(new ScriptedModel(), s => s.GetLogAsync("100%", null, 0, 20, default))).Total.ShouldBe(1);   // % is not a wildcard
		(await WithServiceAsync(new ScriptedModel(), s => s.GetLogAsync("nothing matches", null, 0, 20, default))).Total.ShouldBe(0);

		var conversation = await WithServiceAsync(new ScriptedModel(), s => s.GetConversationAsync("cv-a", default));
		conversation.Select(r => r.Query).ShouldBe(["first question about 100% fuel_use", "second question", "Request a Call Back"]);

		var stats = await WithServiceAsync(new ScriptedModel(), s => s.GetStatsAsync(default));
		(stats.Queries, stats.ThumbsUp, stats.ThumbsDown, stats.Corrections, stats.Actions).ShouldBe((3, 0, 1, 0, 1));
	}

	[Fact]
	public async Task The_training_list_holds_the_switched_on_corrections_with_who_wrote_them_and_stats_count_them()
	{
		var company = await AddCompanyAsync("Train Co");
		var a = (await WithServiceAsync(new ScriptedModel(Reply("x", help: false)), s => s.AskAsync(_fixture.TestUserId, company, Q("question one"), default))).Value!.EntryId;
		var b = (await WithServiceAsync(new ScriptedModel(Reply("y", help: false)), s => s.AskAsync(_fixture.TestUserId, company, Q("question two"), default))).Value!.EntryId;
		await WithServiceAsync(new ScriptedModel(), async s =>
		{
			await s.SetCorrectionAsync(_fixture.TestUserId, a, new BartCorrectionPutDto { Text = "Better one." }, default);
			await s.SetCorrectionAsync(_fixture.TestUserId, b, new BartCorrectionPutDto { Text = "Better two.", Train = false }, default);
			return 0;
		});

		var training = await WithServiceAsync(new ScriptedModel(), s => s.GetTrainingAsync(default));
		training.Select(r => (r.Id, r.CorrectionText)).ShouldBe([(a, "Better one.")]);
		training[0].CorrectionBy.ShouldNotBeNullOrEmpty();
		(await WithServiceAsync(new ScriptedModel(), s => s.GetStatsAsync(default))).Corrections.ShouldBe(1);
		(await WithServiceAsync(new ScriptedModel(), s => s.SetCorrectionAsync(_fixture.TestUserId, 999_999, new BartCorrectionPutDto { Text = "x" }, default))).ShouldBe(BartOutcome.NotFound);
	}

	// ---- HTTP ----

	[Fact]
	public async Task The_endpoints_need_a_token_and_the_staff_endpoints_need_staff()
	{
		var anonymous = _fixture.CreateClient();
		(await anonymous.PostAsJsonAsync("/api/bart/ask", new { Question = "hi" })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		(await anonymous.GetAsync("/api/bart/admin/stats")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

		var (client, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);   // a company administrator is not Fleetistics staff
		foreach (var url in new[] { "/api/bart/admin/log", "/api/bart/admin/stats", "/api/bart/admin/training", "/api/bart/admin/conversation/cv-1" })
		{
			var response = await client.GetAsync(url);
			response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, url);
			(await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().ShouldBe("StaffOnly");
		}
		(await client.PutAsJsonAsync("/api/bart/admin/log/1/correction", new { Text = "x" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task Asking_over_HTTP_answers_from_the_built_in_topics_when_no_model_is_configured_and_never_names_a_screen_the_user_cannot_see()
	{
		var (client, companyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);   // no menu rights in this company: the menu is empty

		var response = await client.PostAsJsonAsync("/api/bart/ask", new { Question = "how do I invite a new user", ConversationId = "cv-http" });
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		var body = await response.Content.ReadFromJsonAsync<JsonElement>();
		var answer = body.GetProperty("Answer");
		answer.GetProperty("Source").GetString().ShouldBe("kb");
		answer.GetProperty("Escalate").GetBoolean().ShouldBeTrue();
		answer.GetProperty("Text").GetString().ShouldNotContain("User Management");
		body.GetProperty("ConversationId").GetString().ShouldBe("cv-http");

		var entryId = body.GetProperty("EntryId").GetInt64();
		var rated = await client.PostAsJsonAsync($"/api/bart/log/{entryId}/rate", new { Value = "down" });
		(await rated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("Rating").GetString().ShouldBe("down");
		(await client.PostAsJsonAsync($"/api/bart/log/{entryId}/rate", new { Value = "sideways" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		(await client.PostAsJsonAsync("/api/bart/ask", new { Question = "  " })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		(await client.PostAsJsonAsync($"/api/bart/log/{entryId + 50}/rate", new { Value = "up" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
		(await client.PostAsJsonAsync("/api/bart/action", new { ConversationId = "cv-http", Label = "Click to Call Support" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

		var rows = await _fixture.QueryDbAsync(db => db.Set<AiBartEntry>().AsNoTracking().Where(e => e.CompanyId == companyId).OrderBy(e => e.Id).Select(e => new { e.KindId, e.RatingId }).ToListAsync());
		rows.Select(r => (r.KindId, r.RatingId)).ShouldBe([(AiBartEntryKind.Question, (short?)AiBartRating.Down), (AiBartEntryKind.Action, null)]);
	}
}
