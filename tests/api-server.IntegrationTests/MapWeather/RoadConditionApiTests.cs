using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using api_server.MapWeather;
using db_model.Companies;
using db_model.Gps;
using db_model.Map;
using db_model.UserManagement;
using mf.aiApi.mainDatabase.DatabaseContext;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using Shouldly;

namespace api_server.IntegrationTests.MapWeather;

/// <summary>GET /api/map-weather/road (spec section 4.5 and 9.4): the caller's company only, the privacy rules, the 403/410, and the provider traffic. Fake road source, real database.</summary>
[Collection(ApiCollection.Name)]
public sealed class RoadConditionApiTests : IAsyncLifetime
{
    private const string Url = "/api/map-weather/road";
    private readonly ApiFixture _fixture;

    public RoadConditionApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private (WebApplicationFactory<Program> Host, FakeRoadSource Source) StartHost(Action<IServiceCollection>? configure = null, string? roadKey = MapWeatherTestKit.FakeRoadKey, Dictionary<string, string>? settings = null)
    {
        var source = new FakeRoadSource();
        var host = MapWeatherTestKit.Host(_fixture, services =>
        {
            services.Replace<IRoadConditionSource>(source);
            configure?.Invoke(services);
        }, roadKey: roadKey, settings: settings);
        return (host, source);
    }

    [Fact]
    public async Task OnlyTheCallersCompanyAppears_WithTheStateAndPositionAsked()
    {
        var (host, source) = StartHost();
        using var _h = host;
        var mine = await CreateCompanyAsync();
        var other = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, mine);
        var truck = await CreateFleetDeviceAsync(mine, "Truck");
        var theirs = await CreateFleetDeviceAsync(other, "Theirs");
        await UpsertStateAsync(truck, mine, -87.63, 41.88);
        await UpsertStateAsync(theirs, other, -79.38, 43.65);

