using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using api_server.MapWeather;
using db_model.Companies;
using db_model.Contacts;
using db_model.Gps;
using db_model.Map;
using db_model.UserManagement;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using Shouldly;

namespace api_server.IntegrationTests.MapWeather;

/// <summary>GET /api/map-weather/forecast (v2 plan S3): the three ways to ask, the privacy rules, the 400/403/410/503, and the cache. Fake forecast source, real database.</summary>
[Collection(ApiCollection.Name)]
public sealed class WeatherForecastApiTests : IAsyncLifetime
{
    private const string Url = "/api/map-weather/forecast";
    private readonly ApiFixture _fixture;

    public WeatherForecastApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>Records the addresses it is asked about and answers what the test says: a place, nothing, or an exception.</summary>
    private sealed class FakeAddressLocator : ICompanyAddressLocator
    {
        private readonly object _lock = new();
        public List<CompanyAddress> Requests { get; } = [];
        public int Calls { get { lock (_lock) return Requests.Count; } }
        public (double Latitude, double Longitude)? Answer { get; set; }
        public Exception? Failure { get; set; }
        /// <summary>When set, every call waits for it first.</summary>
        public TaskCompletionSource? Gate { get; set; }

        public async Task<(double Latitude, double Longitude)?> LocateAsync(CompanyAddress address, CancellationToken cancellationToken)
        {
            lock (_lock) Requests.Add(address);
            if (Gate != null) await Gate.Task;
            if (Failure != null) throw Failure;
            return Answer;
        }
    }

    private (WebApplicationFactory<Program> Host, FakeForecastSource Source) StartHost(Action<IServiceCollection>? configure = null, string? roadKey = MapWeatherTestKit.FakeRoadKey, bool enabled = true, LogCapture? logs = null)
    {
        var source = new FakeForecastSource();
        var host = MapWeatherTestKit.Host(_fixture, services =>
        {
            services.Replace<IWeatherForecastSource>(source);
            configure?.Invoke(services);
        }, roadKey: roadKey, enabled: enabled, logs: logs);
        return (host, source);
    }

    [Fact]
    public async Task ByCoordinates_TheForecastIsOurTrimmedDtoAsPascalCaseJson_CacheableForFiveMinutes()
    {
        var (host, source) = StartHost();
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);

