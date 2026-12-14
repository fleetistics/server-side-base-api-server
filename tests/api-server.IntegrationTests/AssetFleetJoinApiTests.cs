using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using db_model.Gps;
using db_model.Map;
using db_model.OrgStructure;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>The asset and branch fields on /api/fleet/devices and /api/fleet/fuel, and the fuel "branch" filter.</summary>
[Collection(ApiCollection.Name)]
public sealed class AssetFleetJoinApiTests : IAsyncLifetime
{
    private static readonly DateTime Day = new(2026, 10, 28, 0, 0, 0, DateTimeKind.Utc);
    private readonly ApiFixture _fixture;
    public AssetFleetJoinApiTests(ApiFixture fixture) => _fixture = fixture;
    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static long Unix(DateTime utc) => new DateTimeOffset(utc).ToUnixTimeSeconds();

    private async Task<int> Device(int companyId, string serial)
        => await _fixture.QueryDbAsync(async db =>
        {
            var d = new GpsDevice { SerialNumber = serial, Name = serial, CompanyId = companyId, ProviderId = GpsDeviceProvider.Geotab, StatusId = GpsDeviceStatus.Active };
            db.Set<GpsDevice>().Add(d);
            await db.SaveChangesAsync();
            db.Set<GpsDeviceHourlyTotal>().Add(new GpsDeviceHourlyTotal { GpsDeviceId = d.Id, HourUtc = Day.AddHours(1), Odometer = 1000, EngineHours = 10, FuelTotal = 5, FuelIdleTotal = 1 });
            db.Set<GpsDeviceHourlyTotal>().Add(new GpsDeviceHourlyTotal { GpsDeviceId = d.Id, HourUtc = Day.AddHours(5), Odometer = 2000, EngineHours = 20, FuelTotal = 15, FuelIdleTotal = 2 });
            await db.SaveChangesAsync();
            return d.Id;
        });

    private static async Task<int> Unit(HttpClient c, string name, short level, int? parent)
    {
        var r = await c.PostAsJsonAsync("/api/org/units", new { Name = name, LevelId = level, ParentId = parent });
        r.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("Id").GetInt32();
    }

    private static async Task Asset(HttpClient c, string code, int? unit, int? device, short? year = null, string? make = null, string? model = null)
    {
        var r = await c.PostAsJsonAsync("/api/assets", new { AssetCode = code, AssetTypeId = 1, OrgUnitId = unit, GpsDeviceId = device, Year = year, Make = make, Model = model });
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
    }

