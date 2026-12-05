using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using api_server.Auth;
using db_model.Companies;
using db_model.Missions;
using db_model.UserManagement;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>
/// CompanyId is required on users, sessions and missions: a login is in the public company until something moves it,
/// a draft mission belongs to the public company until it is started, and joining a company moves the user and closes
/// their sessions.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class RequiredCompanyIdTests : IAsyncLifetime
{
    private readonly ApiFixture _fixture;

    public RequiredCompanyIdTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Login_SessionAndAccessToken_CarryThePublicCompany()
    {
        var (_, login) = await LoginAsync();

        CompanyClaimOf(login.AccessToken).ShouldBe(CompanyConsts.PublicCompanyId.ToString());
        var session = await _fixture.QueryDbAsync(db => db.Set<UserSession>().AsNoTracking().SingleAsync(s => s.Id == login.SessionId));
        session.CompanyId.ShouldBe(CompanyConsts.PublicCompanyId);
    }

    [Fact]
    public async Task Mission_IsInThePublicCompanyUntilStarted_ThenInACompanyOfItsOwn()
    {
        var (client, login) = await LoginAsync();

        var created = await client.PostAsJsonAsync("/api/mission", new { Mission = new { Name = "Search party" } });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var missionId = await created.Content.ReadFromJsonAsync<int>();
        (await MissionAsync(missionId)).CompanyId.ShouldBe(CompanyConsts.PublicCompanyId);

        var started = await client.PostAsync($"/api/mission/{missionId}/start", null);
        started.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var mission = await MissionAsync(missionId);
        mission.CompanyId.ShouldNotBe(CompanyConsts.PublicCompanyId);
        var company = await _fixture.QueryDbAsync(db => db.Set<Company>().AsNoTracking().SingleAsync(c => c.Id == mission.CompanyId));
        company.KindId.ShouldBe(CompanyKind.SingleMissionHolder);

        var user = await _fixture.QueryDbAsync(db => db.Set<User>().AsNoTracking().SingleAsync(u => u.Id == _fixture.TestUserId));
        user.CompanyId.ShouldBe(mission.CompanyId);
        var session = await _fixture.QueryDbAsync(db => db.Set<UserSession>().AsNoTracking().SingleAsync(s => s.Id == login.SessionId));
        session.CompanyId.ShouldBe(mission.CompanyId);
    }

    [Fact]
    public async Task JoiningACompany_MovesTheUser_AndClosesEveryActiveSession()
    {
        const string code = "K7QM-4XPD";
        var companyId = await _fixture.QueryDbAsync(async db =>
        {
            var company = new Company { Name = "Joined Company", StatusId = CompanyStatus.Active };
            db.Set<Company>().Add(company);
            if (!await db.Set<PermissionRole>().AnyAsync(r => r.Name == "Read-Only" && r.CompanyId == null))
                db.Set<PermissionRole>().Add(new PermissionRole { Name = "Read-Only", CompanyId = null });
            await db.SaveChangesAsync();
            var now = DateTime.UtcNow;
            db.Set<UserJoinInvitation>().Add(new UserJoinInvitation
            {
                CompanyId = company.Id,
                CreatedByUserId = _fixture.TestUserId,
                JoinCode = code,
                TypeId = UserJoinInvitationType.Company,
                StatusId = UserJoinInvitationStatus.Active,
                DoesNotRequireAdminApproval = true,
                CreationDate = now,
                ExpirationDate = now.AddYears(1),
                LatestUpdate = now,
            });
            await db.SaveChangesAsync();
            return company.Id;
        });

        await LoginAsync(); // a second session, which has to be closed too
        var (client, _) = await LoginAsync();

        var response = await client.PostAsJsonAsync("/api/join/accept", new { Code = code, CompanyLink = true });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var user = await _fixture.QueryDbAsync(db => db.Set<User>().AsNoTracking().SingleAsync(u => u.Id == _fixture.TestUserId));
        user.CompanyId.ShouldBe(companyId);
        var sessions = await _fixture.QueryDbAsync(db => db.Set<UserSession>().AsNoTracking().Where(s => s.UserId == _fixture.TestUserId).ToListAsync());
        sessions.Count.ShouldBe(2);
        sessions.ShouldAllBe(s => s.StatusId == UserSessionStatus.ClosedByJoinedCompany);
    }

    private async Task<(HttpClient Client, ApiFixture.LoginResponse Login)> LoginAsync()
    {
        var client = _fixture.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { UserName = ApiFixture.TestUserName, Password = ApiFixture.TestPassword });
        response.EnsureSuccessStatusCode();
        var login = (await response.Content.ReadFromJsonAsync<ApiFixture.LoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return (client, login);
    }

    private Task<Mission> MissionAsync(int missionId) =>
        _fixture.QueryDbAsync(db => db.Set<Mission>().AsNoTracking().SingleAsync(m => m.Id == missionId));

    private static string? CompanyClaimOf(string jwt)
    {
        var payload = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        using var json = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
        return json.RootElement.TryGetProperty(TokenService.CompanyIdClaim, out var claim) ? claim.GetString() : null;
    }
}
