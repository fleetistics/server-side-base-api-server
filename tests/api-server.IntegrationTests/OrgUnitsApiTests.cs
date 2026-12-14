using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using api_server.OrgStructure;
using db_model.OrgStructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>GET, POST, PATCH and DELETE /api/org/units: company scoping, every rule and error code, concurrency and the database backstop.</summary>
[Collection(ApiCollection.Name)]
public sealed class OrgUnitsApiTests : IAsyncLifetime
{
    private const string Url = "/api/org/units";
    private const short Corp = OrgUnitLevel.Corporate, Div = OrgUnitLevel.Division, Reg = OrgUnitLevel.Region, Br = OrgUnitLevel.Branch;
    private readonly ApiFixture _fixture;

    public OrgUnitsApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed record Unit(int Id, int? ParentId, short LevelId, string Name, string? Code, string? Location, bool IsActive);

    private static Task<HttpResponseMessage> Post(HttpClient c, string name, short level, int? parent, string? code = null, string? location = null)
        => c.PostAsJsonAsync(Url, new { Name = name, LevelId = level, ParentId = parent, Code = code, Location = location });
    private static Task<HttpResponseMessage> Patch(HttpClient c, int id, object body)
        => c.PatchAsync($"{Url}/{id}", JsonContent.Create(body));
    private static Task<HttpResponseMessage> Delete(HttpClient c, int id) => c.DeleteAsync($"{Url}/{id}");
    private static Task<List<Unit>> List(HttpClient c) => c.GetFromJsonAsync<List<Unit>>(Url)!;

