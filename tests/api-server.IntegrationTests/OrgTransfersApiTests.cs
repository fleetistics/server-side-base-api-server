using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using api_server.CompanySettings;
using api_server.OrgAssets;
using db_model.Assets;
using db_model.Companies;
using db_model.OrgStructure;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>/api/org/transfers (+ /return): scoping, every rule and error code, the user and asset effects, the loan fields on the asset list, HasTransfers, the database backstop and concurrency.</summary>
[Collection(ApiCollection.Name)]
public sealed class OrgTransfersApiTests : IAsyncLifetime
{
    private const string Url = "/api/org/transfers";
    private const short Corp = OrgUnitLevel.Corporate, Div = OrgUnitLevel.Division, Reg = OrgUnitLevel.Region, Br = OrgUnitLevel.Branch;
    private const short Transfer = OrgTransferKind.Transfer, Loan = OrgTransferKind.Loan;
    private readonly ApiFixture _fixture;
    private int _seq;

    public OrgTransfersApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed record Tr(int Id, short KindId, int? AssetId, string? AssetCode, int? UserId, string? UserDisplayName, int? FromOrgUnitId, string? FromOrgUnitName,
        int ToOrgUnitId, string ToOrgUnitName, string? Until, string? Reason, double CreationDate, int CreatedByUserId, string CreatedByName,
        double? ReturnedDate, int? ReturnedByUserId, string? ReturnedByName, bool IsOverdue);
    private sealed record AssetRow(int Id, string AssetCode, short StatusId, int? OrgUnitId, string? OrgUnitName, string? OnLoanToName, string? OnLoanUntil);
    private sealed record Assignment(int Id, int UserId, int OrgUnitId, short OrgRoleId, bool IsAppliedBelow, bool IsMain);
    private sealed record PathItem(int Id, string Name, short LevelId);
    private sealed record UnitRow(int Id, bool HasAssets, bool HasTransfers);

    private sealed record Org(HttpClient Client, int Company, int Root, int Div, int Reg, int Tampa, int Brandon, int Pensacola, int CallerId);

    /// <summary>A company: root, a division, a region, and three branches under the region (Tampa, Brandon, Pensacola). The caller (the seeded user) is a member.</summary>
    private async Task<Org> Company()
    {
        var (client, company) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var root = await Unit(client, "Acme", Corp, null, "ACME");
        var div = await Unit(client, "East", Div, root);
        var reg = await Unit(client, "Tampa Bay", Reg, div);
        return new Org(client, company, root, div, reg, await Unit(client, "Tampa", Br, reg), await Unit(client, "Brandon", Br, reg), await Unit(client, "Pensacola", Br, reg), _fixture.TestUserId);
    }

    private static async Task<int> Unit(HttpClient c, string name, short level, int? parent, string? code = null)
    {
        var r = await c.PostAsJsonAsync("/api/org/units", new { Name = name, LevelId = level, ParentId = parent, Code = code });
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("Id").GetInt32();
    }

    private async Task<int> NewAsset(HttpClient c, int? unit, string? code = null)
    {
        code ??= $"A-{Interlocked.Increment(ref _seq):D3}";
        var r = await c.PostAsJsonAsync("/api/assets", new { AssetCode = code, AssetTypeId = AssetType.Vehicle, OrgUnitId = unit });
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("Id").GetInt32();
    }

