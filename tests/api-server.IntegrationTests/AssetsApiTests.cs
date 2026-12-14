using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using db_model.Assets;
using db_model.Companies;
using db_model.Gps;
using db_model.OrgStructure;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>/api/assets: scoping, validation, link rules (device, branch, driver), uniqueness, patch semantics, concurrency, the DB backstop, and the unit interplay.</summary>
[Collection(ApiCollection.Name)]
public sealed class AssetsApiTests : IAsyncLifetime
{
    private const string Url = "/api/assets";
    private readonly ApiFixture _fixture;
    private int _seq;
    public AssetsApiTests(ApiFixture fixture) => _fixture = fixture;
    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task ShouldFail(HttpResponseMessage r, int status, string code, string? field = null)
    {
        var body = await Json(r);
        ((int)r.StatusCode).ShouldBe(status, body.ToString());
        (body.TryGetProperty("code", out var c) ? c.GetString() : null).ShouldBe(code, body.ToString());
        if (field != null) body.GetProperty("errors").TryGetProperty(field, out _).ShouldBeTrue(body.ToString());
    }

    private static Task<HttpResponseMessage> Post(HttpClient c, object body) => c.PostAsJsonAsync(Url, body);
    private static Task<HttpResponseMessage> Patch(HttpClient c, int id, object body) => c.PatchAsync($"{Url}/{id}", JsonContent.Create(body));
    private static object Body(string code, int? unit = null, int? device = null, int? driver = null, short status = 1)
        => new { AssetCode = code, AssetTypeId = 1, StatusId = status, OwnershipId = 1, OrgUnitId = unit, GpsDeviceId = device, DriverUserId = driver };

