using api_server.AiCore;
using db_model.AiAssistance;
using db_model.Companies;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>
/// AiCore against the PostgreSQL container: the shared request log (ai_request, its refs and FKs) and the two role checks of the AI features
/// (staff = member of Ai:StaffCompanyId; AI administrator = the SYSTEM role named Ai:AdminRoleName in the company).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AiCoreDbTests : IAsyncLifetime
{
	private readonly ApiFixture _fixture;

	public AiCoreDbTests(ApiFixture fixture) => _fixture = fixture;

	public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());

	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	[Fact]
	public async Task The_log_writes_one_row_with_the_original_question_and_cuts_texts_to_their_columns()
	{
		var companyId = await AddCompanyAsync("Log Co");
		long id;
		using (var scope = _fixture.Services.CreateScope())
		{
			var log = scope.ServiceProvider.GetRequiredService<IAiRequestLogService>();
			id = await log.WriteAsync(new AiRequestRecord(AiAssistant.Agent, companyId, _fixture.TestUserId, "Which vehicles idle the most? " + new string('x', 3000),
				AiRequestOutcome.Fallback, ErrorCode: "timeout", Model: "gemini-x", PromptVersion: "ai-agent/1", ModelCalls: 1, InputTokens: 1500, OutputTokens: 0,
				ElapsedMs: 15_020, MaskCount: 4), CancellationToken.None);
		}

		var row = await _fixture.QueryDbAsync(db => db.Set<AiRequest>().AsNoTracking().SingleAsync(r => r.Id == id));
		row.AssistantId.ShouldBe(AiAssistant.Agent);
		row.CompanyId.ShouldBe(companyId);
		row.UserId.ShouldBe(_fixture.TestUserId);
		row.Question.Length.ShouldBe(AiRequestLimits.Question);
		row.Question.ShouldStartWith("Which vehicles idle the most?");
		row.OutcomeId.ShouldBe(AiRequestOutcome.Fallback);
		row.ErrorCode.ShouldBe("timeout");
		row.MaskCount.ShouldBe(4);
		row.CreationDate.ShouldBeGreaterThan(DateTime.UtcNow.AddMinutes(-5));
		row.LatestUpdate.ShouldNotBe(default);
	}

	[Fact]
	public void The_shared_ai_services_resolve_from_the_host_as_Program_registers_them()
	{
		using var scope = _fixture.Services.CreateScope();
		scope.ServiceProvider.GetRequiredService<IChatModelClient>().ShouldBeOfType<OpenAiCompatibleChatClient>();
		scope.ServiceProvider.GetRequiredService<IAiAccessService>().ShouldNotBeNull();
		scope.ServiceProvider.GetRequiredService<AiModelSettings>().ResolveProvider().ShouldBe(AiModelProvider.Generic);   // the test host is set to "generic" with no endpoint, so no test calls a real model
		scope.ServiceProvider.GetRequiredService<IOptions<AiOptions>>().Value.MaskEntities.Agent.ShouldBeTrue();
	}

	[Fact]
	public async Task The_ref_rows_are_seeded()
	{
		var assistants = await _fixture.QueryDbAsync(db => db.Set<AiAssistant>().Select(a => a.Id).OrderBy(x => x).ToListAsync());
		assistants.ShouldBe([AiAssistant.Bart, AiAssistant.Agent]);
		var outcomes = await _fixture.QueryDbAsync(db => db.Set<AiRequestOutcome>().CountAsync());
		outcomes.ShouldBe(5);
	}

	[Fact]
	public async Task Staff_are_the_members_of_the_configured_staff_company_and_nobody_when_it_is_not_set()
	{
		var staffCompany = await AddCompanyAsync("Staff Co");
		var customer = await AddCompanyAsync("Customer Co");
		var role = await AddRoleAsync("Member");
		var staffUser = await AddMemberAsync(staffCompany, role, "Sam Staff");
		var switchedStaff = await AddMemberAsync(staffCompany, role, "Sue Switched", User2CompanyStatus.WithOtherCompany);
		var suspendedStaff = await AddMemberAsync(staffCompany, role, "Sid Suspended", User2CompanyStatus.Suspended);
		var customerUser = await AddMemberAsync(customer, role, "Cal Customer");

		var configured = new AiOptions { StaffCompanyId = staffCompany };
		(await accessAsync(configured, a => a.IsStaffAsync(staffUser, CancellationToken.None))).ShouldBeTrue();
		(await accessAsync(configured, a => a.IsStaffAsync(switchedStaff, CancellationToken.None))).ShouldBeTrue();
		(await accessAsync(configured, a => a.IsStaffAsync(suspendedStaff, CancellationToken.None))).ShouldBeFalse();
		(await accessAsync(configured, a => a.IsStaffAsync(customerUser, CancellationToken.None))).ShouldBeFalse();
		(await accessAsync(new AiOptions(), a => a.IsStaffAsync(staffUser, CancellationToken.None))).ShouldBeFalse();
	}

	[Fact]
	public async Task The_ai_administrator_has_the_system_role_of_that_name_in_the_company_and_a_company_role_of_the_same_name_does_not_count()
	{
		var company = await AddCompanyAsync("Fleet Co");
		var other = await AddCompanyAsync("Other Co");
		var admin = await AddRoleAsync("Administrator");
		var lookalike = await AddRoleAsync("administrator", companyId: company);
		var dispatcher = await AddRoleAsync("Dispatcher");
		var boss = await AddMemberAsync(company, admin, "Bea Boss");
		var fake = await AddMemberAsync(company, lookalike, "Fay Fake");
		var worker = await AddMemberAsync(company, dispatcher, "Wes Worker");
		var suspended = await AddMemberAsync(company, admin, "Sol Suspended", User2CompanyStatus.Suspended);
		var options = new AiOptions();

		(await accessAsync(options, a => a.IsAdministratorAsync(boss, company, CancellationToken.None))).ShouldBeTrue();
		(await accessAsync(options, a => a.IsAdministratorAsync(boss, other, CancellationToken.None))).ShouldBeFalse();   // not a member there
		(await accessAsync(options, a => a.IsAdministratorAsync(fake, company, CancellationToken.None))).ShouldBeFalse();
		(await accessAsync(options, a => a.IsAdministratorAsync(worker, company, CancellationToken.None))).ShouldBeFalse();
		(await accessAsync(options, a => a.IsAdministratorAsync(suspended, company, CancellationToken.None))).ShouldBeFalse();
		(await accessAsync(new AiOptions { AdminRoleName = "Dispatcher" }, a => a.IsAdministratorAsync(worker, company, CancellationToken.None))).ShouldBeTrue();
	}

	private async Task<bool> accessAsync(AiOptions options, Func<IAiAccessService, Task<bool>> check)
	{
		using var scope = _fixture.Services.CreateScope();
		var service = new AiAccessService(scope.ServiceProvider.GetRequiredService<IRepository>(), Options.Create(options));
		return await check(service);
	}

	private Task<int> AddCompanyAsync(string name) => _fixture.QueryDbAsync(async db =>
	{
		var company = new Company { Name = name, StatusId = 1 };
		db.Set<Company>().Add(company);
		await db.SaveChangesAsync();
		return company.Id;
	});

	private Task<int> AddRoleAsync(string name, int? companyId = null) => _fixture.QueryDbAsync(async db =>
	{
		var role = new PermissionRole { Name = name, CompanyId = companyId };
		db.Set<PermissionRole>().Add(role);
		await db.SaveChangesAsync();
		return role.Id;
	});

	private Task<int> AddMemberAsync(int companyId, int roleId, string displayName, short status = User2CompanyStatus.Active) => _fixture.QueryDbAsync(async db =>
	{
		var user = new User
		{
			CompanyId = CompanyConsts.PublicCompanyId,
			UserName = displayName.ToLowerInvariant().Replace(' ', '.'),
			Password = "x",
			DisplayName = displayName,
			FirstName = displayName,
			Email = displayName.ToLowerInvariant().Replace(' ', '.') + "@example.test",
			Phone = "8135550101",
			StatusId = UserStatus.Active,
		};
		db.Set<User>().Add(user);
		await db.SaveChangesAsync();
		db.Set<User2Company>().Add(new User2Company { CompanyId = companyId, UserId = user.Id, PermissionRoleId = roleId, StatusId = status, JoinTypeId = 1, JoinedDate = DateTime.UtcNow });
		await db.SaveChangesAsync();
		return user.Id;
	});
}