    private async Task<int> NewUser(int companyId, short? member = User2CompanyStatus.Active, short status = UserStatus.Active, string? name = null)
    {
        var n = Interlocked.Increment(ref _seq);
        return await _fixture.QueryDbAsync(async db =>
        {
            var u = new User { CompanyId = companyId, UserName = $"xfertest{n}@example.test", DisplayName = name ?? $"User {n:D2}", FirstName = "T", Email = $"xfertest{n}@example.test", StatusId = status };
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

    private static async Task<int> Assign(HttpClient c, int userId, int unitId, short role, bool? below = null)
    {
        var r = await c.PostAsJsonAsync("/api/org/assignments", below == null ? (object)new { UserId = userId, OrgUnitId = unitId, OrgRoleId = role } : new { UserId = userId, OrgUnitId = unitId, OrgRoleId = role, IsAppliedBelow = below });
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<Assignment>())!.Id;
    }

    private static DateOnly TodayNy() => OrgTransferRules.TodayIn(SupportedTimeZones.DefaultId, DateTimeOffset.UtcNow);
    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd");
    // Two days ahead: never "today" even if the test runs across midnight.
    private static string SafeUntil() => Iso(TodayNy().AddDays(2));

    private static Task<HttpResponseMessage> Post(HttpClient c, object body) => c.PostAsJsonAsync(Url, body);
    private static Task<HttpResponseMessage> TransferAsset(HttpClient c, int asset, int to, string? reason = null) => Post(c, new { KindId = Transfer, AssetId = asset, ToOrgUnitId = to, Reason = reason });
    private static Task<HttpResponseMessage> LendAsset(HttpClient c, int asset, int to, string? until = null, string? reason = null) => Post(c, new { KindId = Loan, AssetId = asset, ToOrgUnitId = to, Until = until ?? SafeUntil(), Reason = reason });
    private static Task<HttpResponseMessage> TransferUser(HttpClient c, int user, int to) => Post(c, new { KindId = Transfer, UserId = user, ToOrgUnitId = to });
    private static Task<HttpResponseMessage> Return(HttpClient c, int id) => c.PostAsync($"{Url}/{id}/return", null);
    private static Task<List<Tr>> List(HttpClient c) => c.GetFromJsonAsync<List<Tr>>(Url)!;
    private static Task<List<AssetRow>> Assets(HttpClient c) => c.GetFromJsonAsync<List<AssetRow>>("/api/assets")!;
    private static async Task<AssetRow> AssetOf(HttpClient c, int id) => (await Assets(c)).Single(a => a.Id == id);
    private static Task<List<PathItem>> Me(HttpClient c) => c.GetFromJsonAsync<List<PathItem>>("/api/org/me")!;

    private static async Task<Tr> Ok(HttpResponseMessage r, HttpStatusCode status = HttpStatusCode.Created)
    {
        r.StatusCode.ShouldBe(status, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<Tr>())!;
    }

    private static async Task ShouldFail(HttpResponseMessage r, int status, string code, string? field = null)
    {
        var body = await r.Content.ReadFromJsonAsync<JsonElement>();
        ((int)r.StatusCode).ShouldBe(status, body.ToString());
        (body.TryGetProperty("code", out var c) ? c.GetString() : null).ShouldBe(code);
        if (field != null) body.GetProperty("errors").TryGetProperty(field, out _).ShouldBeTrue(body.ToString());
    }

    private async Task Sql(string sql) => await _fixture.QueryDbAsync(async db => await db.Database.ExecuteSqlRawAsync(sql));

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

    private async Task<int> Count(string sql) => await _fixture.QueryDbAsync(async db => (await db.Database.SqlQueryRaw<int>(sql).ToListAsync()).Single());

    [Fact]
    public async Task WithoutToken_Returns401()
    {
        var client = _fixture.CreateClient();
        (await client.GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Post(client, new { KindId = 1, AssetId = 1, ToOrgUnitId = 1 })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Return(client, 1)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ---- asset transfer ----

    [Fact]
    public async Task AssetTransfer_MovesTheBranch_AndWritesTheRow()
    {
        var o = await Company();
        var asset = await NewAsset(o.Client, o.Tampa, "TRK-1");
        var r = await TransferAsset(o.Client, asset, o.Brandon, "  Rebalancing  ");
        var created = await Ok(r);
        r.Headers.Location!.ToString().ShouldBe($"{Url}/{created.Id}");
        var t = (await List(o.Client)).Single();
        t.Id.ShouldBe(created.Id);
        t.KindId.ShouldBe(Transfer);
        t.AssetId.ShouldBe(asset); t.AssetCode.ShouldBe("TRK-1"); t.UserId.ShouldBeNull();
        t.FromOrgUnitId.ShouldBe(o.Tampa); t.FromOrgUnitName.ShouldBe("Tampa");
        t.ToOrgUnitId.ShouldBe(o.Brandon); t.ToOrgUnitName.ShouldBe("Brandon");
        t.Until.ShouldBeNull(); t.Reason.ShouldBe("Rebalancing"); t.IsOverdue.ShouldBeFalse();
        t.ReturnedDate.ShouldBeNull();
        t.CreatedByUserId.ShouldBe(o.CallerId); t.CreatedByName.ShouldNotBeNullOrWhiteSpace();
        (await AssetOf(o.Client, asset)).OrgUnitId.ShouldBe(o.Brandon);
    }

    [Fact]
    public async Task AssetTransfer_OfAnAssetWithNoBranch_Is201_FromAbsent_AndEmptyReasonIsAbsent()
    {
        var o = await Company();
        var asset = await NewAsset(o.Client, null);
        var t = await Ok(await TransferAsset(o.Client, asset, o.Tampa, "   "));
        t.FromOrgUnitId.ShouldBeNull(); t.FromOrgUnitName.ShouldBeNull(); t.Reason.ShouldBeNull();
        (await AssetOf(o.Client, asset)).OrgUnitId.ShouldBe(o.Tampa);
    }

    [Fact]
    public async Task ListIsNewestFirst_AndOnlyTheCompanys()
    {
        var o = await Company();
        var other = await Company();
        var a1 = await NewAsset(o.Client, o.Tampa); var a2 = await NewAsset(o.Client, o.Tampa);
        var first = await Ok(await TransferAsset(o.Client, a1, o.Brandon));
        var second = await Ok(await TransferAsset(o.Client, a2, o.Pensacola));
        (await List(o.Client)).Select(x => x.Id).ShouldBe([second.Id, first.Id]);
        (await List(other.Client)).ShouldBeEmpty();
    }

    // ---- user transfer ----

    [Fact]
    public async Task UserTransfer_MovesTheMainRow_KeepsRoleAndMain_AndOtherRowsStay()
    {
        var o = await Company();
        var u = await NewUser(o.Company, name: "Dana Kim");
        var main = await Assign(o.Client, u, o.Reg, OrgRole.Dispatcher, below: true);
        var second = await Assign(o.Client, u, o.Tampa, OrgRole.Viewer);
        var t = await Ok(await TransferUser(o.Client, u, o.Brandon));
        t.UserId.ShouldBe(u); t.UserDisplayName.ShouldBe("Dana Kim"); t.AssetId.ShouldBeNull();
        t.FromOrgUnitId.ShouldBe(o.Reg); t.ToOrgUnitId.ShouldBe(o.Brandon); t.KindId.ShouldBe(Transfer);
        var rows = await o.Client.GetFromJsonAsync<List<Assignment>>("/api/org/assignments");
        var moved = rows!.Single(a => a.Id == main);
        moved.OrgUnitId.ShouldBe(o.Brandon); moved.OrgRoleId.ShouldBe(OrgRole.Dispatcher); moved.IsMain.ShouldBeTrue();
        moved.IsAppliedBelow.ShouldBeFalse();   // To is a Branch: step 6 stores false there
        rows!.Single(a => a.Id == second).OrgUnitId.ShouldBe(o.Tampa);
    }

    [Fact]
    public async Task UserTransfer_MeShowsTheNewPath()
    {
        var o = await Company();
        await Assign(o.Client, o.CallerId, o.Tampa, OrgRole.Dispatcher);
        (await Me(o.Client)).Select(p => p.Name).ShouldBe(["Acme", "East", "Tampa Bay", "Tampa"]);
        await Ok(await TransferUser(o.Client, o.CallerId, o.Brandon));
        (await Me(o.Client)).Select(p => p.Name).ShouldBe(["Acme", "East", "Tampa Bay", "Brandon"]);
    }

    [Fact]
    public async Task UserTransfer_Rules()
    {
        var o = await Company();
        var other = await Company();
        var u = await NewUser(o.Company);
        await ShouldFail(await TransferUser(o.Client, u, o.Brandon), 400, "UserHasNoMainUnit", "UserId");
        await Assign(o.Client, u, o.Tampa, OrgRole.Dispatcher);
        var foreign = await NewUser(other.Company);
        var contact = await NewUser(o.Company, member: null);
        await ShouldFail(await TransferUser(o.Client, foreign, o.Brandon), 400, "UserNotMember", "UserId");
        await ShouldFail(await TransferUser(o.Client, contact, o.Brandon), 400, "UserNotMember", "UserId");
        await ShouldFail(await TransferUser(o.Client, 987654, o.Brandon), 400, "UserNotMember", "UserId");
        var suspended = await NewUser(o.Company, status: UserStatus.Suspended);
        await ShouldFail(await TransferUser(o.Client, suspended, o.Brandon), 400, "UserNotMember", "UserId");
        var left = await NewUser(o.Company, member: User2CompanyStatus.Left);
        await ShouldFail(await TransferUser(o.Client, left, o.Brandon), 400, "UserNotMember", "UserId");
        await ShouldFail(await TransferUser(o.Client, u, 999999), 400, "OrgUnitNotFound", "ToOrgUnitId");
        await ShouldFail(await TransferUser(o.Client, u, other.Tampa), 400, "OrgUnitNotFound", "ToOrgUnitId");
        await ShouldFail(await TransferUser(o.Client, u, o.Reg), 400, "OrgUnitNotBranch", "ToOrgUnitId");
        await ShouldFail(await TransferUser(o.Client, u, o.Tampa), 400, "SameBranch", "ToOrgUnitId");
        (await o.Client.PatchAsync($"/api/org/units/{o.Pensacola}", JsonContent.Create(new { IsActive = false }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldFail(await TransferUser(o.Client, u, o.Pensacola), 400, "OrgUnitInactive", "ToOrgUnitId");
        await ShouldFail(await Post(o.Client, new { KindId = Loan, UserId = u, ToOrgUnitId = o.Brandon, Until = SafeUntil() }), 400, "ValidationFailed", "KindId");
        (await List(o.Client)).ShouldBeEmpty();
    }

    [Fact]
    public async Task UserTransfer_AdminRoleAboveBranch_IsRoleLevelMismatch_ButABranchAdminMoves()
    {
        var o = await Company();
        var d = await NewUser(o.Company);
        await Assign(o.Client, d, o.Div, OrgRole.DivisionAdmin);
        await ShouldFail(await TransferUser(o.Client, d, o.Brandon), 400, "RoleLevelMismatch", "ToOrgUnitId");
        var b = await NewUser(o.Company);
        await Assign(o.Client, b, o.Tampa, OrgRole.BranchAdmin);
        await Ok(await TransferUser(o.Client, b, o.Brandon));
    }

    [Fact]
    public async Task UserTransfer_TheSameRoleAlreadyAtTo_Is409AssignmentExists()
    {
        var o = await Company();
        var u = await NewUser(o.Company);
        await Assign(o.Client, u, o.Tampa, OrgRole.Dispatcher);
        await Assign(o.Client, u, o.Brandon, OrgRole.Dispatcher);
        await ShouldFail(await TransferUser(o.Client, u, o.Brandon), 409, "AssignmentExists", "UserId");
        var v = await NewUser(o.Company);
        await Assign(o.Client, v, o.Tampa, OrgRole.Dispatcher);
        await Assign(o.Client, v, o.Brandon, OrgRole.Viewer);
        await Ok(await TransferUser(o.Client, v, o.Brandon));
    }

    // ---- loans ----

    [Fact]
    public async Task Loan_LeavesTheAssetOnItsHomeBranch_DuringAndAfterReturn()
    {
        var o = await Company();
        var asset = await NewAsset(o.Client, o.Tampa);
        var loan = await Ok(await LendAsset(o.Client, asset, o.Brandon, reason: "Peak season"));
        loan.KindId.ShouldBe(Loan); loan.FromOrgUnitId.ShouldBe(o.Tampa); loan.ToOrgUnitId.ShouldBe(o.Brandon);
        loan.Until.ShouldBe(SafeUntil()); loan.ReturnedDate.ShouldBeNull(); loan.IsOverdue.ShouldBeFalse();
        var during = await AssetOf(o.Client, asset);
        during.OrgUnitId.ShouldBe(o.Tampa);
        during.OnLoanToName.ShouldBe("Brandon"); during.OnLoanUntil.ShouldBe(SafeUntil());
        var returned = await Ok(await Return(o.Client, loan.Id), HttpStatusCode.OK);
        returned.ReturnedDate.ShouldNotBeNull(); returned.ReturnedByUserId.ShouldBe(o.CallerId); returned.ReturnedByName.ShouldNotBeNullOrWhiteSpace();
        returned.Id.ShouldBe(loan.Id); returned.IsOverdue.ShouldBeFalse();
        var after = await AssetOf(o.Client, asset);
        after.OrgUnitId.ShouldBe(o.Tampa); after.OnLoanToName.ShouldBeNull(); after.OnLoanUntil.ShouldBeNull();
    }

    [Fact]
    public async Task Loan_NeedsABranch_AndTheTargetRules()
    {
        var o = await Company();
        var other = await Company();
        var noBranch = await NewAsset(o.Client, null);
        await ShouldFail(await LendAsset(o.Client, noBranch, o.Brandon), 400, "AssetHasNoBranch", "AssetId");
        var asset = await NewAsset(o.Client, o.Tampa);
        await ShouldFail(await LendAsset(o.Client, asset, o.Tampa), 400, "SameBranch", "ToOrgUnitId");
        await ShouldFail(await LendAsset(o.Client, asset, o.Reg), 400, "OrgUnitNotBranch", "ToOrgUnitId");
        await ShouldFail(await LendAsset(o.Client, asset, 999999), 400, "OrgUnitNotFound", "ToOrgUnitId");
        await ShouldFail(await LendAsset(o.Client, asset, other.Tampa), 400, "OrgUnitNotFound", "ToOrgUnitId");
        await Sql($"UPDATE org_unit SET \"IsActive\" = false WHERE \"Id\" = {o.Pensacola}");
        await ShouldFail(await LendAsset(o.Client, asset, o.Pensacola), 400, "OrgUnitInactive", "ToOrgUnitId");
        (await List(o.Client)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Loan_UntilMustBeLaterThanToday_InTheDefaultZone_AndBodyRules()
    {
        var o = await Company();
        var asset = await NewAsset(o.Client, o.Tampa);
        var today = TodayNy();   // the company has no timeZone setting: America/New_York
        await ShouldFail(await LendAsset(o.Client, asset, o.Brandon, Iso(today.AddDays(-1))), 400, "ValidationFailed", "Until");
        await ShouldFail(await LendAsset(o.Client, asset, o.Brandon, Iso(today)), 400, "ValidationFailed", "Until");
        await Ok(await LendAsset(o.Client, asset, o.Brandon, Iso(today.AddDays(2))));
        var other = await NewAsset(o.Client, o.Tampa);
        await ShouldFail(await Post(o.Client, new { KindId = Loan, AssetId = other, ToOrgUnitId = o.Brandon }), 400, "ValidationFailed", "Until");
        await ShouldFail(await Post(o.Client, new { KindId = Transfer, AssetId = other, ToOrgUnitId = o.Brandon, Until = SafeUntil() }), 400, "ValidationFailed", "Until");
        await ShouldFail(await Post(o.Client, new { KindId = Transfer, ToOrgUnitId = o.Brandon }), 400, "ValidationFailed", "AssetId");
        await ShouldFail(await Post(o.Client, new { KindId = Transfer, AssetId = other, UserId = 5, ToOrgUnitId = o.Brandon }), 400, "ValidationFailed", "AssetId");
        await ShouldFail(await Post(o.Client, new { KindId = 3, AssetId = other, ToOrgUnitId = o.Brandon }), 400, "ValidationFailed", "KindId");
        await ShouldFail(await TransferAsset(o.Client, other, o.Brandon, new string('x', 201)), 400, "ValidationFailed", "Reason");
        (await TransferAsset(o.Client, other, o.Brandon, new string('x', 200))).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Theory]
    [InlineData("Pacific/Honolulu")]
    [InlineData("UTC")]
    [InlineData("America/Los_Angeles")]
    public async Task Loan_TodayFollowsTheCompanyTimeZone(string zone)
    {
        var o = await Company();
        var put = await o.Client.PutAsJsonAsync("/api/companies/current/settings", new { Name = "timeZone", Value = JsonSerializer.Serialize(zone) });
        put.StatusCode.ShouldBe(HttpStatusCode.OK, await put.Content.ReadAsStringAsync());
        var today = OrgTransferRules.TodayIn(zone, DateTimeOffset.UtcNow);
        var asset = await NewAsset(o.Client, o.Tampa);
        await ShouldFail(await LendAsset(o.Client, asset, o.Brandon, Iso(today)), 400, "ValidationFailed", "Until");
        await Ok(await LendAsset(o.Client, asset, o.Brandon, Iso(today.AddDays(1))));
    }

    [Fact]
    public async Task Overdue_IsComputedOnRead_ForAnActiveLoanOnly()
    {
        var o = await Company();
        var a1 = await NewAsset(o.Client, o.Tampa); var a2 = await NewAsset(o.Client, o.Tampa); var a3 = await NewAsset(o.Client, o.Tampa); var a4 = await NewAsset(o.Client, o.Tampa);
        var late = await Ok(await LendAsset(o.Client, a1, o.Brandon));
        var dueToday = await Ok(await LendAsset(o.Client, a2, o.Brandon));
        var closed = await Ok(await LendAsset(o.Client, a3, o.Brandon));
        var xfer = await Ok(await TransferAsset(o.Client, a4, o.Brandon));
        await Return(o.Client, closed.Id);
        await Sql($"UPDATE org_transfer SET \"Until\" = '{Iso(TodayNy().AddDays(-1))}' WHERE \"Id\" IN ({late.Id}, {closed.Id})");
        await Sql($"UPDATE org_transfer SET \"Until\" = '{Iso(TodayNy())}' WHERE \"Id\" = {dueToday.Id}");
        var rows = (await List(o.Client)).ToDictionary(r => r.Id);
        rows[late.Id].IsOverdue.ShouldBeTrue();
        rows[dueToday.Id].IsOverdue.ShouldBeFalse();
        rows[closed.Id].IsOverdue.ShouldBeFalse();
        rows[xfer.Id].IsOverdue.ShouldBeFalse();
        (await Count($"SELECT COUNT(*)::int AS \"Value\" FROM org_transfer WHERE \"Id\" = {late.Id} AND \"ReturnedDate\" IS NULL")).ShouldBe(1);   // reading wrote nothing
    }

    // ---- the asset ----

    [Fact]
    public async Task Asset_NotFound_Sold_OtherCompany()
    {
        var o = await Company();
        var other = await Company();
        await ShouldFail(await TransferAsset(o.Client, 999999, o.Brandon), 400, "AssetNotFound", "AssetId");
        var foreign = await NewAsset(other.Client, other.Tampa);
        await ShouldFail(await TransferAsset(o.Client, foreign, o.Brandon), 400, "AssetNotFound", "AssetId");
        await ShouldFail(await LendAsset(o.Client, foreign, o.Brandon), 400, "AssetNotFound", "AssetId");
        var asset = await NewAsset(o.Client, o.Tampa);
        (await o.Client.PatchAsync($"/api/assets/{asset}", JsonContent.Create(new { StatusId = AssetStatus.Sold }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldFail(await TransferAsset(o.Client, asset, o.Brandon), 400, "AssetSold", "AssetId");
        await ShouldFail(await LendAsset(o.Client, asset, o.Brandon), 400, "AssetSold", "AssetId");
        await ShouldFail(await TransferAsset(o.Client, asset, 999999), 400, "AssetSold", "AssetId");   // right after AssetNotFound, before the target rules
        (await AssetOf(o.Client, asset)).OrgUnitId.ShouldBe(o.Tampa);
        (await o.Client.PatchAsync($"/api/assets/{asset}", JsonContent.Create(new { StatusId = AssetStatus.InShop }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await Ok(await TransferAsset(o.Client, asset, o.Brandon));
    }

    [Fact]
    public async Task Transfer_ToTheCurrentBranch_IsSameBranch_AndToADivisionIsNotBranch()
    {
        var o = await Company();
        var asset = await NewAsset(o.Client, o.Tampa);
        await ShouldFail(await TransferAsset(o.Client, asset, o.Tampa), 400, "SameBranch", "ToOrgUnitId");
        await ShouldFail(await TransferAsset(o.Client, asset, o.Div), 400, "OrgUnitNotBranch", "ToOrgUnitId");
    }

    // ---- AssetOnLoan ----

    [Fact]
    public async Task AssetOnLoan_RefusesTransfer_SecondLoan_AndABranchEdit_UntilReturned()
    {
        var o = await Company();
        var asset = await NewAsset(o.Client, o.Tampa);
        var loan = await Ok(await LendAsset(o.Client, asset, o.Brandon));
        await ShouldFail(await TransferAsset(o.Client, asset, o.Pensacola), 409, "AssetOnLoan", "AssetId");
        await ShouldFail(await LendAsset(o.Client, asset, o.Pensacola), 409, "AssetOnLoan", "AssetId");
        await ShouldFail(await o.Client.PatchAsync($"/api/assets/{asset}", JsonContent.Create(new { OrgUnitId = o.Pensacola })), 409, "AssetOnLoan", "OrgUnitId");
        await ShouldFail(await o.Client.PatchAsync($"/api/assets/{asset}", JsonContent.Create(new { OrgUnitId = (int?)null })), 409, "AssetOnLoan", "OrgUnitId");
        (await o.Client.PatchAsync($"/api/assets/{asset}", JsonContent.Create(new { OrgUnitId = o.Tampa, Make = "Ford" }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await o.Client.PatchAsync($"/api/assets/{asset}", JsonContent.Create(new { Make = "Freightliner" }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await AssetOf(o.Client, asset)).OrgUnitId.ShouldBe(o.Tampa);
        await Ok(await Return(o.Client, loan.Id), HttpStatusCode.OK);
        (await o.Client.PatchAsync($"/api/assets/{asset}", JsonContent.Create(new { OrgUnitId = o.Pensacola }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await Ok(await TransferAsset(o.Client, asset, o.Brandon));
        await Ok(await LendAsset(o.Client, asset, o.Tampa));
    }

    // ---- return ----

    [Fact]
    public async Task Return_Twice_TransferRow_Unknown_AndOtherCompany()
    {
        var o = await Company();
        var other = await Company();
        var asset = await NewAsset(o.Client, o.Tampa);
        var loan = await Ok(await LendAsset(o.Client, asset, o.Brandon));
        await Ok(await Return(o.Client, loan.Id), HttpStatusCode.OK);
        await ShouldFail(await Return(o.Client, loan.Id), 409, "LoanNotActive");
        var xfer = await Ok(await TransferAsset(o.Client, asset, o.Pensacola));
        await ShouldFail(await Return(o.Client, xfer.Id), 409, "LoanNotActive");
        await ShouldFail(await Return(o.Client, 999999), 404, "TransferNotFound");
        var second = await Ok(await LendAsset(o.Client, asset, o.Tampa));
        await ShouldFail(await Return(other.Client, second.Id), 404, "TransferNotFound");
        (await List(other.Client)).ShouldBeEmpty();
        (await List(o.Client)).Single(t => t.Id == second.Id).ReturnedDate.ShouldBeNull();
    }

    // ---- HasTransfers ----

    [Fact]
    public async Task HasTransfers_FlagsFromAndToUnits_AndRefusesTheirDelete()
    {
        var o = await Company();
        var asset = await NewAsset(o.Client, o.Tampa);
        var spare = await Unit(o.Client, "Spare", Br, o.Reg);
        var units = await o.Client.GetFromJsonAsync<List<UnitRow>>("/api/org/units");
        units!.All(u => !u.HasTransfers).ShouldBeTrue();
        await Ok(await TransferAsset(o.Client, asset, o.Brandon));
        units = await o.Client.GetFromJsonAsync<List<UnitRow>>("/api/org/units");
        units!.Where(u => u.HasTransfers).Select(u => u.Id).OrderBy(x => x).ShouldBe(new[] { o.Tampa, o.Brandon }.OrderBy(x => x));
        await ShouldFail(await o.Client.DeleteAsync($"/api/org/units/{o.Tampa}"), 409, "HasTransfers");
        await ShouldFail(await o.Client.DeleteAsync($"/api/org/units/{o.Brandon}"), 409, "HasAssets");   // assets are answered before transfers
        (await o.Client.DeleteAsync($"/api/org/units/{spare}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SqlFails($"DELETE FROM org_unit WHERE \"Id\" = {o.Tampa}")).SqlState.ShouldBe("23503");
    }

    // ---- the database backstop ----

    [Fact]
    public async Task Database_RefusesWhatTheIndexesChecksAndFksForbid()
    {
        var o = await Company();
        var asset = await NewAsset(o.Client, o.Tampa);
        var other = await NewAsset(o.Client, o.Tampa);
        var user = await NewUser(o.Company);
        string Insert(string kind, string? assetId, string? userId, string? from, string to, string? until = null, bool returned = false, string? returnedBy = null) =>
            "INSERT INTO org_transfer (\"CompanyId\",\"KindId\",\"AssetId\",\"UserId\",\"FromOrgUnitId\",\"ToOrgUnitId\",\"Until\",\"CreatedByUserId\",\"CreationDate\",\"ReturnedDate\",\"ReturnedByUserId\") " +
            $"VALUES ({o.Company},{kind},{assetId ?? "NULL"},{userId ?? "NULL"},{from ?? "NULL"},{to},{(until == null ? "NULL" : $"'{until}'")},{o.CallerId},now(),{(returned ? "now()" : "NULL")},{returnedBy ?? "NULL"})";
        var a = asset.ToString(); var b = other.ToString(); var u = user.ToString(); var tampa = o.Tampa.ToString(); var brandon = o.Brandon.ToString(); var d = SafeUntil(); var caller = o.CallerId.ToString();

        await Sql(Insert("2", a, null, tampa, brandon, d));
        (await SqlFails(Insert("2", a, null, tampa, brandon, d))).ConstraintName.ShouldBe("UX_org_transfer_active_loan");
        await Sql(Insert("2", b, null, tampa, brandon, d, returned: true, returnedBy: caller));   // a returned loan does not count ...
        await Sql(Insert("2", b, null, tampa, brandon, d));                                       // ... so a new active one next to it is fine
        (await SqlFails(Insert("1", a, u, tampa, brandon))).ConstraintName.ShouldBe("CK_org_transfer_one_item");
        (await SqlFails(Insert("1", null, null, tampa, brandon))).ConstraintName.ShouldBe("CK_org_transfer_one_item");
        (await SqlFails(Insert("1", a, null, tampa, brandon, d))).ConstraintName.ShouldBe("CK_org_transfer_until_loan_only");
        (await SqlFails(Insert("2", b, null, tampa, brandon))).ConstraintName.ShouldBe("CK_org_transfer_loan_has_until");
        (await SqlFails(Insert("2", null, u, tampa, brandon, d))).ConstraintName.ShouldBe("CK_org_transfer_user_is_transfer");
        (await SqlFails(Insert("1", a, null, tampa, tampa))).ConstraintName.ShouldBe("CK_org_transfer_different_units");
        (await SqlFails(Insert("1", null, u, null, brandon))).ConstraintName.ShouldBe("CK_org_transfer_from_required");
        (await SqlFails(Insert("2", b, null, null, brandon, d))).ConstraintName.ShouldBe("CK_org_transfer_from_required");
        (await SqlFails(Insert("2", b, null, tampa, brandon, d, returned: true))).ConstraintName.ShouldBe("CK_org_transfer_return_fields");
        (await SqlFails(Insert("1", a, null, tampa, brandon, returned: true, returnedBy: caller))).ConstraintName.ShouldBe("CK_org_transfer_return_fields");
        (await SqlFails(Insert("9", a, null, tampa, brandon))).SqlState.ShouldBe("23503");
        (await SqlFails(Insert("1", "987654", null, tampa, brandon))).SqlState.ShouldBe("23503");
        (await SqlFails(Insert("1", null, "987654", tampa, brandon))).SqlState.ShouldBe("23503");
        (await SqlFails(Insert("1", a, null, tampa, "987654"))).SqlState.ShouldBe("23503");
        await Sql(Insert("1", a, null, tampa, brandon));
        (await SqlFails($"DELETE FROM asset_company_asset WHERE \"Id\" = {asset}")).SqlState.ShouldBe("23503");
        (await SqlFails($"DELETE FROM org_unit WHERE \"Id\" = {brandon}")).SqlState.ShouldBe("23503");
    }

    // ---- scoping ----

    [Fact]
    public async Task Scoping_AnotherCompanyCannotSeeOrUseTheRows()
    {
        var a = await Company();
        var b = await Company();
        var asset = await NewAsset(a.Client, a.Tampa);
        var user = await NewUser(a.Company);
        await Assign(a.Client, user, a.Tampa, OrgRole.Dispatcher);
        var loan = await Ok(await LendAsset(a.Client, asset, a.Brandon));
        (await List(b.Client)).ShouldBeEmpty();
        await ShouldFail(await Return(b.Client, loan.Id), 404, "TransferNotFound");
        await ShouldFail(await TransferAsset(b.Client, asset, b.Brandon), 400, "AssetNotFound");
        await ShouldFail(await TransferAsset(a.Client, asset, b.Brandon), 400, "OrgUnitNotFound");
        await ShouldFail(await TransferUser(b.Client, user, b.Brandon), 400, "UserNotMember");
        (await List(a.Client)).Single().Id.ShouldBe(loan.Id);
    }

    // ---- concurrency ----

    private async Task AssertInvariants()
    {
        (await Count("SELECT COUNT(*)::int AS \"Value\" FROM (SELECT \"AssetId\" FROM org_transfer WHERE \"KindId\" = 2 AND \"ReturnedDate\" IS NULL GROUP BY \"AssetId\" HAVING COUNT(*) > 1) x")).ShouldBe(0);
        (await Count("SELECT COUNT(*)::int AS \"Value\" FROM (SELECT \"CompanyId\", \"UserId\" FROM org_user2org_unit WHERE \"IsMain\" GROUP BY 1, 2 HAVING COUNT(*) > 1) x")).ShouldBe(0);
        (await Count("SELECT COUNT(*)::int AS \"Value\" FROM (SELECT \"CompanyId\", \"UserId\" FROM org_user2org_unit GROUP BY 1, 2 HAVING COUNT(*) FILTER (WHERE \"IsMain\") = 0) x")).ShouldBe(0);
        (await Count("SELECT COUNT(*)::int AS \"Value\" FROM asset_company_asset a JOIN org_unit u ON u.\"Id\" = a.\"OrgUnitId\" WHERE u.\"OrgUnitLevelId\" <> 4")).ShouldBe(0);
    }

    [Fact]
    public async Task Concurrent_LendAndTransferToTheSameBranch_ExactlyOneWins()
    {
        var o = await Company();
        for (var round = 0; round < 12; round++)
        {
            var asset = await NewAsset(o.Client, o.Tampa);
            var results = await Task.WhenAll(LendAsset(o.Client, asset, o.Brandon), TransferAsset(o.Client, asset, o.Brandon));
            results.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1, string.Join(" | ", results.Select(r => (int)r.StatusCode)));
            var loser = results.Single(r => r.StatusCode != HttpStatusCode.Created);
            var code = (await loser.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();
            new[] { "AssetOnLoan", "SameBranch" }.ShouldContain(code);
            await AssertInvariants();
        }
    }

    [Fact]
    public async Task Concurrent_EightLendsOfOneAsset_OneWins_AndReturnThrice_OneWins()
    {
        var o = await Company();
        var asset = await NewAsset(o.Client, o.Tampa);
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => LendAsset(o.Client, asset, o.Brandon)));
        results.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        foreach (var r in results.Where(r => r.StatusCode != HttpStatusCode.Created)) await ShouldFail(r, 409, "AssetOnLoan");
        var loan = (await List(o.Client)).Single();
        var returns = await Task.WhenAll(Return(o.Client, loan.Id), Return(o.Client, loan.Id), Return(o.Client, loan.Id));
        returns.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        foreach (var r in returns.Where(r => r.StatusCode != HttpStatusCode.OK)) await ShouldFail(r, 409, "LoanNotActive");
        await AssertInvariants();
    }

    [Fact]
    public async Task Concurrent_ReturnAndLend_NeverLeavesTwoActiveLoans()
    {
        var o = await Company();
        for (var round = 0; round < 10; round++)
        {
            var asset = await NewAsset(o.Client, o.Tampa);
            var loan = await Ok(await LendAsset(o.Client, asset, o.Brandon));
            var results = await Task.WhenAll(Return(o.Client, loan.Id), LendAsset(o.Client, asset, o.Pensacola));
            results[0].StatusCode.ShouldBe(HttpStatusCode.OK);
            new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }.ShouldContain(results[1].StatusCode);
            await AssertInvariants();
        }
    }

    [Fact]
    public async Task Concurrent_DeleteUnitAndTransferToIt()
    {
        var o = await Company();
        for (var round = 0; round < 10; round++)
        {
            var spare = await Unit(o.Client, $"Spare {round}", Br, o.Reg);
            var asset = await NewAsset(o.Client, o.Tampa);
            var del = o.Client.DeleteAsync($"/api/org/units/{spare}");
            var xfer = TransferAsset(o.Client, asset, spare);
            await Task.WhenAll(del, xfer);
            var d = (await del).StatusCode; var x = (await xfer).StatusCode;
            if (d == HttpStatusCode.NoContent) await ShouldFail(await xfer, 400, "OrgUnitNotFound");
            else { x.ShouldBe(HttpStatusCode.Created); await ShouldFail(await del, 409, "HasAssets"); }
            await AssertInvariants();
            if (x == HttpStatusCode.Created) (await Count($"SELECT COUNT(*)::int AS \"Value\" FROM org_unit WHERE \"Id\" = {spare}")).ShouldBe(1);
        }
    }

    [Fact]
    public async Task Concurrent_BranchEditAndLend_NeverBreaksTheLoanRule()
    {
        var o = await Company();
        for (var round = 0; round < 10; round++)
        {
            var asset = await NewAsset(o.Client, o.Tampa);
            var edit = o.Client.PatchAsync($"/api/assets/{asset}", JsonContent.Create(new { OrgUnitId = o.Pensacola }));
            var lend = LendAsset(o.Client, asset, o.Brandon);
            await Task.WhenAll(edit, lend);
            var e = (await edit).StatusCode; var l = (await lend).StatusCode;
            // Edit first: the lend runs from Pensacola (201). Lend first: the edit is refused. The asset never moves while on loan.
            if (e == HttpStatusCode.OK)
            {
                l.ShouldBe(HttpStatusCode.Created);
                (await List(o.Client)).Single(t => t.AssetId == asset).FromOrgUnitId.ShouldBe(o.Pensacola);
            }
            else
            {
                e.ShouldBe(HttpStatusCode.Conflict);
                l.ShouldBe(HttpStatusCode.Created);
                (await AssetOf(o.Client, asset)).OrgUnitId.ShouldBe(o.Tampa);
            }
            await AssertInvariants();
        }
    }

    [Fact]
    public async Task Concurrent_UserTransferAndAssignmentCreate_KeepOneMainRow()
    {
        var o = await Company();
        for (var round = 0; round < 8; round++)
        {
            var u = await NewUser(o.Company);
            await Assign(o.Client, u, o.Tampa, OrgRole.Dispatcher);
            var xfer = TransferUser(o.Client, u, o.Brandon);
            var create = o.Client.PostAsJsonAsync("/api/org/assignments", new { UserId = u, OrgUnitId = o.Pensacola, OrgRoleId = OrgRole.Viewer });
            await Task.WhenAll(xfer, create);
            (await xfer).StatusCode.ShouldBe(HttpStatusCode.Created);
            (await create).StatusCode.ShouldBe(HttpStatusCode.Created);
            await AssertInvariants();
        }
    }
}