    private static async Task<int> Create(HttpClient c, string code, int? unit = null, int? device = null, int? driver = null, short status = 1)
    {
        var r = await Post(c, Body(code, unit, device, driver, status));
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await Json(r)).GetProperty("Id").GetInt32();
    }

    private static async Task<int> Unit(HttpClient c, string name, short level, int? parent)
    {
        var r = await c.PostAsJsonAsync("/api/org/units", new { Name = name, LevelId = level, ParentId = parent });
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await Json(r)).GetProperty("Id").GetInt32();
    }

    private async Task<int> Device(int companyId, string serial, short status = GpsDeviceStatus.Active)
        => await _fixture.QueryDbAsync(async db =>
        {
            var d = new GpsDevice { SerialNumber = serial, Name = serial, CompanyId = companyId, ProviderId = GpsDeviceProvider.Geotab, StatusId = status };
            db.Set<GpsDevice>().Add(d);
            await db.SaveChangesAsync();
            return d.Id;
        });

    private async Task<int> NewUser(int companyId, short member = User2CompanyStatus.Active)
    {
        var n = Interlocked.Increment(ref _seq);
        return await _fixture.QueryDbAsync(async db =>
        {
            var u = new User { CompanyId = companyId, UserName = $"asset{n}@example.test", DisplayName = $"Driver {n}", FirstName = "T", Email = $"asset{n}@example.test", StatusId = UserStatus.Active };
            db.Set<User>().Add(u);
            await db.SaveChangesAsync();
            var roleId = await db.Set<PermissionRole>().Select(r => r.Id).FirstAsync();
            db.Set<User2Company>().Add(new User2Company { CompanyId = companyId, UserId = u.Id, PermissionRoleId = roleId, StatusId = member, JoinTypeId = 1, JoinedDate = DateTime.UtcNow });
            await db.SaveChangesAsync();
            return u.Id;
        });
    }

    private sealed record Org(HttpClient Client, int Company, int Root, int Branch, int Branch2, int Region);

    private async Task<Org> Company()
    {
        var (c, company) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var root = await Unit(c, "Acme", OrgUnitLevel.Corporate, null);
        var reg = await Unit(c, "East", OrgUnitLevel.Region, root);
        var b1 = await Unit(c, "Tampa", OrgUnitLevel.Branch, reg);
        var b2 = await Unit(c, "Brandon", OrgUnitLevel.Branch, reg);
        return new Org(c, company, root, b1, b2, reg);
    }

    [Fact]
    public async Task WithoutToken_Returns401()
    {
        var c = _fixture.CreateClient();
        (await c.GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await c.GetAsync($"{Url}/1")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Post(c, Body("x"))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Patch(c, 1, new { Make = "x" })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Create_Minimal_Is201_WithLocation_AndTrimmedCode()
    {
        var o = await Company();
        var r = await Post(o.Client, Body("  T-1  "));
        r.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await Json(r);
        body.GetProperty("AssetCode").GetString().ShouldBe("T-1");
        r.Headers.Location!.ToString().ShouldEndWith($"/api/assets/{body.GetProperty("Id").GetInt32()}");
        body.GetProperty("Accessories").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Create_Full_RoundTripsFieldsAndAccessories()
    {
        var o = await Company();
        var dev = await Device(o.Company, "D1");
        var drv = await NewUser(o.Company);
        var r = await Post(o.Client, new
        {
            AssetCode = "F-1", AssetTypeId = 1, StatusId = 2, OwnershipId = 2, OrgUnitId = o.Branch, GpsDeviceId = dev, DriverUserId = drv,
            Year = 2021, Make = " Ford ", Model = "F-150", Vin = "1FTFW1E50MFA00001", Plate = "ABC123", PlateState = "FL", VehicleClass = 3,
            AcquisitionCost = 41999.99m, AcquisitionDate = "2021-03-04", StartingMeters = 1234.5, FuelCapacityLitres = 98.4, WheelSizeInches = 18.0,
            PrimaryMeterKindId = 1, TurnoverKindId = 2, Accessories = new[] { "Ladder", "ladder", "Cones" }, Notes = "n",
        });
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        var id = (await Json(r)).GetProperty("Id").GetInt32();
        var got = await Json(await o.Client.GetAsync($"{Url}/{id}"));
        got.GetProperty("Make").GetString().ShouldBe("Ford");
        got.GetProperty("PlateState").GetString().ShouldBe("FL");
        got.GetProperty("OrgUnitName").GetString().ShouldBe("Tampa");
        got.GetProperty("GpsDeviceId").GetInt32().ShouldBe(dev);
        got.GetProperty("DriverIsActive").GetBoolean().ShouldBeTrue();
        got.GetProperty("StartingMeters").GetDouble().ShouldBe(1234.5);
        got.GetProperty("AcquisitionCost").GetDecimal().ShouldBe(41999.99m);
        got.GetProperty("Accessories").EnumerateArray().Select(x => x.GetString()).ShouldBe(["Ladder", "Cones"]);
    }

    [Fact]
    public async Task Create_ValidationErrors_Are400_WithFieldNames()
    {
        var o = await Company();
        await ShouldFail(await Post(o.Client, Body("  ")), 400, "ValidationFailed", "AssetCode");
        await ShouldFail(await Post(o.Client, new { AssetCode = "v1", AssetTypeId = 1, Year = 1800 }), 400, "ValidationFailed", "Year");
        await ShouldFail(await Post(o.Client, new { AssetCode = "v2", AssetTypeId = 1, PlateState = "FLA" }), 400, "ValidationFailed", "PlateState");
        await ShouldFail(await Post(o.Client, new { AssetCode = "v3", AssetTypeId = 1, VehicleClass = 9 }), 400, "ValidationFailed", "VehicleClass");
        await ShouldFail(await Post(o.Client, new { AssetCode = "v4", AssetTypeId = 1, StartingMeters = -1 }), 400, "ValidationFailed", "StartingMeters");
        await ShouldFail(await Post(o.Client, new { AssetCode = "v5", AssetTypeId = 99 }), 400, "ValidationFailed");
        await ShouldFail(await Post(o.Client, new { AssetCode = new string('x', 51), AssetTypeId = 1 }), 400, "ValidationFailed", "AssetCode");
        (await o.Client.GetFromJsonAsync<JsonElement>(Url)).GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Create_LinkChecks_AreOrdered_DeviceBranchDriver_Then409s()
    {
        var o = await Company();
        // all three bad: the device comes first
        await ShouldFail(await Post(o.Client, Body("o1", unit: 9999, device: 9999, driver: 9999)), 400, "GpsDeviceNotFound", "GpsDeviceId");
        var dev = await Device(o.Company, "D1");
        await ShouldFail(await Post(o.Client, Body("o2", unit: 9999, device: dev, driver: 9999)), 400, "OrgUnitNotFound", "OrgUnitId");
        await ShouldFail(await Post(o.Client, Body("o3", unit: o.Branch, device: dev, driver: 9999)), 400, "UserNotMember", "DriverUserId");
        // a 400 wins over a 409: code taken but the device is bad
        await Create(o.Client, "dup");
        await ShouldFail(await Post(o.Client, Body("dup", device: 9999)), 400, "GpsDeviceNotFound");
        await ShouldFail(await Post(o.Client, Body("dup")), 409, "AssetCodeTaken", "AssetCode");
    }

    [Fact]
    public async Task Create_BranchRules_NotBranch_Inactive()
    {
        var o = await Company();
        await ShouldFail(await Post(o.Client, Body("b1", unit: o.Region)), 400, "OrgUnitNotBranch", "OrgUnitId");
        await ShouldFail(await Post(o.Client, Body("b2", unit: o.Root)), 400, "OrgUnitNotBranch", "OrgUnitId");
        var off = await o.Client.PatchAsync($"/api/org/units/{o.Branch2}", JsonContent.Create(new { IsActive = false }));
        off.StatusCode.ShouldBe(HttpStatusCode.OK, await off.Content.ReadAsStringAsync());
        await ShouldFail(await Post(o.Client, Body("b3", unit: o.Branch2)), 400, "OrgUnitInactive", "OrgUnitId");
    }

    [Fact]
    public async Task Create_Device_OtherCompanyArchivedAndLoggedOut_Rules()
    {
        var o = await Company();
        var other = await Company();
        var foreign = await Device(other.Company, "F1");
        await ShouldFail(await Post(o.Client, Body("d1", device: foreign)), 400, "GpsDeviceNotFound");
        var archived = await Device(o.Company, "A1", GpsDeviceStatus.Inactive);
        await ShouldFail(await Post(o.Client, Body("d2", device: archived)), 400, "GpsDeviceNotFound");
        var loggedOut = await Device(o.Company, "L1", GpsDeviceStatus.MobileLogOutInactive);
        await Create(o.Client, "d3", device: loggedOut);
    }

    [Fact]
    public async Task Create_Driver_MustBeActiveMemberOfTheCompany()
    {
        var o = await Company();
        var other = await Company();
        await ShouldFail(await Post(o.Client, Body("u1", driver: await NewUser(other.Company))), 400, "UserNotMember", "DriverUserId");
        await ShouldFail(await Post(o.Client, Body("u2", driver: await NewUser(o.Company, User2CompanyStatus.Left))), 400, "UserNotMember");
        await Create(o.Client, "u3", driver: await NewUser(o.Company));
    }

    [Fact]
    public async Task Create_CodeIsUniquePerCompany_CaseInsensitive_AndFreeInAnotherCompany()
    {
        var o = await Company();
        var other = await Company();
        await Create(o.Client, "Truck-1");
        await ShouldFail(await Post(o.Client, Body("TRUCK-1")), 409, "AssetCodeTaken", "AssetCode");
        await ShouldFail(await Post(o.Client, Body(" truck-1 ")), 409, "AssetCodeTaken");
        await Create(other.Client, "Truck-1");
    }

    [Fact]
    public async Task Create_DeviceHeldByAnotherAsset_Is409_AndSoldAssetsStillHoldIt()
    {
        var o = await Company();
        var dev = await Device(o.Company, "D1");
        var first = await Create(o.Client, "a1", device: dev);
        await ShouldFail(await Post(o.Client, Body("a2", device: dev)), 409, "GpsDeviceTaken", "GpsDeviceId");
        (await Patch(o.Client, first, new { StatusId = 4 })).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldFail(await Post(o.Client, Body("a3", device: dev)), 409, "GpsDeviceTaken");
        (await Patch(o.Client, first, new { GpsDeviceId = (int?)null })).StatusCode.ShouldBe(HttpStatusCode.OK);
        await Create(o.Client, "a4", device: dev);
    }

    [Fact]
    public async Task DirectSql_SecondAssetOnSameDevice_IsRefusedByTheIndex()
    {
        var o = await Company();
        var dev = await Device(o.Company, "D1");
        await Create(o.Client, "a1", device: dev);
        var ex = await Should.ThrowAsync<Exception>(() => _fixture.QueryDbAsync(db => db.Database.ExecuteSqlRawAsync(
            $"insert into asset_company_asset (\"CompanyId\",\"AssetCode\",\"AssetTypeId\",\"StatusId\",\"OwnershipId\",\"GpsDeviceId\",\"CreationDate\") values ({o.Company},'zz',1,1,1,{dev},now())")));
        (ex.GetBaseException() as PostgresException)?.ConstraintName.ShouldBe("UX_asset_company_asset_gps_device");
    }

    [Fact]
    public async Task Get_And_List_AreScopedToTheCompany_NewestFirst_SoldIncluded()
    {
        var o = await Company();
        var other = await Company();
        var a = await Create(o.Client, "a", status: 1);
        var b = await Create(o.Client, "b", status: 4);
        var foreign = await Create(other.Client, "c");
        var list = await o.Client.GetFromJsonAsync<JsonElement>(Url);
        list.EnumerateArray().Select(x => x.GetProperty("Id").GetInt32()).ShouldBe([b, a]);
        (await o.Client.GetAsync($"{Url}/{foreign}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await ShouldFail(await o.Client.GetAsync($"{Url}/{foreign}"), 404, "AssetNotFound");
        await ShouldFail(await Patch(o.Client, foreign, new { Make = "x" }), 404, "AssetNotFound");
        (await o.Client.GetAsync($"{Url}/999999")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task List_CarriesBranchDeviceAndDriverNames()
    {
        var o = await Company();
        var dev = await Device(o.Company, "SER-9");
        var drv = await NewUser(o.Company);
        await Create(o.Client, "n1", unit: o.Branch2, device: dev, driver: drv);
        var row = (await o.Client.GetFromJsonAsync<JsonElement>(Url))[0];
        row.GetProperty("OrgUnitName").GetString().ShouldBe("Brandon");
        row.GetProperty("GpsDeviceSerial").GetString().ShouldBe("SER-9");
        row.GetProperty("DriverName").GetString().ShouldStartWith("Driver");
        row.GetProperty("DriverIsActive").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Patch_OnlySentFieldsChange_NullClears_AndEmptyBodyIsOk()
    {
        var o = await Company();
        var id = await Create(o.Client, "p1", unit: o.Branch);
        var r = await Patch(o.Client, id, new { Make = "Ram", Notes = "x" });
        r.StatusCode.ShouldBe(HttpStatusCode.OK);
        var j = await Json(r);
        j.GetProperty("Make").GetString().ShouldBe("Ram");
        j.GetProperty("OrgUnitId").GetInt32().ShouldBe(o.Branch);
        j = await Json(await Patch(o.Client, id, new { Make = (string?)null, OrgUnitId = (int?)null }));
        j.TryGetProperty("Make", out _).ShouldBeFalse(); // nulls are omitted
        j.TryGetProperty("OrgUnitId", out _).ShouldBeFalse();
        j.GetProperty("Notes").GetString().ShouldBe("x");
        (await Patch(o.Client, id, new { })).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Patch_NullForARequiredField_Is400()
    {
        var o = await Company();
        var id = await Create(o.Client, "p2");
        (await Patch(o.Client, id, new { StatusId = (short?)null })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Patch(o.Client, id, new { AssetCode = (string?)null })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Patch(o.Client, id, new { AssetTypeId = 99 })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Patch_Code_ConflictAndSelfRename()
    {
        var o = await Company();
        var a = await Create(o.Client, "A");
        await Create(o.Client, "B");
        await ShouldFail(await Patch(o.Client, a, new { AssetCode = "b" }), 409, "AssetCodeTaken", "AssetCode");
        (await Patch(o.Client, a, new { AssetCode = "a" })).StatusCode.ShouldBe(HttpStatusCode.OK); // case-only change of its own code
    }

    [Fact]
    public async Task Patch_Device_MoveBetweenAssets_And_Taken()
    {
        var o = await Company();
        var dev = await Device(o.Company, "D1");
        var a = await Create(o.Client, "A", device: dev);
        var b = await Create(o.Client, "B");
        await ShouldFail(await Patch(o.Client, b, new { GpsDeviceId = dev }), 409, "GpsDeviceTaken", "GpsDeviceId");
        (await Patch(o.Client, a, new { GpsDeviceId = dev })).StatusCode.ShouldBe(HttpStatusCode.OK); // unchanged: no check
        await ShouldFail(await Patch(o.Client, b, new { GpsDeviceId = 9999 }), 400, "GpsDeviceNotFound");
    }

    [Fact]
    public async Task Patch_UnchangedLinks_AreNotRechecked_ButNewOnesAre()
    {
        var o = await Company();
        var dev = await Device(o.Company, "D1");
        var drv = await NewUser(o.Company);
        var id = await Create(o.Client, "k1", unit: o.Branch2, device: dev, driver: drv);
        // the branch goes inactive, the device is archived, the driver leaves: an unchanged link may stay
        (await o.Client.PatchAsync($"/api/org/units/{o.Branch2}", JsonContent.Create(new { IsActive = false }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await _fixture.QueryDbAsync(db => db.Database.ExecuteSqlRawAsync($"update gps_device set \"StatusId\"={GpsDeviceStatus.Inactive} where \"Id\"={dev}; update user2company set \"StatusId\"={User2CompanyStatus.Left} where \"UserId\"={drv}"));
        var r = await Patch(o.Client, id, new { OrgUnitId = o.Branch2, GpsDeviceId = dev, DriverUserId = drv, Make = "Kept" });
        r.StatusCode.ShouldBe(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        // but a different inactive branch is refused
        (await o.Client.PatchAsync($"/api/org/units/{o.Branch}", JsonContent.Create(new { IsActive = false }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldFail(await Patch(o.Client, id, new { OrgUnitId = o.Branch }), 400, "OrgUnitInactive", "OrgUnitId");
        await ShouldFail(await Patch(o.Client, id, new { OrgUnitId = o.Region }), 400, "OrgUnitNotBranch");
    }

    [Fact]
    public async Task Patch_Accessories_ReplaceByDiff()
    {
        var o = await Company();
        var id = (await Json(await Post(o.Client, new { AssetCode = "acc", AssetTypeId = 1, Accessories = new[] { "A", "B", "C" } }))).GetProperty("Id").GetInt32();
        var j = await Json(await Patch(o.Client, id, new { Accessories = new[] { "b", "D" } }));
        j.GetProperty("Accessories").EnumerateArray().Select(x => x.GetString()).OrderBy(x => x).ShouldBe(["B", "D"]);
        j = await Json(await Patch(o.Client, id, new { Accessories = Array.Empty<string>() }));
        j.GetProperty("Accessories").GetArrayLength().ShouldBe(0);
        j = await Json(await Patch(o.Client, id, new { Make = "x" }));
        j.GetProperty("Accessories").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Concurrent_CreatesWithSameCode_OneWins()
    {
        var o = await Company();
        for (var round = 0; round < 5; round++)
        {
            var rs = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Post(o.Client, Body($"race{round}"))));
            rs.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
            foreach (var r in rs.Where(r => r.StatusCode != HttpStatusCode.Created)) await ShouldFail(r, 409, "AssetCodeTaken");
        }
    }

    [Fact]
    public async Task Concurrent_CreatesWithSameDevice_OneWins()
    {
        var o = await Company();
        for (var round = 0; round < 5; round++)
        {
            var dev = await Device(o.Company, $"RD{round}");
            var rs = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Post(o.Client, Body($"rd{round}-{i}", device: dev))));
            rs.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
            foreach (var r in rs.Where(r => r.StatusCode != HttpStatusCode.Created)) await ShouldFail(r, 409, "GpsDeviceTaken");
        }
    }

    [Fact]
    public async Task Concurrent_BranchAssignmentAndUnitDelete_NeverLeaveAnAssetOnAMissingUnit()
    {
        var o = await Company();
        for (var round = 0; round < 6; round++)
        {
            var unit = await Unit(o.Client, $"Temp{round}", OrgUnitLevel.Branch, o.Region);
            var create = Post(o.Client, Body($"cr{round}", unit: unit));
            var delete = o.Client.DeleteAsync($"/api/org/units/{unit}");
            var rs = await Task.WhenAll(create, delete);
            var created = rs[0].StatusCode == HttpStatusCode.Created;
            var deleted = rs[1].StatusCode is HttpStatusCode.NoContent or HttpStatusCode.OK;
            (created && deleted).ShouldBeFalse($"round {round}: both succeeded");
            if (created) await ShouldFail(rs[1], 409, "HasAssets");
            else await ShouldFail(rs[0], 400, "OrgUnitNotFound");
        }
    }

    [Fact]
    public async Task Units_HasAssets_ListFlag_DeleteRefused_AndLevelChangeRefused()
    {
        var o = await Company();
        var spare = await Unit(o.Client, "Spare", OrgUnitLevel.Branch, o.Root);
        await Create(o.Client, "u1", unit: spare);
        var units = await o.Client.GetFromJsonAsync<JsonElement>("/api/org/units");
        units.EnumerateArray().Single(u => u.GetProperty("Id").GetInt32() == spare).GetProperty("HasAssets").GetBoolean().ShouldBeTrue();
        units.EnumerateArray().Single(u => u.GetProperty("Id").GetInt32() == o.Branch).GetProperty("HasAssets").GetBoolean().ShouldBeFalse();
        await ShouldFail(await o.Client.DeleteAsync($"/api/org/units/{spare}"), 409, "HasAssets");
        await ShouldFail(await o.Client.PatchAsync($"/api/org/units/{spare}", JsonContent.Create(new { LevelId = OrgUnitLevel.Region })), 409, "AssetsNeedBranch", "LevelId");
        // after the asset moves away the unit can be deleted
        var asset = (await o.Client.GetFromJsonAsync<JsonElement>(Url))[0].GetProperty("Id").GetInt32();
        (await Patch(o.Client, asset, new { OrgUnitId = o.Branch })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await o.Client.DeleteAsync($"/api/org/units/{spare}")).IsSuccessStatusCode.ShouldBeTrue();
    }

    [Fact]
    public async Task Sold_AssetsCountForHasAssets()
    {
        var o = await Company();
        var spare = await Unit(o.Client, "Spare", OrgUnitLevel.Branch, o.Region);
        await Create(o.Client, "s1", unit: spare, status: 4);
        await ShouldFail(await o.Client.DeleteAsync($"/api/org/units/{spare}"), 409, "HasAssets");
    }
}