        var response = await client.GetAsync(Url);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var road = await ReadAsync(response);
        var item = road.Items.ShouldHaveSingleItem();
        item.DeviceId.ShouldBe(truck);
        item.Latitude.ShouldBe(41.88, 1e-9);
        item.Longitude.ShouldBe(-87.63, 1e-9);
        item.RoadState.ShouldBe(16);
        item.RoadTempC.ShouldBe(-3.5);
        item.AirTempC.ShouldBe(1.25);
        item.PrecipitationMmH.ShouldBe(0.4);
        item.WindMs.ShouldBe(5.5);
        item.Alerts.ShouldHaveSingleItem().Level.ShouldBe(3);
        source.AllPoints.Select(p => p.Key).ShouldBe([truck]);   // the other company's device was never asked about
    }

    [Fact]
    public async Task AHiddenDevice_ByItsOwnOrItsUsersPrivacyRow_NeverAppearsAndIsNeverAskedAbout()
    {
        var (host, source) = StartHost();
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        var anna = await CreateUserAsync(companyId, "Anna");
        var open = await CreateFleetDeviceAsync(companyId, "Open");
        var secretTruck = await CreateFleetDeviceAsync(companyId, "Secret truck");
        var annasPhone = await CreatePhoneAsync(anna, companyId);
        var bob = await CreateUserAsync(companyId, "Bob");
        var bobsPhone = await CreatePhoneAsync(bob, companyId);
        foreach (var (id, lon) in new[] { (open, -87.6), (secretTruck, -87.5), (annasPhone, -87.4), (bobsPhone, -87.3) }) await UpsertStateAsync(id, companyId, lon, 41.8);
        await SetDevicePrivacyAsync(secretTruck, 1);
        await SetUserPrivacyAsync(anna, 1);

        var road = await ReadAsync(await client.GetAsync(Url));

        road.Items.Select(i => i.DeviceId).Order().ToList().ShouldBe(new[] { open, bobsPhone }.Order().ToList());
        source.AllPoints.Select(p => p.Key).Order().ToList().ShouldBe(new[] { open, bobsPhone }.Order().ToList());
        source.AllPoints.ShouldNotContain(p => p.Longitude == -87.5 || p.Longitude == -87.4);   // their positions never left the server
    }

    [Fact]
    public async Task AnInvisibleOrInactiveDeviceOrOneWithoutAPositionIsLeftOut()
    {
        var (host, _) = StartHost();
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        var shown = await CreateFleetDeviceAsync(companyId, "Shown");
        var invisible = await CreateFleetDeviceAsync(companyId, "Invisible");
        var inactive = await CreateFleetDeviceAsync(companyId, "Inactive");
        await CreateFleetDeviceAsync(companyId, "No position");
        await UpsertStateAsync(shown, companyId, -87.6, 41.8);
        await UpsertStateAsync(invisible, companyId, -87.5, 41.8, GpsDeviceMapStatus.Invisible);
        await UpsertStateAsync(inactive, companyId, -87.4, 41.8);
        await _fixture.QueryDbAsync(db => db.Set<GpsDevice>().Where(d => d.Id == inactive).ExecuteUpdateAsync(s => s.SetProperty(d => d.StatusId, GpsDeviceStatus.Inactive)));

        var road = await ReadAsync(await client.GetAsync(Url));

        road.Items.Select(i => i.DeviceId).ShouldBe([shown]);
    }

    [Fact]
    public async Task ASecondCallWithinTheRefreshTimeMakesNoProviderCall()
    {
        var (host, source) = StartHost();
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        var truck = await CreateFleetDeviceAsync(companyId, "Truck");
        await UpsertStateAsync(truck, companyId, -87.6, 41.8);

        await client.GetAsync(Url);
        var second = await ReadAsync(await client.GetAsync(Url));

        second.Items.Count.ShouldBe(1);
        source.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task ADeviceThatMovedMoreThanTheLimitIsAskedAgain()
    {
        var (host, source) = StartHost();
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        var truck = await CreateFleetDeviceAsync(companyId, "Truck");
        await UpsertStateAsync(truck, companyId, -87.60, 41.80);
        await client.GetAsync(Url);

        await MoveStateAsync(truck, -87.60, 41.90);   // 11 km
        var road = await ReadAsync(await client.GetAsync(Url));

        source.Calls.ShouldBe(2);
        road.Items.Single().Latitude.ShouldBe(41.90, 1e-9);
    }

    [Fact]
    public async Task BatchesFollowTheConfiguredSize_AndAFailingBatchLeavesOnlyItsDevicesOut()
    {
        var (host, source) = StartHost(settings: new() { ["MapWeather:RoadBatchSize"] = "2" });
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        var ids = new List<int>();
        for (var i = 0; i < 5; i++)
        {
            var id = await CreateFleetDeviceAsync(companyId, "Truck " + i);
            await UpsertStateAsync(id, companyId, -87.6 + i * 0.001, 41.8);
            ids.Add(id);
        }
        ids.Sort();
        // The batches are cut in device-id order: [0,1] [2,3] [4]. The second one fails.
        source.FailWhen = batch => batch.Any(p => p.Key == ids[2]);

        var road = await ReadAsync(await client.GetAsync(Url));

        source.Batches.Select(b => b.Count).OrderDescending().ToList().ShouldBe([2, 2, 1]);
        road.Items.Select(i => i.DeviceId).Order().ToList().ShouldBe(new[] { ids[0], ids[1], ids[4] });
    }

    [Fact]
    public async Task ANonMemberCallerGets403_AndANonAccountOrInactiveCompanyGets410()
    {
        var (host, source) = StartHost();
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (outsider, _) = await ClientForAsync(host, companyId, moveCaller: false);   // the token names the company, the user is in the public one

        var forbidden = await outsider.GetAsync(Url);
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var mission = await CreateCompanyAsync(kind: CompanyKind.SingleMissionHolder);
        var inactive = await CreateCompanyAsync(status: CompanyStatus.Suspended);
        foreach (var id in new[] { CompanyConsts.PublicCompanyId, mission, inactive, 999_999 })
        {
            var (client, _) = await ClientForAsync(host, id, moveCaller: id != 999_999);
            (await client.GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Gone, $"company {id}");
        }
        source.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task AMissingRoadRiskKeyIs503()
    {
        var (host, source) = StartHost(roadKey: null);
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);

        var response = await client.GetAsync(Url);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync()).ShouldContain("WeatherNotConfigured");
        source.Calls.ShouldBe(0);
    }

    // ── helpers (the same seeding as CompanyMapContextApiTests) ─────────────────────────────────

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static async Task<MapWeatherRoadDto> ReadAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return JsonSerializer.Deserialize<MapWeatherRoadDto>(await response.Content.ReadAsStringAsync(), JsonOptions).ShouldNotBeNull();
    }

    private async Task<(HttpClient Client, int CallerId)> ClientForAsync(WebApplicationFactory<Program> host, int companyId, bool moveCaller = true)
    {
        var client = host.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth_cookie/portal_login", new { UserName = ApiFixture.TestUserName, Password = ApiFixture.TestPassword });
        login.EnsureSuccessStatusCode();
        var loginBody = await login.Content.ReadFromJsonAsync<JsonElement>();
        var loginToken = loginBody.EnumerateObject().First(p => p.Name.Equals("AccessToken", StringComparison.OrdinalIgnoreCase)).Value.GetString()!;
        var sessionId = SessionIdOf(loginToken);
        if (moveCaller)
        {
            await _fixture.QueryDbAsync(db => db.Set<User>().Where(u => u.Id == _fixture.TestUserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.CompanyId, companyId)));
        }
        var tokens = host.Services.GetRequiredService<api_server.Auth.TokenService>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.CreateAccessToken(_fixture.TestUserId.ToString(), sessionId, companyId));
        return (client, _fixture.TestUserId);
    }

    private static string SessionIdOf(string jwt)
    {
        var payload = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        using var json = JsonDocument.Parse(Convert.FromBase64String(payload));
        return json.RootElement.GetProperty("sid").GetString()!;
    }

    private Task<int> CreateCompanyAsync(short kind = CompanyKind.Account, short status = CompanyStatus.Active) =>
        _fixture.QueryDbAsync(async db =>
        {
            var company = new Company { Name = "Company " + Guid.NewGuid().ToString("N")[..6], KindId = kind, StatusId = status };
            db.Add(company);
            await db.SaveChangesAsync();
            return company.Id;
        });

    private Task<int> CreateUserAsync(int companyId, string name) =>
        _fixture.QueryDbAsync(async db =>
        {
            var user = new User
            {
                CompanyId = companyId,
                UserName = name.ToLowerInvariant() + Guid.NewGuid().ToString("N")[..6],
                DisplayName = name,
                FirstName = name,
                Email = name.ToLowerInvariant() + "@example.test",
                Phone = "8135550111",
                StatusId = UserStatus.Active,
            };
            db.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });

    private Task<int> CreateFleetDeviceAsync(int companyId, string name) =>
        _fixture.QueryDbAsync(async db =>
        {
            var device = new GpsDevice { CompanyId = companyId, ProviderId = GpsDeviceProvider.Geotab, StatusId = GpsDeviceStatus.Active, SerialNumber = Guid.NewGuid().ToString("N"), Name = name };
            db.Add(device);
            await db.SaveChangesAsync();
            return device.Id;
        });

    private Task<int> CreatePhoneAsync(int userId, int deviceCompanyId) =>
        _fixture.QueryDbAsync(async db =>
        {
            var device = new GpsDevice
            {
                CompanyId = deviceCompanyId,
                ProviderId = GpsDeviceProvider.Mobile,
                TypeId = GpsDeviceType.MobileAndroid,
                StatusId = GpsDeviceStatus.Active,
                SerialNumber = Guid.NewGuid().ToString("N"),
                UserId = userId,
            };
            db.Add(device);
            await db.SaveChangesAsync();
            return device.Id;
        });

    private Task UpsertStateAsync(int deviceId, int stateCompanyId, double longitude, double latitude, short status = GpsDeviceMapStatus.Visible) =>
        _fixture.QueryDbAsync(async db =>
        {
            db.Add(new GpsDeviceMapState
            {
                GpsDeviceId = deviceId,
                CompanyId = stateCompanyId,
                Location = new Point(longitude, latitude),
                StatusId = status,
                ActivityStatusId = GpsDeviceActivityStatus.Idle,
            });
            await db.SaveChangesAsync();
            return 0;
        });

    private Task MoveStateAsync(int deviceId, double longitude, double latitude) =>
        _fixture.QueryDbAsync(async db =>
        {
            var state = await db.Set<GpsDeviceMapState>().SingleAsync(s => s.GpsDeviceId == deviceId);
            state.Location = new Point(longitude, latitude);
            await db.SaveChangesAsync();
            return 0;
        });

    private Task SetUserPrivacyAsync(int userId, short mode) =>
        _fixture.QueryDbAsync(async db =>
        {
            db.Add(new UserLocationPrivacy { UserId = userId, PrivacyMode = mode });
            await db.SaveChangesAsync();
            return 0;
        });

    private Task SetDevicePrivacyAsync(int deviceId, short mode) =>
        _fixture.QueryDbAsync(async db =>
        {
            db.Add(new GpsDeviceLocationPrivacy { GpsDeviceId = deviceId, PrivacyMode = mode });
            await db.SaveChangesAsync();
            return 0;
        });
}
