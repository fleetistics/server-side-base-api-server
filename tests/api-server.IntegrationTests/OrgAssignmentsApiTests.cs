using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using api_server.OrgStructure;
using db_model.Companies;
using db_model.OrgStructure;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>/api/org/assignments, /api/org/me and /api/org/members: scoping, every rule and error code, the main row, concurrency and the database backstop.</summary>
[Collection(ApiCollection.Name)]
public sealed class OrgAssignmentsApiTests : IAsyncLifetime
{
    private const string Url = "/api/org/assignments";
    private const short Corp = OrgUnitLevel.Corporate, Div = OrgUnitLevel.Division, Reg = OrgUnitLevel.Region, Br = OrgUnitLevel.Branch;
    private readonly ApiFixture _fixture;
    private int _seq;

    public OrgAssignmentsApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed record Assignment(int Id, int UserId, string UserDisplayName, string? UserEmail, int OrgUnitId, short OrgRoleId, bool IsAppliedBelow, bool IsMain, bool IsUserActive);
    private sealed record PathItem(int Id, string Name, short LevelId);

    private static Task<HttpResponseMessage> Post(HttpClient c, int userId, int unitId, short role, bool? below = null)
        => c.PostAsJsonAsync(Url, below == null ? (object)new { UserId = userId, OrgUnitId = unitId, OrgRoleId = role } : new { UserId = userId, OrgUnitId = unitId, OrgRoleId = role, IsAppliedBelow = below });
    private static Task<HttpResponseMessage> Delete(HttpClient c, int id) => c.DeleteAsync($"{Url}/{id}");
    private static Task<List<Assignment>> List(HttpClient c) => c.GetFromJsonAsync<List<Assignment>>(Url)!;
    private static Task<List<PathItem>> Me(HttpClient c) => c.GetFromJsonAsync<List<PathItem>>("/api/org/me")!;