    private static async Task<int> Make(HttpClient c, string name, short level, int? parent, string? code = null)
    {
        var r = await Post(c, name, level, parent, code);
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<Unit>())!.Id;
    }

    private static async Task<(int Status, string? Code, JsonElement Body)> Problem(HttpResponseMessage r)
    {
        var body = await r.Content.ReadFromJsonAsync<JsonElement>();
        return ((int)r.StatusCode, body.TryGetProperty("code", out var c) ? c.GetString() : null, body);
    }

    private static async Task ShouldFail(HttpResponseMessage r, int status, string code, string? field = null)
    {
        var (s, c, body) = await Problem(r);
        s.ShouldBe(status, body.ToString());
        c.ShouldBe(code);
        if (field != null) body.GetProperty("errors").TryGetProperty(field, out _).ShouldBeTrue(body.ToString());
    }

    /// <summary>A company with its root; returns the client and the root id.</summary>
    private async Task<(HttpClient Client, int Company, int Root)> Company()
    {
        var (client, company) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        return (client, company, await Make(client, "Acme", Corp, null, "ACME"));
    }

    [Fact]
    public async Task WithoutToken_Returns401()
    {
        var client = _fixture.CreateClient();
        (await client.GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Post(client, "x", Corp, null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Patch(client, 1, new { Name = "x" })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Delete(client, 1)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ---- scoping ----

    [Fact]
    public async Task AnotherCompanysUnits_AreNeverListed_AndAre404()
    {
        var (_, _, otherRoot) = await Company();
        var (client, _, root) = await Company();
        var mine = await Make(client, "East", Div, root);

        (await List(client)).Select(u => u.Id).Order().ShouldBe([root, mine]);
        await ShouldFail(await Patch(client, otherRoot, new { Name = "Hijack" }), 404, "OrgUnitNotFound");
        await ShouldFail(await Delete(client, otherRoot), 404, "OrgUnitNotFound");
        await ShouldFail(await Delete(client, 987654), 404, "OrgUnitNotFound");
        await ShouldFail(await Post(client, "Under other", Div, otherRoot), 400, "ParentNotFound", "ParentId");
    }

    [Fact]
    public async Task SameNameAndCode_InTwoCompanies_AreFine()
    {
        var (c1, _, r1) = await Company();
        var (c2, _, r2) = await Company();
        await Make(c1, "East", Div, r1, "E");
        await Make(c2, "East", Div, r2, "E");
    }

    // ---- root ----

    [Fact]
    public async Task Root_IsCreatedOnce()
    {
        var (client, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        (await List(client)).ShouldBeEmpty();
        await ShouldFail(await Post(client, "Branch first", Br, null), 400, "ParentRequired", "ParentId");

        var created = await Post(client, "  Acme  ", Corp, null, " acme ", " Tampa, FL ");
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        created.Headers.Location!.ToString().ShouldStartWith(Url + "/");
        var root = (await created.Content.ReadFromJsonAsync<Unit>())!;
        root.ShouldBe(new Unit(root.Id, null, Corp, "Acme", "ACME", "Tampa, FL", true));

        await ShouldFail(await Post(client, "Second", Corp, null), 409, "RootExists");
        await ShouldFail(await Post(client, "Second", Div, null), 409, "RootExists");
    }

    [Fact]
    public async Task Root_CannotBeMovedReLevelledDeactivatedOrDeleted_ButCanBeRenamed()
    {
        var (client, _, root) = await Company();
        var other = await Make(client, "East", Div, root);

        await ShouldFail(await Patch(client, root, new { LevelId = Div }), 400, "RootLocked");
        await ShouldFail(await Patch(client, root, new { ParentId = other }), 400, "RootLocked");
        await ShouldFail(await Patch(client, root, new { IsActive = false }), 400, "RootLocked");
        await ShouldFail(await Delete(client, root), 400, "RootLocked");

        (await Patch(client, root, new { LevelId = Corp, ParentId = (int?)null, IsActive = true, Name = "Acme Corp", Location = "Orlando" })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await List(client)).Single(u => u.Id == root).ShouldBe(new Unit(root, null, Corp, "Acme Corp", "ACME", "Orlando", true));
    }

    // ---- create ----

    [Fact]
    public async Task Create_BuildsTheTree_IncludingSkippedLevels()
    {
        var (client, _, root) = await Company();
        var div = await Make(client, "Southeast", Div, root);
        var reg = await Make(client, "Tampa Bay", Reg, div);
        await Make(client, "Tampa", Br, reg);
        await Make(client, "Direct to region", Br, reg);
        await Make(client, "Direct to division", Br, div);
        await Make(client, "Direct to corporate", Br, root);
        await Make(client, "Region under corporate", Reg, root);
        (await List(client)).Count.ShouldBe(8);
    }

    [Fact]
    public async Task Create_RefusesBadParents()
    {
        var (client, _, root) = await Company();
        var div = await Make(client, "Southeast", Div, root);
        var branch = await Make(client, "Tampa", Br, div);
        var inactive = await Make(client, "Old", Div, root);
        (await Patch(client, inactive, new { IsActive = false })).StatusCode.ShouldBe(HttpStatusCode.OK);

        await ShouldFail(await Post(client, "x", Br, branch), 400, "ParentLevelTooLow", "ParentId");   // a branch has no children
        await ShouldFail(await Post(client, "x", Div, div), 400, "ParentLevelTooLow", "ParentId");     // same level
        await ShouldFail(await Post(client, "x", Corp, root), 400, "ParentLevelTooLow", "ParentId");    // Corporate only as the root
        await ShouldFail(await Post(client, "x", Div, 987654), 400, "ParentNotFound", "ParentId");
        await ShouldFail(await Post(client, "x", Reg, inactive), 400, "ParentInactive", "ParentId");
    }

    [Fact]
    public async Task Create_ValidatesText()
    {
        var (client, _, root) = await Company();
        foreach (var bad in new[]
        {
            await Post(client, "   ", Div, root), await Post(client, new string('n', 101), Div, root),
            await Post(client, "ok", Div, root, new string('c', 21)), await Post(client, "ok", Div, root, null, new string('l', 151)),
            await Post(client, "ok", 0, root), await Post(client, "ok", 5, root),
        })
        {
            await ShouldFail(bad, 400, "ValidationFailed");
        }
        (await List(client)).Count.ShouldBe(1);
    }

    // ---- patch ----

    [Fact]
    public async Task Patch_ChangesFields_AndNormalisesText()
    {
        var (client, _, root) = await Company();
        var id = await Make(client, "East", Div, root, "e1");

        var r = await Patch(client, id, new { Name = "  Eastern  ", Code = " ea ", Location = "Tampa, FL" });
        r.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await r.Content.ReadFromJsonAsync<Unit>()).ShouldBe(new Unit(id, root, Div, "Eastern", "EA", "Tampa, FL", true));

        (await Patch(client, id, new { Code = "", Location = (string?)null })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await List(client)).Single(u => u.Id == id).ShouldBe(new Unit(id, root, Div, "Eastern", null, null, true));
        await ShouldFail(await Patch(client, id, new { Name = " " }), 400, "ValidationFailed");
        await ShouldFail(await Patch(client, id, new { LevelId = 9 }), 400, "ValidationFailed");
    }

    [Fact]
    public async Task Patch_DeactivateLeavesChildrenUnchanged_AndActivateRestores()
    {
        var (client, _, root) = await Company();
        var div = await Make(client, "East", Div, root);
        var child = await Make(client, "Tampa", Br, div);

        (await Patch(client, div, new { IsActive = false })).StatusCode.ShouldBe(HttpStatusCode.OK);
        var rows = await List(client);
        rows.Single(u => u.Id == div).IsActive.ShouldBeFalse();
        rows.Single(u => u.Id == child).IsActive.ShouldBeTrue();
        (await Patch(client, child, new { Name = "Tampa 2" })).StatusCode.ShouldBe(HttpStatusCode.OK);   // a child of an inactive parent can still be edited
        (await Patch(client, div, new { IsActive = true })).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Patch_MoveAndReLevel()
    {
        var (client, _, root) = await Company();
        var d1 = await Make(client, "D1", Div, root);
        var d2 = await Make(client, "D2", Div, root);
        var reg = await Make(client, "R", Reg, d1);
        var br = await Make(client, "B", Br, reg);

        (await Patch(client, reg, new { ParentId = d2 })).StatusCode.ShouldBe(HttpStatusCode.OK);              // move with its subtree
        (await List(client)).Single(u => u.Id == br).ParentId.ShouldBe(reg);
        (await Patch(client, br, new { LevelId = Br, ParentId = root })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Patch(client, br, new { LevelId = Reg })).StatusCode.ShouldBe(HttpStatusCode.OK);                // down the tree... up a level
        (await Patch(client, br, new { LevelId = Br })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Patch(client, reg, new { LevelId = Reg, ParentId = d2 })).StatusCode.ShouldBe(HttpStatusCode.OK); // repeating the current values
    }

    [Fact]
    public async Task Patch_RefusesBrokenTrees()
    {
        var (client, _, root) = await Company();
        var div = await Make(client, "D", Div, root);
        var reg = await Make(client, "R", Reg, div);
        var br = await Make(client, "B", Br, reg);
        var inactive = await Make(client, "Old", Div, root);
        (await Patch(client, inactive, new { IsActive = false })).StatusCode.ShouldBe(HttpStatusCode.OK);

        await ShouldFail(await Patch(client, div, new { LevelId = Reg }), 400, "ChildLevelTooHigh", "LevelId");   // child is a Region
        await ShouldFail(await Patch(client, div, new { LevelId = Br }), 400, "ChildLevelTooHigh", "LevelId");
        await ShouldFail(await Patch(client, div, new { ParentId = div }), 400, "ParentIsDescendant", "ParentId");
        await ShouldFail(await Patch(client, div, new { ParentId = br }), 400, "ParentIsDescendant", "ParentId");
        await ShouldFail(await Patch(client, reg, new { ParentId = br }), 400, "ParentIsDescendant", "ParentId");
        await ShouldFail(await Patch(client, br, new { ParentId = br }), 400, "ParentIsDescendant", "ParentId");
        await ShouldFail(await Patch(client, reg, new { LevelId = Div }), 400, "ParentLevelTooLow", "ParentId");  // the parent is a Division
        await ShouldFail(await Patch(client, br, new { ParentId = (int?)null }), 400, "ParentRequired", "ParentId");
        await ShouldFail(await Patch(client, br, new { ParentId = 987654 }), 400, "ParentNotFound", "ParentId");
        await ShouldFail(await Patch(client, br, new { ParentId = inactive, LevelId = Reg }), 400, "ParentInactive", "ParentId");
        await ShouldFail(await Patch(client, br, new { LevelId = Div }), 400, "ParentLevelTooLow", "ParentId");  // parent is a Region
        await ShouldFail(await Patch(client, div, new { LevelId = Corp }), 400, "ParentLevelTooLow", "ParentId");
    }

    // ---- uniqueness ----

    [Fact]
    public async Task NameTaken_AmongSiblings_CaseInsensitive()
    {
        var (client, _, root) = await Company();
        var east = await Make(client, "East", Div, root);
        var west = await Make(client, "West", Div, root);

        await ShouldFail(await Post(client, "east", Div, root), 409, "NameTaken", "Name");
        await ShouldFail(await Post(client, "EAST", Reg, root), 409, "NameTaken", "Name");
        await ShouldFail(await Patch(client, west, new { Name = "eAsT" }), 409, "NameTaken", "Name");
        (await Make(client, "East", Reg, west)).ShouldBeGreaterThan(0);                                        // same name under a different parent
        var reg = await Make(client, "R", Reg, east);
        await Make(client, "R", Reg, west);
        await ShouldFail(await Patch(client, reg, new { ParentId = west }), 409, "NameTaken", "Name");       // moving into a parent that has the name
        (await Patch(client, east, new { Name = "EAST" })).StatusCode.ShouldBe(HttpStatusCode.OK);              // own name, other case
    }

    [Fact]
    public async Task CodeTaken_InTheCompany_IncludingLowerCaseInput()
    {
        var (client, _, root) = await Company();
        var a = await Make(client, "A", Div, root, "SE");
        var b = await Make(client, "B", Div, root);

        await ShouldFail(await Post(client, "C", Div, root, "se"), 409, "CodeTaken", "Code");
        await ShouldFail(await Patch(client, b, new { Code = "Se" }), 409, "CodeTaken", "Code");
        await ShouldFail(await Post(client, "D", Br, a, "ACME"), 409, "CodeTaken", "Code");                    // the root's code too
        (await Patch(client, a, new { Code = "SE" })).StatusCode.ShouldBe(HttpStatusCode.OK);                  // own code
        (await Patch(client, a, new { Code = (string?)null })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Patch(client, b, new { Code = "se" })).StatusCode.ShouldBe(HttpStatusCode.OK);                  // free after the other cleared it
        await Make(client, "E", Div, root);                                                                    // units without a code never collide
        await Make(client, "F", Div, root);
    }

    // ---- delete ----

    [Fact]
    public async Task Delete_OnlyAUnitWithoutChildren_InactiveChildrenCount()
    {
        var (client, _, root) = await Company();
        var div = await Make(client, "D", Div, root);
        var child = await Make(client, "B", Br, div);
        (await Patch(client, child, new { IsActive = false })).StatusCode.ShouldBe(HttpStatusCode.OK);

        await ShouldFail(await Delete(client, div), 409, "HasChildren");
        (await Delete(client, child)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Delete(client, div)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await List(client)).Select(u => u.Id).ShouldBe([root]);
    }

    // ---- concurrency ----

    [Fact]
    public async Task Concurrent_FirstRootRequests_CreateExactlyOne()
    {
        var (client, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Post(client, $"Root {i}", Corp, null)));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        foreach (var r in responses.Where(r => r.StatusCode != HttpStatusCode.Created)) await ShouldFail(r, 409, "RootExists");
        (await List(client)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Concurrent_SameNameCreates_OneWins()
    {
        var (client, _, root) = await Company();
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Post(client, i % 2 == 0 ? "East" : "EAST", Div, root)));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        foreach (var r in responses.Where(r => r.StatusCode != HttpStatusCode.Created)) await ShouldFail(r, 409, "NameTaken");
    }

    [Fact]
    public async Task Concurrent_SameCodeCreates_OneWins()
    {
        var (client, _, root) = await Company();
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Post(client, "Unit " + i, Div, root, "same")));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        foreach (var r in responses.Where(r => r.StatusCode != HttpStatusCode.Created)) await ShouldFail(r, 409, "CodeTaken");
    }

    [Fact]
    public async Task Concurrent_MoveAndReLevel_NeverLeavesAChildAtOrAboveItsParent()
    {
        var (client, _, root) = await Company();
        for (var round = 0; round < 12; round++)
        {
            var p = await Make(client, "P" + round, Div, root);
            var q = await Make(client, "Q" + round, Reg, root);
            // Q under P is valid on its own; P becoming a Branch is valid on its own (it has no children yet). Together they are not.
            var results = await Task.WhenAll(Patch(client, q, new { ParentId = p }), Patch(client, p, new { LevelId = Br }));
            results.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1, round.ToString());

            var rows = await List(client);
            var byId = rows.ToDictionary(u => u.Id);
            foreach (var u in rows.Where(u => u.ParentId != null))
            {
                byId[u.ParentId!.Value].LevelId.ShouldBeLessThan(u.LevelId, $"round {round}: {u.Name}");
            }
        }
    }

    [Fact]
    public async Task Concurrent_DeleteParentAndCreateChild_NeverLeavesAnOrphan()
    {
        var (client, _, root) = await Company();
        for (var round = 0; round < 12; round++)
        {
            var div = await Make(client, "D" + round, Div, root);
            var results = await Task.WhenAll(Delete(client, div), Post(client, "B" + round, Br, div));
            var deleted = results[0].StatusCode == HttpStatusCode.NoContent;
            var created = results[1].StatusCode == HttpStatusCode.Created;
            (deleted ^ created).ShouldBeTrue($"round {round}: deleted={deleted} created={created}");
            if (!deleted) await ShouldFail(results[0], 409, "HasChildren");
            else await ShouldFail(results[1], 400, "ParentNotFound");
        }
        var rows = await List(client);
        var ids = rows.Select(u => u.Id).ToHashSet();
        rows.Where(u => u.ParentId != null).All(u => ids.Contains(u.ParentId!.Value)).ShouldBeTrue();
    }

    // ---- the database backstop (writes that bypass the service) ----

    private async Task<PostgresException> SqlFails(string sql)
    {
        try
        {
            await _fixture.QueryDbAsync(async db => await db.Database.ExecuteSqlRawAsync(sql));
        }
        catch (Exception ex)
        {
            for (Exception? e = ex; e != null; e = e.InnerException) if (e is PostgresException pg) return pg;
            throw;
        }
        throw new InvalidOperationException("The statement was accepted: " + sql);
    }

    [Fact]
    public async Task Database_RefusesWhatTheIndexesAndChecksForbid()
    {
        var (_, company, root) = await Company();
        var child = await _fixture.QueryDbAsync(async db =>
        {
            var u = new OrgUnit { CompanyId = company, ParentId = root, OrgUnitLevelId = Div, Name = "East", Code = "EA", IsActive = true };
            db.Add(u); await db.SaveChangesAsync(); return u.Id;
        });
        string Insert(int? parent, short level, string name, string? code) =>
            $"INSERT INTO org_unit (\"CompanyId\",\"ParentId\",\"OrgUnitLevelId\",\"Name\",\"Code\",\"IsActive\") VALUES ({company},{(parent?.ToString() ?? "NULL")},{level},'{name}',{(code == null ? "NULL" : $"'{code}'")},true)";

        var secondRoot = await SqlFails(Insert(null, Corp, "Second", null));
        secondRoot.ConstraintName.ShouldBe("UX_org_unit_root");
        OrgUnitsService.MapConstraint(secondRoot).ShouldBe(OrgOutcome.RootExists);

        var dupCode = await SqlFails(Insert(root, Div, "West", "EA"));
        dupCode.ConstraintName.ShouldBe("UX_org_unit_code");
        OrgUnitsService.MapConstraint(dupCode).ShouldBe(OrgOutcome.CodeTaken);

        var dupName = await SqlFails(Insert(root, Div, "EAST", null));
        dupName.ConstraintName.ShouldBe("UX_org_unit_sibling_name");
        OrgUnitsService.MapConstraint(dupName).ShouldBe(OrgOutcome.NameTaken);

        (await SqlFails(Insert(null, Div, "No parent", null))).ConstraintName.ShouldBe("CK_org_unit_root_is_corporate");
        (await SqlFails(Insert(root, Corp, "Corp child", null))).ConstraintName.ShouldBe("CK_org_unit_root_is_corporate");
        (await SqlFails($"UPDATE org_unit SET \"ParentId\" = \"Id\" WHERE \"Id\" = {child}")).ConstraintName.ShouldBe("CK_org_unit_not_own_parent");

        var fk = await SqlFails($"DELETE FROM org_unit WHERE \"Id\" = {root}");
        fk.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
        OrgUnitsService.MapConstraint(fk).ShouldBe(OrgOutcome.HasChildren);
        (await SqlFails(Insert(root, 9, "Bad level", null))).SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task Levels_AreSeeded()
    {
        var levels = await _fixture.QueryDbAsync(db => db.Set<OrgUnitLevel>().AsNoTracking().OrderBy(l => l.Id).Select(l => new { l.Id, l.Name }).ToListAsync());
        levels.Select(l => (l.Id, l.Name)).ShouldBe([((short)1, "Corporate"), ((short)2, "Division"), ((short)3, "Region"), ((short)4, "Branch")]);
    }
}