    private static Task<JsonElement> Fuel(HttpClient c, string? branch = null) => Get(c, $"/api/fleet/fuel?from={Unix(Day)}&to={Unix(Day.AddDays(1))}&bucketDays=1" + (branch == null ? "" : $"&branch={branch}"));
    private static async Task<JsonElement> Get(HttpClient c, string url)
    {
        var r = await c.GetAsync(url);
        r.StatusCode.ShouldBe(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task FleetDevices_CarryAssetAndBranch_AndOnlyTheirOwnCompanys()
    {
        var (c, company) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var root = await Unit(c, "Acme", OrgUnitLevel.Corporate, null);
        var br = await Unit(c, "Tampa", OrgUnitLevel.Branch, root);
        var d1 = await Device(company, "D1");
        var d2 = await Device(company, "D2");
        await Asset(c, "T-1", br, d1, 2020, "Ford", "F-150");
        var list = await Get(c, "/api/fleet/devices");
        var one = list.EnumerateArray().Single(x => x.GetProperty("Id").GetInt32() == d1);
        one.GetProperty("AssetCode").GetString().ShouldBe("T-1");
        one.GetProperty("AssetName").GetString().ShouldBe("2020 Ford F-150");
        one.GetProperty("OrgUnitName").GetString().ShouldBe("Tampa");
        var two = list.EnumerateArray().Single(x => x.GetProperty("Id").GetInt32() == d2);
        two.TryGetProperty("AssetCode", out _).ShouldBeFalse();
        two.TryGetProperty("OrgUnitId", out _).ShouldBeFalse();
        (await Get(c, $"/api/fleet/devices/{d1}")).GetProperty("AssetCode").GetString().ShouldBe("T-1");
    }

    [Fact]
    public async Task FleetDevices_AssetWithoutBranch_ShowsAssetButNoBranch()
    {
        var (c, company) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var d = await Device(company, "D1");
        await Asset(c, "NB-1", null, d);
        var one = (await Get(c, "/api/fleet/devices")).EnumerateArray().Single();
        one.GetProperty("AssetCode").GetString().ShouldBe("NB-1");
        one.TryGetProperty("OrgUnitName", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Fuel_BranchFilter_LimitsDevicesTotalsAndBuckets()
    {
        var (c, company) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var root = await Unit(c, "Acme", OrgUnitLevel.Corporate, null);
        var b1 = await Unit(c, "Tampa", OrgUnitLevel.Branch, root);
        var b2 = await Unit(c, "Brandon", OrgUnitLevel.Branch, root);
        var d1 = await Device(company, "D1");
        var d2 = await Device(company, "D2");
        var d3 = await Device(company, "D3");
        var d4 = await Device(company, "D4");
        await Asset(c, "A1", b1, d1);
        await Asset(c, "A2", b2, d2);
        await Asset(c, "A3", null, d3); // asset without a branch
        // d4 has no asset at all

        var all = await Fuel(c);
        all.GetProperty("Devices").GetArrayLength().ShouldBe(4);
        all.GetProperty("Totals").GetProperty("DeviceCount").GetInt32().ShouldBe(4);

        var tampa = await Fuel(c, b1.ToString());
        tampa.GetProperty("Devices").EnumerateArray().Select(x => x.GetProperty("DeviceId").GetInt32()).ShouldBe([d1]);
        tampa.GetProperty("Totals").GetProperty("DeviceCount").GetInt32().ShouldBe(1);
        tampa.GetProperty("Totals").GetProperty("FuelLitres").GetDouble().ShouldBe(all.GetProperty("Totals").GetProperty("FuelLitres").GetDouble() / 4, 1e-6);
        tampa.GetProperty("Devices")[0].GetProperty("OrgUnitName").GetString().ShouldBe("Tampa");

        var none = await Fuel(c, "none");
        none.GetProperty("Devices").EnumerateArray().Select(x => x.GetProperty("DeviceId").GetInt32()).OrderBy(x => x).ShouldBe(new[] { d3, d4 }.OrderBy(x => x));
        none.GetProperty("Totals").GetProperty("DeviceCount").GetInt32().ShouldBe(2);

        (await Fuel(c, "")).GetProperty("Devices").GetArrayLength().ShouldBe(4);
        var empty = await Fuel(c, "999999"); // a unit with no devices: empty, not an error
        empty.GetProperty("Devices").GetArrayLength().ShouldBe(0);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-3")]
    [InlineData("0")]
    public async Task Fuel_InvalidBranch_Is400_WithCode(string branch)
    {
        var (c, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var r = await c.GetAsync($"/api/fleet/fuel?from={Unix(Day)}&to={Unix(Day.AddDays(1))}&bucketDays=1&branch={branch}");
        r.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().ShouldBe("FleetFuelBranchInvalid");
    }

    [Fact]
    public async Task Fuel_BranchOfAnotherCompany_MatchesNothing()
    {
        var (a, ca) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var (b, cb) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var rootB = await Unit(b, "B", OrgUnitLevel.Corporate, null);
        var brB = await Unit(b, "BB", OrgUnitLevel.Branch, rootB);
        await Asset(b, "X", brB, await Device(cb, "XB"));
        await Device(ca, "A1");
        (await Fuel(a, brB.ToString())).GetProperty("Devices").GetArrayLength().ShouldBe(0);
    }
}