    private static async Task<int> Assign(HttpClient c, int userId, int unitId, short role, bool? below = null)
    {
        var r = await Post(c, userId, unitId, role, below);
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<Assignment>())!.Id;
    }

    private static async Task<int> Unit(HttpClient c, string name, short level, int? parent, string? code = null)
    {
        var r = await c.PostAsJsonAsync("/api/org/units", new { Name = name, LevelId = level, ParentId = parent, Code = code });
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("Id").GetInt32();
    }

    private static async Task ShouldFail(HttpResponseMessage r, int status, string code, string? field = null)
    {
        var body = await r.Content.ReadFromJsonAsync<JsonElement>();
        ((int)r.StatusCode).ShouldBe(status, body.ToString());
        (body.TryGetProperty("code", out var c) ? c.GetString() : null).ShouldBe(code);
        if (field != null) body.GetProperty("errors").TryGetProperty(field, out _).ShouldBeTrue(body.ToString());
    }

    /// <summary>A user of the company; <paramref name="member"/> is the User2Company status (null = no membership row).</summary>
    private async Task<int> NewUser(int companyId, short? member = User2CompanyStatus.Active, short status = UserStatus.Active, string? name = null)
    {
        var n = Interlocked.Increment(ref _seq);
        return await _fixture.QueryDbAsync(async db =>
        {
            var u = new User { CompanyId = companyId, UserName = $"orgtest{n}@example.test", DisplayName = name ?? $"User {n:D2}", FirstName = "T", Email = $"orgtest{n}@example.test", StatusId = status };
            db.Set<User>().Add(u);
            await db.SaveChangesAsync();
            if (member != null)
            {
                var roleId = await db.Set<PermissionRole>().Select(r => r.Id).FirstAsync();
                db.Set<User2Company>().Add(new User2Company { CompanyId = companyId, UserId = u.Id, PermissionRoleId = roleId, StatusId = member.Value, JoinTypeId = 1, JoinedDate = DateTime.UtcNow });
                await db.SaveChangesAsync();
            }
            return u.Id;
        });
    }

    private sealed record Org(HttpClient Client, int Company, int Root, int Div, int Reg, int Br, int CallerId);

    /// <summary>A company with root, a division, a region under it and a branch under the region. The caller (the seeded user) is a member.</summary>
    private async Task<Org> Company()
    {
        var (client, company) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var root = await Unit(client, "Acme", Corp, null, "ACME");
        var div = await Unit(client, "East", Div, root);
        var reg = await Unit(client, "Tampa Bay", Reg, div);
        var br = await Unit(client, "Tampa", Br, reg);
        return new Org(client, company, root, div, reg, br, _fixture.TestUserId);
    }

    private async Task Sql(string sql) => await _fixture.QueryDbAsync(async db => await db.Database.ExecuteSqlRawAsync(sql));

    [Fact]
    public async Task WithoutToken_Returns401()
    {
        var client = _fixture.CreateClient();
        (await client.GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Post(client, 1, 1, 5)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Delete(client, 1)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetAsync("/api/org/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetAsync("/api/org/members")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ---- create ----

    [Fact]
    public async Task Create_StandardRoleAtAnyLevel_AndEachAdminRoleAtItsLevel_Is201()
    {
        var o = await Company();
        var u = await NewUser(o.Company);
        foreach (var unit in new[] { o.Root, o.Div, o.Reg, o.Br }) await Assign(o.Client, u, unit, OrgRole.Dispatcher);
        var r = await Post(o.Client, u, o.Br, OrgRole.Driver);
        r.StatusCode.ShouldBe(HttpStatusCode.Created);
        r.Headers.Location!.ToString().ShouldStartWith(Url + "/");
        await Assign(o.Client, u, o.Root, OrgRole.SystemAdmin);
        await Assign(o.Client, u, o.Div, OrgRole.DivisionAdmin);
        await Assign(o.Client, u, o.Reg, OrgRole.RegionAdmin);
        await Assign(o.Client, u, o.Br, OrgRole.BranchAdmin);
    }

    [Fact]
    public async Task Create_AdminRoleAtAWrongLevel_IsRoleLevelMismatch()
    {
        var o = await Company();
        var u = await NewUser(o.Company);
        await ShouldFail(await Post(o.Client, u, o.Div, OrgRole.SystemAdmin), 400, "RoleLevelMismatch", "OrgUnitId");
        await ShouldFail(await Post(o.Client, u, o.Root, OrgRole.DivisionAdmin), 400, "RoleLevelMismatch", "OrgUnitId");
        await ShouldFail(await Post(o.Client, u, o.Br, OrgRole.RegionAdmin), 400, "RoleLevelMismatch", "OrgUnitId");
        await ShouldFail(await Post(o.Client, u, o.Reg, OrgRole.BranchAdmin), 400, "RoleLevelMismatch", "OrgUnitId");
    }

    [Fact]
    public async Task Create_UnitRules_UnknownOtherCompanyAndInactive()
    {
        var o = await Company();
        var other = await Company();
        var u = await NewUser(o.Company);
        await ShouldFail(await Post(o.Client, u, 999999, OrgRole.Viewer), 404, "OrgUnitNotFound");
        await ShouldFail(await Post(o.Client, u, other.Br, OrgRole.Viewer), 404, "OrgUnitNotFound");
        (await o.Client.PatchAsync($"/api/org/units/{o.Br}", JsonContent.Create(new { IsActive = false }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldFail(await Post(o.Client, u, o.Br, OrgRole.Viewer), 400, "OrgUnitInactive", "OrgUnitId");
    }

    [Fact]
    public async Task Create_UserMustBeAnActiveMemberOfTheCallersCompany()
    {
        var o = await Company();
        var other = await Company();
        await ShouldFail(await Post(o.Client, await NewUser(o.Company, member: null), o.Div, OrgRole.Viewer), 400, "UserNotMember", "UserId");           // a contact: no membership row
        await ShouldFail(await Post(o.Client, await NewUser(other.Company), o.Div, OrgRole.Viewer), 400, "UserNotMember", "UserId");                      // member of another company
        await ShouldFail(await Post(o.Client, await NewUser(o.Company, User2CompanyStatus.Suspended), o.Div, OrgRole.Viewer), 400, "UserNotMember");
        await ShouldFail(await Post(o.Client, await NewUser(o.Company, User2CompanyStatus.Deleted), o.Div, OrgRole.Viewer), 400, "UserNotMember");
        await ShouldFail(await Post(o.Client, await NewUser(o.Company, User2CompanyStatus.Left), o.Div, OrgRole.Viewer), 400, "UserNotMember");
        await ShouldFail(await Post(o.Client, await NewUser(o.Company, status: UserStatus.Suspended), o.Div, OrgRole.Viewer), 400, "UserNotMember");   // member, but the user is not Active
        await ShouldFail(await Post(o.Client, 987654, o.Div, OrgRole.Viewer), 400, "UserNotMember");
        await Assign(o.Client, await NewUser(o.Company, User2CompanyStatus.WithOtherCompany), o.Div, OrgRole.Viewer);                                     // still a member
    }

    [Fact]
    public async Task Create_DuplicateIs409_OtherRoleOrUnitIsFine_AndBadInputIsValidationFailed()
    {
        var o = await Company();
        var u = await NewUser(o.Company);
        await Assign(o.Client, u, o.Div, OrgRole.Dispatcher);
        await ShouldFail(await Post(o.Client, u, o.Div, OrgRole.Dispatcher), 409, "AssignmentExists");
        await Assign(o.Client, u, o.Div, OrgRole.Driver);
        await Assign(o.Client, u, o.Reg, OrgRole.Dispatcher);
        await ShouldFail(await Post(o.Client, u, o.Div, 0), 400, "ValidationFailed");
        await ShouldFail(await Post(o.Client, u, o.Div, 11), 400, "ValidationFailed");
        await ShouldFail(await Post(o.Client, 0, o.Div, OrgRole.Viewer), 400, "ValidationFailed");
    }

    [Fact]
    public async Task Create_IsAppliedBelow_DefaultsToTrue_AndIsFalseOnABranch()
    {
        var o = await Company();
        var u = await NewUser(o.Company);
        await Assign(o.Client, u, o.Div, OrgRole.Dispatcher);                 // not sent
        await Assign(o.Client, u, o.Reg, OrgRole.Dispatcher, below: false);
        await Assign(o.Client, u, o.Br, OrgRole.Dispatcher, below: true);     // a branch has nothing below
        var rows = (await List(o.Client)).ToDictionary(r => r.OrgUnitId);
        rows[o.Div].IsAppliedBelow.ShouldBeTrue();
        rows[o.Reg].IsAppliedBelow.ShouldBeFalse();
        rows[o.Br].IsAppliedBelow.ShouldBeFalse();
    }

    // ---- main row ----

    [Fact]
    public async Task MainRow_FirstRowIsMain_RemovingItPromotesTheOldestRemaining()
    {
        var o = await Company();
        var u = await NewUser(o.Company);
        var a = await Assign(o.Client, u, o.Div, OrgRole.Dispatcher);
        var b = await Assign(o.Client, u, o.Reg, OrgRole.Dispatcher);
        var c = await Assign(o.Client, u, o.Br, OrgRole.Dispatcher);
        var d = await Assign(o.Client, u, o.Root, OrgRole.Viewer);
        (await List(o.Client)).Where(r => r.IsMain).Select(r => r.Id).ShouldBe([a]);
        // c and d share the oldest time (tie broken by id), b is newer.
        await Sql($"UPDATE org_user2org_unit SET \"CreationDate\" = now() - interval '3 days' WHERE \"Id\" IN ({c}, {d})");
        await Sql($"UPDATE org_user2org_unit SET \"CreationDate\" = now() - interval '1 day' WHERE \"Id\" = {b}");
        (await Delete(o.Client, b)).StatusCode.ShouldBe(HttpStatusCode.NoContent);       // not main: nothing changes
        (await List(o.Client)).Where(r => r.IsMain).Select(r => r.Id).ShouldBe([a]);
        (await Delete(o.Client, a)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await List(o.Client)).Where(r => r.IsMain).Select(r => r.Id).ShouldBe([Math.Min(c, d)]);
        await Sql("DELETE FROM org_user2org_unit");   // leaves none; a new row is main again
        (await Me(o.Client)).ShouldBeEmpty();
        var e = await Assign(o.Client, u, o.Div, OrgRole.Viewer);
        (await List(o.Client)).Single(r => r.Id == e).IsMain.ShouldBeTrue();
    }

    [Fact]
    public async Task MainRow_RemovingTheOnlyRowLeavesNoMainRow_AndMainsAreIndependentPerUser()
    {
        var o = await Company();
        var u1 = await NewUser(o.Company);
        var u2 = await NewUser(o.Company);
        var a = await Assign(o.Client, u1, o.Div, OrgRole.Viewer);
        var b = await Assign(o.Client, u2, o.Div, OrgRole.Viewer);
        (await List(o.Client)).All(r => r.IsMain).ShouldBeTrue();
        (await Delete(o.Client, a)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await List(o.Client)).Single().Id.ShouldBe(b);
    }

    [Fact]
    public async Task MainRow_IsPerCompany_ForAUserInTwoCompanies()
    {
        var o1 = await Company();
        var o2 = await Company();
        var u = await NewUser(o1.Company);
        await _fixture.QueryDbAsync(async db =>
        {
            var role = await db.Set<PermissionRole>().Select(r => r.Id).FirstAsync();
            db.Set<User2Company>().Add(new User2Company { CompanyId = o2.Company, UserId = u, PermissionRoleId = role, StatusId = User2CompanyStatus.Active, JoinTypeId = 1, JoinedDate = DateTime.UtcNow });
            await db.SaveChangesAsync();
            return 0;
        });
        await Assign(o1.Client, u, o1.Div, OrgRole.Viewer);
        await Assign(o2.Client, u, o2.Div, OrgRole.Viewer);
        (await List(o1.Client)).Single().IsMain.ShouldBeTrue();
        (await List(o2.Client)).Single().IsMain.ShouldBeTrue();
    }

    // ---- delete ----

    [Fact]
    public async Task Delete_NotFoundForUnknownAndOtherCompanysRow_NeverListed()
    {
        var o = await Company();
        var other = await Company();
        var theirs = await Assign(other.Client, await NewUser(other.Company), other.Div, OrgRole.Viewer);
        await ShouldFail(await Delete(o.Client, theirs), 404, "AssignmentNotFound");
        await ShouldFail(await Delete(o.Client, 999999), 404, "AssignmentNotFound");
        (await List(o.Client)).ShouldBeEmpty();
        (await List(other.Client)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Delete_LastSystemAdminIsRefused_ButNotTheFirstOfTwo_OrAnotherRole()
    {
        var o = await Company();
        var u1 = await NewUser(o.Company);
        var u2 = await NewUser(o.Company, User2CompanyStatus.Suspended);   // a "Not active" System Admin still counts
        var a1 = await Assign(o.Client, u1, o.Root, OrgRole.SystemAdmin);
        await ShouldFail(await Delete(o.Client, a1), 409, "LastSystemAdmin");
        var admin2 = await Assign(o.Client, await NewUser(o.Company), o.Root, OrgRole.Viewer);
        (await Delete(o.Client, admin2)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await Sql($"INSERT INTO org_user2org_unit (\"CompanyId\",\"UserId\",\"OrgUnitId\",\"OrgRoleId\",\"IsAppliedBelow\",\"IsMain\",\"CreationDate\") VALUES ({o.Company},{u2},{o.Root},1,true,true,now())");
        var rows = await List(o.Client);
        var a2 = rows.Single(r => r.UserId == u2);
        a2.IsUserActive.ShouldBeFalse();
        (await Delete(o.Client, a2.Id)).StatusCode.ShouldBe(HttpStatusCode.NoContent);   // the stale row is removable while another one remains
        await ShouldFail(await Delete(o.Client, a1), 409, "LastSystemAdmin");
    }

    // ---- list and members ----

    [Fact]
    public async Task List_OneRequestWithNamesAndMembership_KeepsRowsOfUsersWhoAreNoLongerMembers()
    {
        var o = await Company();
        var named = await NewUser(o.Company, name: "Zed Zebra");
        var other = await NewUser(o.Company, User2CompanyStatus.WithOtherCompany);
        await Assign(o.Client, named, o.Div, OrgRole.Dispatcher);
        await Assign(o.Client, other, o.Div, OrgRole.Dispatcher);
        await Sql($"UPDATE user2company SET \"StatusId\" = {User2CompanyStatus.Suspended} WHERE \"UserId\" = {named} AND \"CompanyId\" = {o.Company}");
        var rows = await List(o.Client);
        var z = rows.Single(r => r.UserId == named);
        z.UserDisplayName.ShouldBe("Zed Zebra");
        z.UserEmail.ShouldNotBeNull();
        z.IsUserActive.ShouldBeFalse();
        rows.Single(r => r.UserId == other).IsUserActive.ShouldBeTrue();
        await Sql($"DELETE FROM user2company WHERE \"UserId\" = {other}");
        (await List(o.Client)).Single(r => r.UserId == other).IsUserActive.ShouldBeFalse();
    }

    [Fact]
    public async Task Members_AreTheActiveMembers_SameRuleAsTheCreate_WithOnlyNameAndEmail()
    {
        var o = await Company();
        var a = await NewUser(o.Company, name: "Bea");
        var b = await NewUser(o.Company, User2CompanyStatus.WithOtherCompany, name: "Al");
        await NewUser(o.Company, User2CompanyStatus.Suspended);
        await NewUser(o.Company, member: null);
        await NewUser(o.Company, status: UserStatus.Suspended);
        var json = await o.Client.GetFromJsonAsync<JsonElement>("/api/org/members");
        var ids = json.EnumerateArray().Select(e => e.GetProperty("UserId").GetInt32()).ToList();
        ids.ShouldContain(a);
        ids.ShouldContain(b);
        ids.ShouldContain(o.CallerId);
        ids.Count.ShouldBe(3);
        foreach (var e in json.EnumerateArray()) e.EnumerateObject().Select(p => p.Name).Order().ShouldBe(["DisplayName", "Email", "UserId"]);
        json.EnumerateArray().Select(e => e.GetProperty("DisplayName").GetString()).ShouldBe(["Al", "Bea", "Test User"]);
    }

    // ---- /api/org/me ----

    [Fact]
    public async Task Me_IsEmptyWithoutAMainRow_AndTheRootFirstPathWithOne()
    {
        var o = await Company();
        (await Me(o.Client)).ShouldBeEmpty();
        var a = await Assign(o.Client, o.CallerId, o.Br, OrgRole.Dispatcher);
        var b = await Assign(o.Client, o.CallerId, o.Root, OrgRole.SystemAdmin);
        (await Me(o.Client)).Select(p => p.Name).ShouldBe(["Acme", "East", "Tampa Bay", "Tampa"]);
        (await Me(o.Client)).Select(p => p.LevelId).ShouldBe([Corp, Div, Reg, Br]);
        (await Delete(o.Client, a)).StatusCode.ShouldBe(HttpStatusCode.NoContent);     // the main row goes: the other becomes main
        (await Me(o.Client)).Select(p => p.Name).ShouldBe(["Acme"]);
        await Sql("UPDATE org_user2org_unit SET \"IsAppliedBelow\" = false");           // any row change is irrelevant here
        await Sql("DELETE FROM org_user2org_unit WHERE \"IsMain\"");
        (await Me(o.Client)).ShouldBeEmpty();
        b.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Me_FollowsRenamesAndMoves_AndNeverShowsAnotherCompanysRow()
    {
        var o = await Company();
        var other = await Company();
        await Assign(o.Client, o.CallerId, o.Br, OrgRole.Dispatcher);
        (await o.Client.PatchAsync($"/api/org/units/{o.Reg}", JsonContent.Create(new { Name = "Gulf" }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Me(o.Client)).Select(p => p.Name).ShouldBe(["Acme", "East", "Gulf", "Tampa"]);
        var div2 = await Unit(o.Client, "West", Div, o.Root);
        (await o.Client.PatchAsync($"/api/org/units/{o.Reg}", JsonContent.Create(new { ParentId = div2 }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Me(o.Client)).Select(p => p.Name).ShouldBe(["Acme", "West", "Gulf", "Tampa"]);
        (await Me(other.Client)).ShouldBeEmpty();
    }

    // ---- step 5 interplay ----

    [Fact]
    public async Task UnitDelete_WithAssignments_IsHasMembers_AfterChildren_AndWorksOnceTheyAreRemoved()
    {
        var o = await Company();
        var u = await NewUser(o.Company);
        var row = await Assign(o.Client, u, o.Br, OrgRole.Viewer);
        await ShouldFail(await o.Client.DeleteAsync($"/api/org/units/{o.Br}"), 409, "HasMembers");
        var a2 = await Assign(o.Client, u, o.Reg, OrgRole.Viewer);                       // a region with a child and a row: children first
        await ShouldFail(await o.Client.DeleteAsync($"/api/org/units/{o.Reg}"), 409, "HasChildren");
        (await Delete(o.Client, row)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await o.Client.DeleteAsync($"/api/org/units/{o.Br}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ShouldFail(await o.Client.DeleteAsync($"/api/org/units/{o.Reg}"), 409, "HasMembers");
        (await Delete(o.Client, a2)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await o.Client.DeleteAsync($"/api/org/units/{o.Reg}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Relevel_IsRefusedWhileTheUnitHoldsAnAdminRole_ButNotForStandardRoles()
    {
        var o = await Company();
        var u = await NewUser(o.Company);
        var x = await Unit(o.Client, "X", Reg, o.Root);
        var admin = await Assign(o.Client, u, x, OrgRole.RegionAdmin);
        await ShouldFail(await o.Client.PatchAsync($"/api/org/units/{x}", JsonContent.Create(new { LevelId = Div })), 409, "HasAdminAssignments", "LevelId");
        (await o.Client.PatchAsync($"/api/org/units/{x}", JsonContent.Create(new { LevelId = Reg, Name = "Same level" }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Delete(o.Client, admin)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await Assign(o.Client, u, x, OrgRole.Dispatcher);                       // a standard role does not block it
        (await o.Client.PatchAsync($"/api/org/units/{x}", JsonContent.Create(new { LevelId = Div }))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Deactivating_AUnitWithRows_KeepsTheRows_AndRefusesNewOnes()
    {
        var o = await Company();
        var u = await NewUser(o.Company);
        await Assign(o.Client, u, o.Br, OrgRole.Viewer);
        (await o.Client.PatchAsync($"/api/org/units/{o.Br}", JsonContent.Create(new { IsActive = false }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await List(o.Client)).Count.ShouldBe(1);
        await ShouldFail(await Post(o.Client, u, o.Br, OrgRole.Driver), 400, "OrgUnitInactive");
    }

    // ---- concurrency ----

    private async Task AssertMainInvariant()
    {
        var bad = await _fixture.QueryDbAsync(async db => await db.Database.SqlQueryRaw<int>(
            "SELECT count(*)::int AS \"Value\" FROM (SELECT 1 FROM org_user2org_unit GROUP BY \"CompanyId\", \"UserId\" HAVING count(*) FILTER (WHERE \"IsMain\") <> 1) x").SingleAsync());
        bad.ShouldBe(0, "every user with rows has exactly one main row");
    }

    [Fact]
    public async Task Concurrency_ParallelCreatesForOneUser_LeaveExactlyOneMainRow()
    {
        var o = await Company();
        var u = await NewUser(o.Company);
        var units = new List<int>();
        for (var i = 0; i < 8; i++) units.Add(await Unit(o.Client, "Div " + i, Div, o.Root));
        var res = await Task.WhenAll(units.Select(x => Post(o.Client, u, x, OrgRole.Dispatcher)));
        res.All(r => r.StatusCode == HttpStatusCode.Created).ShouldBeTrue();
        (await List(o.Client)).Count(r => r.IsMain).ShouldBe(1);
        await AssertMainInvariant();
    }

    [Fact]
    public async Task Concurrency_ParallelIdenticalCreates_OneWins()
    {
        var o = await Company();
        var u = await NewUser(o.Company);
        var res = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Post(o.Client, u, o.Div, OrgRole.Dispatcher)));
        res.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        foreach (var r in res.Where(r => r.StatusCode != HttpStatusCode.Created)) await ShouldFail(r, 409, "AssignmentExists");
        await AssertMainInvariant();
    }

    [Fact]
    public async Task Concurrency_RemoveMainWhileCreating_NeverLeavesTwoOrZeroMainRows()
    {
        var o = await Company();
        for (var round = 0; round < 6; round++)
        {
            await Sql("DELETE FROM org_user2org_unit");
            var u = await NewUser(o.Company);
            var first = await Assign(o.Client, u, o.Div, OrgRole.Dispatcher);
            await Assign(o.Client, u, o.Reg, OrgRole.Dispatcher);
            var del = Delete(o.Client, first);
            var add = Post(o.Client, u, o.Br, OrgRole.Dispatcher);
            var done = await Task.WhenAll(del, add);
            done[0].StatusCode.ShouldBe(HttpStatusCode.NoContent);
            done[1].StatusCode.ShouldBe(HttpStatusCode.Created);
            (await List(o.Client)).Count(r => r.UserId == u && r.IsMain).ShouldBe(1);
            await AssertMainInvariant();
        }
    }

    [Fact]
    public async Task Concurrency_ParallelRemovalOfTwoSystemAdmins_OneSucceeds()
    {
        var o = await Company();
        for (var round = 0; round < 4; round++)
        {
            await Sql("DELETE FROM org_user2org_unit");
            var a = await Assign(o.Client, await NewUser(o.Company), o.Root, OrgRole.SystemAdmin);
            var b = await Assign(o.Client, await NewUser(o.Company), o.Root, OrgRole.SystemAdmin);
            var res = await Task.WhenAll(Delete(o.Client, a), Delete(o.Client, b));
            res.Count(r => r.StatusCode == HttpStatusCode.NoContent).ShouldBe(1);
            await ShouldFail(res.Single(r => r.StatusCode != HttpStatusCode.NoContent), 409, "LastSystemAdmin");
            (await List(o.Client)).Count.ShouldBe(1);
        }
    }

    [Fact]
    public async Task Concurrency_DeleteUnitWhileCreatingARowOnIt_EitherWay_IsConsistent()
    {
        var o = await Company();
        for (var round = 0; round < 6; round++)
        {
            var u = await NewUser(o.Company);
            var unit = await Unit(o.Client, "Tmp " + round, Br, o.Root);
            var del = o.Client.DeleteAsync($"/api/org/units/{unit}");
            var add = Post(o.Client, u, unit, OrgRole.Viewer);
            var res = await Task.WhenAll(del, add);
            if (res[0].StatusCode == HttpStatusCode.NoContent) await ShouldFail(res[1], 404, "OrgUnitNotFound");
            else
            {
                res[1].StatusCode.ShouldBe(HttpStatusCode.Created);
                await ShouldFail(res[0], 409, "HasMembers");
            }
        }
    }

    // ---- the database backstop (writes that bypass the service) ----

    private async Task<PostgresException> SqlFails(string sql)
    {
        try { await Sql(sql); }
        catch (Exception ex)
        {
            for (Exception? e = ex; e != null; e = e.InnerException) if (e is PostgresException pg) return pg;
            throw;
        }
        throw new InvalidOperationException("The statement was accepted: " + sql);
    }

    [Fact]
    public async Task Database_RefusesWhatTheIndexesAndFksForbid()
    {
        var o = await Company();
        var u = await NewUser(o.Company);
        await Assign(o.Client, u, o.Div, OrgRole.Dispatcher);
        string Insert(int user, int unit, int role, bool main) =>
            $"INSERT INTO org_user2org_unit (\"CompanyId\",\"UserId\",\"OrgUnitId\",\"OrgRoleId\",\"IsAppliedBelow\",\"IsMain\",\"CreationDate\") VALUES ({o.Company},{user},{unit},{role},false,{(main ? "true" : "false")},now())";
        (await SqlFails(Insert(u, o.Reg, 5, true))).ConstraintName.ShouldBe("UX_org_user2org_unit_main");               // a second main row
        (await SqlFails(Insert(u, o.Div, 5, false))).ConstraintName.ShouldBe("UX_org_user2org_unit_assignment");       // a duplicate
        (await SqlFails(Insert(u, o.Reg, 99, false))).SqlState.ShouldBe("23503");                                       // unknown role
        (await SqlFails(Insert(987654, o.Reg, 5, false))).SqlState.ShouldBe("23503");                                   // unknown user
        (await SqlFails($"DELETE FROM org_unit WHERE \"Id\" = {o.Div}")).SqlState.ShouldBe("23503");                    // a unit with a row (also has a child, so use a leaf next)
        var leaf = await Unit(o.Client, "Leaf", Br, o.Root);
        await Assign(o.Client, u, leaf, OrgRole.Viewer);
        (await SqlFails($"DELETE FROM org_unit WHERE \"Id\" = {leaf}")).ConstraintName.ShouldBe("FK_org_user2org_unit_org_unit_OrgUnitId");
    }
}