        var response = await client.GetAsync($"{Url}?lat=41.8781&lon=-87.6298");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl!.ToString().ShouldContain("max-age=300");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("Timezone").GetString().ShouldBe("America/Chicago");
        json.RootElement.GetProperty("Current").GetProperty("TemperatureC").GetDouble().ShouldBe(41.9);   // the fake answers the latitude it was asked about: the ROUNDED one
        json.RootElement.GetProperty("Hourly").GetArrayLength().ShouldBe(1);
        json.RootElement.GetProperty("Attribution").GetString().ShouldNotBeNullOrEmpty();
        source.Requests.ShouldBe([(41.9, -87.65)]);
    }

    [Fact]
    public async Task ByDevice_TheServerReadsThePosition_AndTwoVehiclesInTheSameCellShareOneProviderCall()
    {
        var (host, source) = StartHost();
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        var a = await CreateFleetDeviceAsync(companyId, "A");
        var b = await CreateFleetDeviceAsync(companyId, "B");
        await UpsertStateAsync(a, companyId, -87.6298, 41.8781);
        await UpsertStateAsync(b, companyId, -87.64, 41.89);

        (await client.GetAsync($"{Url}?deviceId={a}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync($"{Url}?deviceId={b}")).StatusCode.ShouldBe(HttpStatusCode.OK);

        source.Requests.ShouldBe([(41.9, -87.65)]);   // the exact position of a vehicle never goes to the provider
    }

    [Fact]
    public async Task ADeviceOfAnotherCompany_AnUnknownOne_AnInactiveOne_AHiddenOne_AndOneWithoutAPosition_AreAllTheSame404()
    {
        var (host, source) = StartHost();
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var other = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        var foreign = await CreateFleetDeviceAsync(other, "Foreign");
        var inactive = await CreateFleetDeviceAsync(companyId, "Inactive");
        var secret = await CreateFleetDeviceAsync(companyId, "Secret");
        var noPosition = await CreateFleetDeviceAsync(companyId, "No position");
        var invisible = await CreateFleetDeviceAsync(companyId, "Invisible");
        var anna = await CreateUserAsync(companyId, "Anna");
        var annasPhone = await CreatePhoneAsync(anna, companyId);
        await UpsertStateAsync(foreign, other, -79.38, 43.65);
        await UpsertStateAsync(inactive, companyId, -87.4, 41.8);
        await UpsertStateAsync(secret, companyId, -87.5, 41.8);
        await UpsertStateAsync(invisible, companyId, -87.3, 41.8, GpsDeviceMapStatus.Invisible);
        await UpsertStateAsync(annasPhone, companyId, -87.2, 41.8);
        await _fixture.QueryDbAsync(db => db.Set<GpsDevice>().Where(d => d.Id == inactive).ExecuteUpdateAsync(s => s.SetProperty(d => d.StatusId, GpsDeviceStatus.Inactive)));
        await SetDevicePrivacyAsync(secret, 1);
        await SetUserPrivacyAsync(anna, 1);

        foreach (var id in new[] { foreign, inactive, secret, noPosition, invisible, annasPhone, 999_999 })
        {
            var response = await client.GetAsync($"{Url}?deviceId={id}");
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound, $"device {id}");
            (await response.Content.ReadAsStringAsync()).ShouldContain("ForecastDeviceNotFound");
        }
        source.Calls.ShouldBe(0);   // no position of a hidden device reached the provider
    }

    [Fact]
    public async Task AllAssets_UsesTheStoredAddressCoordinatesOfTheCallersCompany_RoundedBeforeTheProvider()
    {
        var (host, source) = StartHost();
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var other = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        await AddLocationAsync(other, 10, 10, isJobSite: true);   // another company's place is never used
        await AddLocationAsync(companyId, 41.8781, -87.6298, isJobSite: true);

        var response = await client.GetAsync($"{Url}?company=true");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        source.Requests.ShouldBe([(41.9, -87.65)]);
    }

    [Fact]
    public async Task AllAssets_PrefersAJobSiteWithCoordinates_ThenTheLowestId_AndSkipsAddressesWithoutCoordinates()
    {
        var (host, source) = StartHost();
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        await AddLocationAsync(companyId, null, null, isJobSite: true);        // a job site without coordinates: skipped
        await AddLocationAsync(companyId, 30.0, -90.0, isJobSite: false);      // billing only: after any job site
        await AddLocationAsync(companyId, 43.65, -79.38, isJobSite: true);     // the first job site that has coordinates
        await AddLocationAsync(companyId, 50.0, 8.0, isJobSite: true);

        (await client.GetAsync($"{Url}?company=true")).StatusCode.ShouldBe(HttpStatusCode.OK);

        source.Requests.ShouldBe([(43.65, -79.4)]);
    }

    [Theory]
    [InlineData(null, null)]        // coordinates absent
    [InlineData(41.0, null)]        // one of the two missing (only possible when filled by hand)
    [InlineData(null, -87.0)]
    [InlineData(95.0, 10.0)]        // out of range, filled by hand
    [InlineData(10.0, -181.0)]
    public async Task AllAssets_WithoutUsableCoordinates_Is404NoCompanyLocation_AndNothingReachesTheProvider(double? latitude, double? longitude)
    {
        var (host, source) = StartHost();
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        await AddLocationAsync(companyId, latitude, longitude, isJobSite: true);

        var response = await client.GetAsync($"{Url}?company=true");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).ShouldContain("NoCompanyLocation");
        source.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task AllAssets_ForACompanyWithNoAddressAtAll_Is404NoCompanyLocation()
    {
        var (host, source) = StartHost();
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);

        var response = await client.GetAsync($"{Url}?company=true");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).ShouldContain("NoCompanyLocation");
        source.Calls.ShouldBe(0);
    }

    private static Action<IServiceCollection> WithLocator(FakeAddressLocator locator) => services => services.Replace<ICompanyAddressLocator>(locator);

    [Fact]
    public async Task AllAssets_StoredCoordinatesWin_TheLocatorIsNeverAsked()
    {
        var locator = new FakeAddressLocator { Answer = (10, 10) };
        var (host, source) = StartHost(WithLocator(locator));
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        await AddLocationAsync(companyId, 41.8781, -87.6298, isJobSite: true, street: "1 Main St", city: "Chicago", state: "IL", zip: "60601");

        (await client.GetAsync($"{Url}?company=true")).StatusCode.ShouldBe(HttpStatusCode.OK);

        source.Requests.ShouldBe([(41.9, -87.65)]);
        locator.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task AllAssets_WithoutCoordinates_TheLocatorGetsTheAddressParts_AndItsPlaceIsRoundedAndNotStored()
    {
        var locator = new FakeAddressLocator { Answer = (43.6532, -79.3832) };
        var (host, source) = StartHost(WithLocator(locator));
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        await AddLocationAsync(companyId, null, null, isJobSite: true, street: "100 Queen St W", city: "Toronto", state: "ON", zip: "M5H 2N2");

        var response = await client.GetAsync($"{Url}?company=true");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        locator.Requests.ShouldBe([new CompanyAddress("100 Queen St W", "Toronto", "ON", "M5H 2N2", null)]);
        source.Requests.ShouldBe([(43.65, -79.4)]);
        // Not written back: the columns are still empty.
        var stored = await _fixture.QueryDbAsync(db => db.Set<CompanyLocation>().AsNoTracking().Where(l => l.CompanyId == companyId).ToListAsync());
        stored.ShouldHaveSingleItem().Latitude.ShouldBeNull();
        stored[0].Longitude.ShouldBeNull();
    }

    [Fact]
    public async Task AllAssets_TheLocatorFindsNothing_OrThrows_OrAnswersOutOfRange_Is404NoCompanyLocation()
    {
        var locator = new FakeAddressLocator();
        var (host, source) = StartHost(WithLocator(locator));
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        await AddLocationAsync(companyId, null, null, isJobSite: true, street: "1 Main St", city: "Chicago");

        // Nothing found.
        var none = await client.GetAsync($"{Url}?company=true");
        none.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await none.Content.ReadAsStringAsync()).ShouldContain("NoCompanyLocation");

        // A throwing locator is the same 404, not a 500. (Another address, so the remembered "nothing" does not hide it.)
        locator.Failure = new InvalidOperationException("boom 1 Main St secret");
        await AddLocationAsync(companyId, null, null, isJobSite: true, street: "2 Other Rd", city: "Chicago");
        await _fixture.QueryDbAsync(db => db.Set<CompanyLocation>().Where(l => l.CompanyId == companyId && l.Street == "1 Main St").ExecuteDeleteAsync());
        var failed = await client.GetAsync($"{Url}?company=true");
        failed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await failed.Content.ReadAsStringAsync()).ShouldContain("NoCompanyLocation");

        // An answer outside the valid range counts as nothing.
        locator.Failure = null;
        locator.Answer = (95, 10);
        await _fixture.QueryDbAsync(db => db.Set<CompanyLocation>().Where(l => l.CompanyId == companyId).ExecuteUpdateAsync(s => s.SetProperty(l => l.Street, "3 Third Ave")));
        (await client.GetAsync($"{Url}?company=true")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        locator.Calls.ShouldBe(3);
        source.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task AllAssets_TheBestAddressIsAJobSiteWithTextThenTheLowestId_AndABlankOneIsSkipped()
    {
        var locator = new FakeAddressLocator { Answer = (41.9, -87.65) };
        var (host, _) = StartHost(WithLocator(locator));
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        await AddLocationAsync(companyId, null, null, isJobSite: false, street: "Billing Rd", city: "Billingham");    // billing only: after any job site
        await AddLocationAsync(companyId, null, null, isJobSite: true, street: null, city: null);                    // a job site without any text: skipped
        await AddLocationAsync(companyId, null, null, isJobSite: true, street: "Job Site One", city: "Chicago");     // the best one
        await AddLocationAsync(companyId, null, null, isJobSite: true, street: "Job Site Two", city: "Chicago");

        (await client.GetAsync($"{Url}?company=true")).StatusCode.ShouldBe(HttpStatusCode.OK);

        locator.Requests.ShouldHaveSingleItem().Street.ShouldBe("Job Site One");
    }

    [Fact]
    public async Task AllAssets_OnlyBillingAddresses_AreUsedWhenThereIsNoJobSite()
    {
        var locator = new FakeAddressLocator { Answer = (41.9, -87.65) };
        var (host, _) = StartHost(WithLocator(locator));
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        await AddLocationAsync(companyId, null, null, isJobSite: false, street: "Billing Rd", city: "Billingham");

        (await client.GetAsync($"{Url}?company=true")).StatusCode.ShouldBe(HttpStatusCode.OK);

        locator.Requests.ShouldHaveSingleItem().Street.ShouldBe("Billing Rd");
    }

    [Fact]
    public async Task AllAssets_AnotherCompanysAddressIsNeverUsed_AndACompanyWithoutAnyAddressNeverAsksTheLocator()
    {
        var locator = new FakeAddressLocator { Answer = (41.9, -87.65) };
        var (host, source) = StartHost(WithLocator(locator));
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var other = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        await AddLocationAsync(other, null, null, isJobSite: true, street: "Not Ours", city: "Elsewhere");
        await AddLocationAsync(companyId, null, null, isJobSite: true, street: null, city: null, state: null, zip: " ");   // only blanks

        var response = await client.GetAsync($"{Url}?company=true");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        locator.Calls.ShouldBe(0);
        source.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task AllAssets_ABurstOfRequestsMakesOneLookup_AndAnEditedAddressIsLookedUpAgain()
    {
        var locator = new FakeAddressLocator { Answer = (41.9, -87.65), Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        var (host, source) = StartHost(WithLocator(locator));
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        await AddLocationAsync(companyId, null, null, isJobSite: true, street: "1 Main St", city: "Chicago");

        // Five requests while the first lookup is still running: single flight.
        var burst = Enumerable.Range(0, 5).Select(_ => client.GetAsync($"{Url}?company=true")).ToList();
        await Task.Delay(300);
        locator.Gate.SetResult();
        foreach (var response in await Task.WhenAll(burst)) response.StatusCode.ShouldBe(HttpStatusCode.OK);
        locator.Calls.ShouldBe(1);

        // Later requests use the remembered place; the forecast cache shares the provider call as well.
        (await client.GetAsync($"{Url}?company=true")).StatusCode.ShouldBe(HttpStatusCode.OK);
        locator.Calls.ShouldBe(1);
        source.Calls.ShouldBe(1);

        // The address changed: a new lookup.
        await _fixture.QueryDbAsync(db => db.Set<CompanyLocation>().Where(l => l.CompanyId == companyId).ExecuteUpdateAsync(s => s.SetProperty(l => l.Street, "9 New Rd")));
        (await client.GetAsync($"{Url}?company=true")).StatusCode.ShouldBe(HttpStatusCode.OK);
        locator.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task AllAssets_ANothingAnswerIsRemembered_SoARetryStormDoesNotHitTheGeocoder()
    {
        var locator = new FakeAddressLocator();
        var (host, _) = StartHost(WithLocator(locator));
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        await AddLocationAsync(companyId, null, null, isJobSite: true, street: "1 Main St", city: "Chicago");

        for (var i = 0; i < 4; i++) (await client.GetAsync($"{Url}?company=true")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        locator.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task AllAssets_TheLookupLogsOneLineWithTheCompanyAndTheOutcome_NeverTheAddressOrAKey()
    {
        var logs = new LogCapture();
        var locator = new FakeAddressLocator { Failure = new InvalidOperationException("geocoder said: 1 Secret Street Chicago key=abc123") };
        var (host, _) = StartHost(WithLocator(locator), logs: logs);
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);
        await AddLocationAsync(companyId, null, null, isJobSite: true, street: "1 Secret Street", city: "Chicago", state: "IL", zip: "60601");

        (await client.GetAsync($"{Url}?company=true")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var lines = logs.Lines.Where(l => l.Contains("address lookup")).ToList();
        lines.ShouldHaveSingleItem().ShouldContain($"Company {companyId} has no stored coordinates");
        lines[0].ShouldContain("InvalidOperationException");
        logs.Lines.ShouldAllBe(l => !l.Contains("Secret Street") && !l.Contains("abc123") && !l.Contains("60601"));
    }

    [Theory]
    [InlineData("")]                                            // nothing asked
    [InlineData("?deviceId=1&lat=1&lon=1")]                     // two ways
    [InlineData("?company=true&lat=1&lon=1")]
    [InlineData("?lat=41.8")]                                   // lat without lon
    [InlineData("?lon=-87.6")]
    [InlineData("?lat=91&lon=0")]
    [InlineData("?lat=0&lon=-181")]
    [InlineData("?lat=NaN&lon=0")]
    public async Task ABadRequestIs400WithTheProblemCode(string query)
    {
        var (host, source) = StartHost();
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);

        var response = await client.GetAsync(Url + query);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, query);
        (await response.Content.ReadAsStringAsync()).ShouldContain("ForecastRequestInvalid");
        source.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task ARefusedKeyIs503ForecastNotSubscribed_AProviderFailureIs502_AndAMissingKeyIs503WeatherNotConfigured()
    {
        var (host, source) = StartHost();
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);

        source.Failure = new WeatherForecastNotSubscribedException();
        var refused = await client.GetAsync($"{Url}?lat=10&lon=10");
        refused.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await refused.Content.ReadAsStringAsync()).ShouldContain("ForecastNotSubscribed");

        source.Failure = new WeatherUpstreamException("One Call answered HTTP 500.");
        (await client.GetAsync($"{Url}?lat=20&lon=20")).StatusCode.ShouldBe(HttpStatusCode.BadGateway);

        var (noKeyHost, noKeySource) = StartHost(roadKey: null);
        using var _n = noKeyHost;
        var (noKey, _) = await ClientForAsync(noKeyHost, companyId, moveCaller: false);
        var missing = await noKey.GetAsync($"{Url}?lat=10&lon=10");
        missing.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await missing.Content.ReadAsStringAsync()).ShouldContain("WeatherNotConfigured");
        noKeySource.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task ANonMemberCallerGets403_AndANonAccountOrInactiveCompanyGets410_AndNoProviderCallIsMade()
    {
        var (host, source) = StartHost();
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (outsider, _) = await ClientForAsync(host, companyId, moveCaller: false);   // the token names the company, the user is in the public one

        (await outsider.GetAsync($"{Url}?lat=10&lon=10")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var mission = await CreateCompanyAsync(kind: CompanyKind.SingleMissionHolder);
        var inactive = await CreateCompanyAsync(status: CompanyStatus.Suspended);
        foreach (var id in new[] { CompanyConsts.PublicCompanyId, mission, inactive, 999_999 })
        {
            var (client, _) = await ClientForAsync(host, id, moveCaller: id != 999_999);
            (await client.GetAsync($"{Url}?lat=10&lon=10")).StatusCode.ShouldBe(HttpStatusCode.Gone, $"company {id}");
        }
        source.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task WithTheSwitchOffItIs404MapWeatherOff()
    {
        var (host, _) = StartHost(enabled: false);
        using var _h = host;
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(host, companyId);

        var response = await client.GetAsync($"{Url}?lat=10&lon=10");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).ShouldContain("MapWeatherOff");
    }

    // ── helpers (the same seeding as RoadConditionApiTests) ─────────────────────────────────────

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

    private Task AddLocationAsync(int companyId, double? latitude, double? longitude, bool isJobSite, string? street = null, string? city = "Somewhere", string? state = null, string? zip = null) =>
        _fixture.QueryDbAsync(async db =>
        {
            db.Add(new CompanyLocation { CompanyId = companyId, Street = street, City = city, State = state, Zip = zip, IsJobSite = isJobSite, IsBilling = !isJobSite, Latitude = latitude, Longitude = longitude });
            await db.SaveChangesAsync();
            return 0;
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
