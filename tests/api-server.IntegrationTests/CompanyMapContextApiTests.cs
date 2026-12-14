using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using db_model.Companies;
using db_model.Gps;
using db_model.Map;
using db_model.UserManagement;
using mf.aiApi.mainDatabase.DatabaseContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>
/// POST /api/company/map-context against the scenarios of companyMapContext_spec.md section 11.
/// The seeded test user is the caller: <see cref="ClientForAsync"/> moves them into the company under test and signs a
/// token that names it, so they appear in every full reload as a member (their own id is always in the member list).
/// The service re-sends anything changed within a few seconds of the cursor (the Overlap margins), so tests that check
/// "nothing new arrives" first move every LatestUpdate into the past with <see cref="BackdateAllAsync"/>.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class CompanyMapContextApiTests : IAsyncLifetime
{
    private const string Url = "/api/company/map-context";

    private readonly ApiFixture _fixture;

    public CompanyMapContextApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task WithoutToken_Returns401()
    {
        var response = await _fixture.CreateClient().PostAsJsonAsync(Url, new { });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task FirstCall_ReturnsFullReload_AndTheSameCursorAndHashGiveNoContent()
    {
        var companyId = await CreateCompanyAsync();
        var (client, callerId) = await ClientForAsync(companyId);
        var anna = await CreateUserAsync(companyId, "Anna");
        var truck = await CreateFleetDeviceAsync(companyId, "Truck 1");
        await UpsertStateAsync(truck, companyId, 30.5, 50.4);
        await BackdateAllAsync();

        var first = await ReadDeltaAsync(await PostAsync(client));

        first.DoReloadAll.ShouldBe(true);
        first.MemberIds.ShouldNotBeNull().ShouldBe(new[] { callerId, anna }.Order().ToList());
        first.MemberSetHash.ShouldNotBeNullOrEmpty();
        first.Users.ShouldNotBeNull().Select(u => u.Id).ShouldBe(new[] { callerId, anna }, ignoreOrder: true);
        first.Devices.ShouldNotBeNull().Select(d => d.Id).ShouldBe(new[] { truck });
        var state = first.DeviceMapStates.ShouldNotBeNull().ShouldHaveSingleItem();
        state.GpsDeviceId.ShouldBe(truck);
        state.Longitude.ShouldNotBeNull().ShouldBe(30.5, 1e-9);
        state.Latitude.ShouldNotBeNull().ShouldBe(50.4, 1e-9);

        var second = await PostAsync(client, first.DbLastUpdate, first.MemberSetHash);

        second.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task ARenamedUserAndARenamedDevice_ArriveInTheNextDelta()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var anna = await CreateUserAsync(companyId, "Anna");
        var truck = await CreateFleetDeviceAsync(companyId, "Truck 1");
        await UpsertStateAsync(truck, companyId, 30.5, 50.4);
        await BackdateAllAsync();
        var first = await ReadDeltaAsync(await PostAsync(client));

        await UpdateAsync(db => db.Set<User>().Where(u => u.Id == anna).ExecuteUpdateAsync(s => s.SetProperty(u => u.DisplayName, "Anna B.")));
        await UpdateAsync(db => db.Set<GpsDevice>().Where(d => d.Id == truck).ExecuteUpdateAsync(s => s.SetProperty(d => d.Name, "Truck One")));
        var second = await ReadDeltaAsync(await PostAsync(client, first.DbLastUpdate, first.MemberSetHash));

        second.DoReloadAll.ShouldBeNull();
        second.Users.ShouldNotBeNull().ShouldHaveSingleItem().DisplayName.ShouldBe("Anna B.");
        second.Devices.ShouldNotBeNull().ShouldHaveSingleItem().Name.ShouldBe("Truck One");
        second.MemberIds.ShouldBeNull(); // the member set did not change
    }

    [Fact]
    public async Task AUserWhoLeavesIsMissingFromMemberIds_AndAJoinerArrivesWithPhoneAndState()
    {
        var companyId = await CreateCompanyAsync();
        var otherCompanyId = await CreateCompanyAsync();
        var (client, callerId) = await ClientForAsync(companyId);
        var leaver = await CreateUserAsync(companyId, "Leaver");
        var joiner = await CreateUserAsync(otherCompanyId, "Joiner");
        var joinerPhone = await CreatePhoneAsync(joiner, otherCompanyId);
        await UpsertStateAsync(joinerPhone, otherCompanyId, 31.0, 50.0);
        await BackdateAllAsync();
        var first = await ReadDeltaAsync(await PostAsync(client));
        first.MemberIds.ShouldNotBeNull().ShouldBe(new[] { callerId, leaver }.Order().ToList());
        first.Users.ShouldNotBeNull().Select(u => u.Id).ShouldNotContain(joiner);

        await UpdateAsync(db => db.Set<User>().Where(u => u.Id == leaver).ExecuteUpdateAsync(s => s.SetProperty(u => u.CompanyId, otherCompanyId)));
        await UpdateAsync(db => db.Set<User>().Where(u => u.Id == joiner).ExecuteUpdateAsync(s => s.SetProperty(u => u.CompanyId, companyId)));
        var second = await ReadDeltaAsync(await PostAsync(client, first.DbLastUpdate, first.MemberSetHash));

        second.MemberIds.ShouldNotBeNull().ShouldBe(new[] { callerId, joiner }.Order().ToList());
        second.MemberSetHash.ShouldNotBe(first.MemberSetHash);
        second.Users.ShouldNotBeNull().Select(u => u.Id).ShouldContain(joiner);
        second.Devices.ShouldNotBeNull().Select(d => d.Id).ShouldContain(joinerPhone);
        second.DeviceMapStates.ShouldNotBeNull().Select(s => s.GpsDeviceId).ShouldContain(joinerPhone);
    }

    [Fact]
    public async Task AUserSetInactive_ArrivesWithANonActiveStatus_AndIsAbsentFromMemberIds()
    {
        var companyId = await CreateCompanyAsync();
        var (client, callerId) = await ClientForAsync(companyId);
        var anna = await CreateUserAsync(companyId, "Anna");
        await BackdateAllAsync();
        var first = await ReadDeltaAsync(await PostAsync(client));

        await UpdateAsync(db => db.Set<User>().Where(u => u.Id == anna).ExecuteUpdateAsync(s => s.SetProperty(u => u.StatusId, UserStatus.Suspended)));
        var second = await ReadDeltaAsync(await PostAsync(client, first.DbLastUpdate, first.MemberSetHash));

        second.Users.ShouldNotBeNull().ShouldHaveSingleItem().StatusId.ShouldNotBe(UserStatus.Active);
        second.MemberIds.ShouldNotBeNull().ShouldBe(new[] { callerId });
    }

    [Fact]
    public async Task APhoneIsSelectedThroughItsUser_NotThroughItsOwnCompanyId()
    {
        var companyId = await CreateCompanyAsync();
        var otherCompanyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var anna = await CreateUserAsync(companyId, "Anna");
        var outsider = await CreateUserAsync(otherCompanyId, "Outsider");
        // The phone of a member whose own CompanyId is stale (still the other company), and the phone of an outsider whose
        // CompanyId says this company.
        var stale = await CreatePhoneAsync(anna, otherCompanyId);
        var foreign = await CreatePhoneAsync(outsider, companyId);
        await UpsertStateAsync(stale, otherCompanyId, 30.0, 50.0);
        await UpsertStateAsync(foreign, companyId, 31.0, 51.0);

        var delta = await ReadDeltaAsync(await PostAsync(client));

        delta.Devices.ShouldNotBeNull().Select(d => d.Id).ShouldBe(new[] { stale });
        delta.DeviceMapStates.ShouldNotBeNull().Select(s => s.GpsDeviceId).ShouldBe(new[] { stale });
    }

    [Fact]
    public async Task AChangedMapStateArrives_AnUnchangedOneDoesNot_AndAStaleStateCompanyIdIsStillFound()
    {
        var companyId = await CreateCompanyAsync();
        var otherCompanyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var moving = await CreateFleetDeviceAsync(companyId, "Moving");
        var parked = await CreateFleetDeviceAsync(companyId, "Parked");
        await UpsertStateAsync(moving, otherCompanyId, 30.0, 50.0); // the state row names another company: it must not matter
        await UpsertStateAsync(parked, companyId, 31.0, 51.0);
        await BackdateAllAsync();
        var first = await ReadDeltaAsync(await PostAsync(client));
        first.DeviceMapStates.ShouldNotBeNull().Select(s => s.GpsDeviceId).ShouldBe(new[] { moving, parked }, ignoreOrder: true);

        await UpdateAsync(db => db.Set<GpsDeviceMapState>().Where(s => s.GpsDeviceId == moving)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Location, new Point(30.1, 50.1))));
        var second = await ReadDeltaAsync(await PostAsync(client, first.DbLastUpdate, first.MemberSetHash));

        var state = second.DeviceMapStates.ShouldNotBeNull().ShouldHaveSingleItem();
        state.GpsDeviceId.ShouldBe(moving);
        state.Longitude.ShouldNotBeNull().ShouldBe(30.1, 1e-9);
        second.Users.ShouldBeNull();
        second.Devices.ShouldBeNull();
    }

    [Fact]
    public async Task APrivateDeviceIsHiddenWithoutCoordinates_AndFlippingPrivacyChangesItOnTheNextCall()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var anna = await CreateUserAsync(companyId, "Anna");
        var phone = await CreatePhoneAsync(anna, companyId);
        var truck = await CreateFleetDeviceAsync(companyId, "Truck");
        await UpsertStateAsync(phone, companyId, 30.0, 50.0);
        await UpsertStateAsync(truck, companyId, 31.0, 51.0);
        await SetUserPrivacyAsync(anna, 1);
        await SetDevicePrivacyAsync(truck, 1);
        await BackdateAllAsync();

        var first = await ReadDeltaAsync(await PostAsync(client));

        first.DeviceMapStates.ShouldNotBeNull().Count.ShouldBe(2);
        foreach (var state in first.DeviceMapStates)
        {
            state.IsHidden.ShouldBeTrue();
            state.Latitude.ShouldBeNull();
            state.Longitude.ShouldBeNull();
        }

        // The user turns privacy off: the map state row itself did not change, but the phone must arrive visible.
        await SetUserPrivacyAsync(anna, 0);
        var second = await ReadDeltaAsync(await PostAsync(client, first.DbLastUpdate, first.MemberSetHash));

        var visible = second.DeviceMapStates.ShouldNotBeNull().ShouldHaveSingleItem();
        visible.GpsDeviceId.ShouldBe(phone);
        visible.IsHidden.ShouldBeFalse();
        visible.Longitude.ShouldNotBeNull().ShouldBe(30.0, 1e-9);
    }

    [Fact]
    public async Task AStateCarriesItsWarnings_AndAHiddenOneNeverDoes()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var truck = await CreateFleetDeviceAsync(companyId, "Truck");
        var van = await CreateFleetDeviceAsync(companyId, "Van");
        var secret = await CreateFleetDeviceAsync(companyId, "Secret");
        await UpsertStateAsync(truck, companyId, 30.0, 50.0);
        await UpsertStateAsync(van, companyId, 31.0, 51.0);
        await UpsertStateAsync(secret, companyId, 32.0, 52.0);
        var states = new Dictionary<int, GpsDeviceWarning>
        {
            [truck] = GpsDeviceWarning.EngineFault | GpsDeviceWarning.LowBattery,
            [van] = GpsDeviceWarning.None,
            [secret] = GpsDeviceWarning.LowBattery,
        };
        foreach (var (deviceId, warnings) in states)
        {
            await UpdateAsync(db => db.Set<GpsDeviceMapState>().Where(s => s.GpsDeviceId == deviceId).ExecuteUpdateAsync(s => s.SetProperty(x => x.WarningFlags, warnings)));
        }
        await SetDevicePrivacyAsync(secret, 1);
        await BackdateAllAsync();

        var first = await ReadDeltaAsync(await PostAsync(client));

        var byId = first.DeviceMapStates.ShouldNotBeNull().ToDictionary(s => s.GpsDeviceId);
        byId[truck].WarningFlags.ShouldBe((short)3);
        byId[van].WarningFlags.ShouldBeNull();   // none: omitted
        byId[secret].IsHidden.ShouldBeTrue();
        byId[secret].WarningFlags.ShouldBeNull();   // a private device's problems are private too
    }

    [Fact]
    public async Task AWarningThatAppearsOrClearsAloneArrivesInTheNextDelta()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var truck = await CreateFleetDeviceAsync(companyId, "Truck");
        var other = await CreateFleetDeviceAsync(companyId, "Other");
        await UpsertStateAsync(truck, companyId, 30.0, 50.0);
        await UpsertStateAsync(other, companyId, 31.0, 51.0);
        await BackdateAllAsync();
        var first = await ReadDeltaAsync(await PostAsync(client));
        first.DeviceMapStates.ShouldNotBeNull().Count.ShouldBe(2);

        // only the flags change, not the position: the row's update trigger still moves LatestUpdate, so the delta finds it
        await UpdateAsync(db => db.Set<GpsDeviceMapState>().Where(s => s.GpsDeviceId == truck)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.WarningFlags, GpsDeviceWarning.LowBattery)));
        var raised = await ReadDeltaAsync(await PostAsync(client, first.DbLastUpdate, first.MemberSetHash));

        var raisedState = raised.DeviceMapStates.ShouldNotBeNull().ShouldHaveSingleItem();
        raisedState.GpsDeviceId.ShouldBe(truck);
        raisedState.WarningFlags.ShouldBe((short)1);
        raised.Users.ShouldBeNull();
        raised.Devices.ShouldBeNull();

        await UpdateAsync(db => db.Set<GpsDeviceMapState>().Where(s => s.GpsDeviceId == truck)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.WarningFlags, GpsDeviceWarning.None)));
        var cleared = await ReadDeltaAsync(await PostAsync(client, raised.DbLastUpdate, first.MemberSetHash));

        var clearedState = cleared.DeviceMapStates.ShouldNotBeNull().Single(s => s.GpsDeviceId == truck);
        clearedState.WarningFlags.ShouldBeNull();   // a state replaces the previous one: no value means no warnings
    }

    [Fact]
    public async Task AFutureCursorGivesAFullReload_AndAWrongOrMissingHashGivesMemberIds()
    {
        var companyId = await CreateCompanyAsync();
        var (client, callerId) = await ClientForAsync(companyId);
        await BackdateAllAsync();
        var first = await ReadDeltaAsync(await PostAsync(client));

        var future = await ReadDeltaAsync(await PostAsync(client, DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeMilliseconds(), first.MemberSetHash));
        var wrongHash = await ReadDeltaAsync(await PostAsync(client, first.DbLastUpdate, "not-the-hash"));
        var noHash = await ReadDeltaAsync(await PostAsync(client, first.DbLastUpdate, null));

        future.DoReloadAll.ShouldBe(true);
        wrongHash.DoReloadAll.ShouldBeNull();
        wrongHash.MemberIds.ShouldNotBeNull().ShouldBe(new[] { callerId });
        wrongHash.MemberSetHash.ShouldBe(first.MemberSetHash);
        noHash.MemberIds.ShouldNotBeNull().ShouldBe(new[] { callerId });
    }

    [Fact]
    public async Task APublicOrMissionOrInactiveOrMissingCompanyGives410()
    {
        var mission = await CreateCompanyAsync(kind: CompanyKind.SingleMissionHolder);
        var inactive = await CreateCompanyAsync(status: CompanyStatus.Suspended);

        foreach (var companyId in new[] { CompanyConsts.PublicCompanyId, mission, inactive, 999_999 })
        {
            var (client, _) = await ClientForAsync(companyId, moveCaller: companyId != 999_999);
            var response = await PostAsync(client);
            response.StatusCode.ShouldBe(HttpStatusCode.Gone, $"company {companyId}");
        }
    }

    [Fact]
    public async Task ACallerWhoIsNotAnActiveUserOfTheCompanyGets403()
    {
        var companyId = await CreateCompanyAsync();
        // The token names the company, but the test user belongs to the public company.
        var (client, _) = await ClientForAsync(companyId, moveCaller: false);

        var response = await PostAsync(client);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AnotherCompanysDataNeverAppears_AndNoUserLeaksContactData()
    {
        var companyId = await CreateCompanyAsync();
        var otherCompanyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var other = await CreateUserAsync(otherCompanyId, "Other");
        var otherPhone = await CreatePhoneAsync(other, otherCompanyId);
        var otherTruck = await CreateFleetDeviceAsync(otherCompanyId, "Other truck");
        await UpsertStateAsync(otherPhone, otherCompanyId, 30.0, 50.0);
        await UpsertStateAsync(otherTruck, otherCompanyId, 31.0, 51.0);

        var response = await PostAsync(client);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        var delta = JsonSerializer.Deserialize<Delta>(body, Json)!;

        delta.Users.ShouldNotBeNull().Select(u => u.Id).ShouldNotContain(other);
        delta.Devices.ShouldBeNull();
        delta.DeviceMapStates.ShouldBeNull();
        body.ShouldNotContain("Email", Case.Insensitive);
        body.ShouldNotContain("GovID", Case.Insensitive);
        body.ShouldNotContain("Phone\"", Case.Insensitive);
    }

    // ---- helpers ----

    private async Task<(HttpClient Client, int CallerId)> ClientForAsync(int companyId, bool moveCaller = true)
    {
        var client = _fixture.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth_cookie/portal_login", new { UserName = ApiFixture.TestUserName, Password = ApiFixture.TestPassword });
        login.EnsureSuccessStatusCode();
        // The login answer's shape changed since ApiFixture.LoginResponse was written, so the session id is read from the token itself.
        var loginBody = await login.Content.ReadFromJsonAsync<JsonElement>();
        var loginToken = loginBody.EnumerateObject().First(p => p.Name.Equals("AccessToken", StringComparison.OrdinalIgnoreCase)).Value.GetString()!;
        var sessionId = SessionIdOf(loginToken);
        // After the login: a login may reset the user's company, and the service reads User.CompanyId.
        if (moveCaller)
        {
            await UpdateAsync(db => db.Set<User>().Where(u => u.Id == _fixture.TestUserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.CompanyId, companyId)));
        }
        var tokens = _fixture.Services.GetRequiredService<api_server.Auth.TokenService>();
        var token = tokens.CreateAccessToken(_fixture.TestUserId.ToString(), sessionId, companyId);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, _fixture.TestUserId);
    }

    private static string SessionIdOf(string jwt)
    {
        var payload = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        using var json = JsonDocument.Parse(Convert.FromBase64String(payload));
        return json.RootElement.GetProperty("sid").GetString()!;
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, long? cursor = null, string? hash = null) =>
        await client.PostAsJsonAsync(Url, new { DbLastUpdate = cursor, MemberSetHash = hash });

    private static async Task<Delta> ReadDeltaAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return JsonSerializer.Deserialize<Delta>(await response.Content.ReadAsStringAsync(), Json)!;
    }

    // ---- Details (GET /api/company/map-context/devices/{id} and /users/{id}) ----

    [Fact]
    public async Task AFleetDeviceGivesItsStateWarningsAndSensors_WithGeotabUnitsConverted()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var truck = await CreateFleetDeviceAsync(companyId, "Truck");
        await UpsertStateAsync(truck, companyId, 31.0, 51.0);
        await SetStateExtrasAsync(truck, GpsDeviceWarning.EngineFault | GpsDeviceWarning.LowBattery,
            """{"fuelLevel":{"v":40,"t":"2026-12-01T10:00:00Z"},"odometer":{"v":12345000,"t":"2026-12-01T10:00:00Z"},"engineHours":{"v":7200,"t":"2026-12-01T10:00:00Z"},"ignition":{"v":1,"t":"2026-12-01T10:00:00Z"},"activityStatus":{"v":2,"t":"2026-12-01T10:00:00Z","c":"2026-12-01T09:00:00Z"}}""");

        var response = await client.GetAsync($"{Url}/devices/{truck}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var details = await ReadAsync<DeviceDetails>(response);
        details.Name.ShouldBe("Truck");
        details.IsHidden.ShouldBeFalse();
        details.Latitude.ShouldNotBeNull().ShouldBe(51.0, 1e-9);
        details.WarningFlags.ShouldBe((short)3);
        details.ActivitySince.ShouldNotBeNull().ShouldBe(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds());
        var sensors = details.Sensors.ShouldNotBeNull();
        sensors.FuelLevelPercent.ShouldNotBeNull().Value.ShouldBe(40);
        sensors.OdometerKm.ShouldNotBeNull().Value.ShouldBe(12345, 1e-9);
        sensors.EngineHours.ShouldNotBeNull().Value.ShouldBe(2, 1e-9);
        sensors.Ignition.ShouldNotBeNull().Value.ShouldBe(1);
        sensors.PhoneBatteryPercent.ShouldBeNull();
    }

    [Fact]
    public async Task APhoneGivesItsOwnerAndABatteryPercentFromAFraction_AndNoOdometer()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var anna = await CreateUserAsync(companyId, "Anna");
        var phone = await CreatePhoneAsync(anna, companyId);
        await UpsertStateAsync(phone, companyId, 30.0, 50.0);
        await SetStateExtrasAsync(phone, GpsDeviceWarning.None,
            """{"battery":{"v":0.5,"t":"2026-12-01T10:00:00Z"},"charging":{"v":true,"t":"2026-12-01T10:00:00Z"},"odometer":{"v":999,"t":"2026-12-01T10:00:00Z"}}""");

        var details = await ReadAsync<DeviceDetails>(await client.GetAsync($"{Url}/devices/{phone}"));

        details.UserId.ShouldBe(anna);
        details.UserDisplayName.ShouldBe("Anna");
        var sensors = details.Sensors.ShouldNotBeNull();
        sensors.PhoneBatteryPercent.ShouldNotBeNull().Value.ShouldBe(50, 1e-9);
        sensors.Charging.ShouldNotBeNull().Value.ShouldBe(1);
        sensors.OdometerKm.ShouldBeNull();
    }

    [Fact]
    public async Task AHiddenDeviceGivesItsIdentityOnly_WhetherItsOwnRowOrItsUsersRowSaysPrivate()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var anna = await CreateUserAsync(companyId, "Anna");
        var phone = await CreatePhoneAsync(anna, companyId);
        var truck = await CreateFleetDeviceAsync(companyId, "Truck");
        foreach (var id in new[] { phone, truck })
        {
            await UpsertStateAsync(id, companyId, 30.0, 50.0);
            await SetStateExtrasAsync(id, GpsDeviceWarning.EngineFault, """{"fuelLevel":{"v":40,"t":"2026-12-01T10:00:00Z"}}""");
        }
        await SetUserPrivacyAsync(anna, 1);
        await SetDevicePrivacyAsync(truck, 1);

        foreach (var id in new[] { phone, truck })
        {
            var details = await ReadAsync<DeviceDetails>(await client.GetAsync($"{Url}/devices/{id}"));
            details.IsHidden.ShouldBeTrue();
            details.Latitude.ShouldBeNull();
            details.Longitude.ShouldBeNull();
            details.WarningFlags.ShouldBeNull();
            details.Sensors.ShouldBeNull();
        }
    }

    [Fact]
    public async Task ADeviceOrUserOutsideTheCompanyIsA404()
    {
        var companyId = await CreateCompanyAsync();
        var otherId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var otherUser = await CreateUserAsync(otherId, "Bob");
        var otherPhone = await CreatePhoneAsync(otherUser, otherId);
        var otherTruck = await CreateFleetDeviceAsync(otherId, "OtherTruck");
        // A phone whose own CompanyId says "ours" but whose user belongs to the other company is not ours either.
        var stalePhone = await CreatePhoneAsync(otherUser, companyId);
        var inactive = await CreateUserAsync(companyId, "Gone");
        await UpdateAsync(async db => await db.Set<User>().Where(u => u.Id == inactive).ExecuteUpdateAsync(s => s.SetProperty(u => u.StatusId, UserStatus.Suspended)));

        foreach (var url in new[] { $"{Url}/devices/{otherPhone}", $"{Url}/devices/{otherTruck}", $"{Url}/devices/{stalePhone}", $"{Url}/devices/999999",
                     $"{Url}/users/{otherUser}", $"{Url}/users/{inactive}", $"{Url}/users/999999" })
        {
            (await client.GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.NotFound, url);
        }
    }

    [Fact]
    public async Task AUserGivesTheirPhoneAndEmailAndDevices_ButNeverTheGovernmentIdOrPassword()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var anna = await CreateUserAsync(companyId, "Anna");
        var phone = await CreatePhoneAsync(anna, companyId);

        var response = await client.GetAsync($"{Url}/users/{anna}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var raw = await response.Content.ReadAsStringAsync();
        raw.ShouldNotContain("GovID", Case.Insensitive);
        raw.ShouldNotContain("Password", Case.Insensitive);
        var details = JsonSerializer.Deserialize<UserDetails>(raw, Json).ShouldNotBeNull();
        details.DisplayName.ShouldBe("Anna");
        details.Phone.ShouldBe("8135550111");
        details.Email.ShouldBe("anna@example.test");
        details.DeviceIds.ShouldBe([phone]);
    }

    [Fact]
    public async Task DetailsFollowTheSameGuardsAsTheContext_403ForANonMemberAnd410ForANonAccountCompany()
    {
        var companyId = await CreateCompanyAsync();
        var (outsider, _) = await ClientForAsync(companyId, moveCaller: false);
        (await outsider.GetAsync($"{Url}/devices/1")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await outsider.GetAsync($"{Url}/users/1")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var missionId = await CreateCompanyAsync(CompanyKind.SingleMissionHolder);
        var (inMission, _) = await ClientForAsync(missionId);
        (await inMission.GetAsync($"{Url}/devices/1")).StatusCode.ShouldBe(HttpStatusCode.Gone);
        (await inMission.GetAsync($"{Url}/users/1")).StatusCode.ShouldBe(HttpStatusCode.Gone);
    }

    [Fact]
    public async Task ABatchGivesTheDetailsOfEveryDeviceOnTheMap_AndLeavesOutEverythingElse()
    {
        var companyId = await CreateCompanyAsync();
        var otherId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var anna = await CreateUserAsync(companyId, "Anna");
        var phone = await CreatePhoneAsync(anna, companyId);
        var truck = await CreateFleetDeviceAsync(companyId, "Truck");
        var secret = await CreateFleetDeviceAsync(companyId, "Secret");
        var otherTruck = await CreateFleetDeviceAsync(otherId, "OtherTruck");
        foreach (var id in new[] { phone, truck, secret })
        {
            await UpsertStateAsync(id, companyId, 30.0, 50.0);
        }
        await SetStateExtrasAsync(truck, GpsDeviceWarning.EngineFault, """{"fuelLevel":{"v":40,"t":"2026-12-01T10:00:00Z"}}""");
        await SetStateExtrasAsync(phone, GpsDeviceWarning.None, """{"battery":{"v":0.5,"t":"2026-12-01T10:00:00Z"}}""");
        await SetDevicePrivacyAsync(secret, 1);

        var response = await client.PostAsJsonAsync($"{Url}/devices/details", new { Ids = new[] { otherTruck, truck, 999999, phone, secret, truck } });

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var list = await ReadAsync<List<DeviceDetails>>(response);
        // Another company's device and an unknown id are simply absent; a repeated id comes once; the order is by id.
        list.Select(d => d.Id).ShouldBe(new[] { truck, secret, phone }.Order());
        var byId = list.ToDictionary(d => d.Id);
        byId[truck].WarningFlags.ShouldBe((short)2);
        byId[truck].Sensors.ShouldNotBeNull().FuelLevelPercent.ShouldNotBeNull().Value.ShouldBe(40);
        byId[phone].UserDisplayName.ShouldBe("Anna");
        byId[phone].Sensors.ShouldNotBeNull().PhoneBatteryPercent.ShouldNotBeNull().Value.ShouldBe(50, 1e-9);
        byId[secret].IsHidden.ShouldBeTrue();
        byId[secret].Latitude.ShouldBeNull();
        byId[secret].Sensors.ShouldBeNull();
        // Each entry equals what the single-device endpoint says.
        var single = await ReadAsync<DeviceDetails>(await client.GetAsync($"{Url}/devices/{truck}"));
        byId[truck].ShouldBe(single);
    }

    [Fact]
    public async Task ABatchOfNoIdsOrOfMoreThanFiftyIsA400()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);

        (await client.PostAsJsonAsync($"{Url}/devices/details", new { Ids = Array.Empty<int>() })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PostAsJsonAsync($"{Url}/devices/details", new { Ids = Enumerable.Range(1, 51) })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PostAsJsonAsync($"{Url}/devices/details", new { Ids = Enumerable.Range(1, 50) })).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ABatchFollowsTheSameGuardsAsTheOtherEndpoints()
    {
        var companyId = await CreateCompanyAsync();
        var (outsider, _) = await ClientForAsync(companyId, moveCaller: false);
        (await outsider.PostAsJsonAsync($"{Url}/devices/details", new { Ids = new[] { 1 } })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var missionId = await CreateCompanyAsync(CompanyKind.SingleMissionHolder);
        var (inMission, _) = await ClientForAsync(missionId);
        (await inMission.PostAsJsonAsync($"{Url}/devices/details", new { Ids = new[] { 1 } })).StatusCode.ShouldBe(HttpStatusCode.Gone);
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
            var device = new GpsDevice
            {
                CompanyId = companyId,
                ProviderId = GpsDeviceProvider.Geotab,
                StatusId = GpsDeviceStatus.Active,
                SerialNumber = Guid.NewGuid().ToString("N"),
                Name = name,
            };
            db.Add(device);
            await db.SaveChangesAsync();
            return device.Id;
        });

    /// <summary>A phone of <paramref name="userId"/>; <paramref name="deviceCompanyId"/> is the device's own CompanyId (can be stale).</summary>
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

    /// <summary><paramref name="stateCompanyId"/> is the company written on the map state row itself (can be stale).</summary>
    private Task UpsertStateAsync(int deviceId, int stateCompanyId, double longitude, double latitude) =>
        _fixture.QueryDbAsync(async db =>
        {
            db.Add(new GpsDeviceMapState
            {
                GpsDeviceId = deviceId,
                CompanyId = stateCompanyId,
                Location = new Point(longitude, latitude),
                StatusId = GpsDeviceMapStatus.Visible,
                ActivityStatusId = GpsDeviceActivityStatus.Idle,
            });
            await db.SaveChangesAsync();
            return 0;
        });

    /// <summary>Sets the warning flags of a device's map state and writes its state data row (the feeders' JSON).</summary>
    private Task SetStateExtrasAsync(int deviceId, GpsDeviceWarning warnings, string dataJson) =>
        _fixture.QueryDbAsync(async db =>
        {
            await db.Set<GpsDeviceMapState>().Where(s => s.GpsDeviceId == deviceId).ExecuteUpdateAsync(u => u.SetProperty(s => s.WarningFlags, warnings));
            db.Add(new GpsDeviceStateData { GpsDeviceId = deviceId, Data = dataJson, LastCommunicationDeviceDate = DateTime.UtcNow });
            await db.SaveChangesAsync();
            return 0;
        });

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) where T : class =>
        JsonSerializer.Deserialize<T>(await response.Content.ReadAsStringAsync(), Json).ShouldNotBeNull();

    private Task SetUserPrivacyAsync(int userId, short mode) =>
        _fixture.QueryDbAsync(async db =>
        {
            var row = await db.Set<UserLocationPrivacy>().SingleOrDefaultAsync(p => p.UserId == userId);
            if (row == null) db.Add(new UserLocationPrivacy { UserId = userId, PrivacyMode = mode });
            else row.PrivacyMode = mode;
            await db.SaveChangesAsync();
            return 0;
        });

    private Task SetDevicePrivacyAsync(int deviceId, short mode) =>
        _fixture.QueryDbAsync(async db =>
        {
            var row = await db.Set<GpsDeviceLocationPrivacy>().SingleOrDefaultAsync(p => p.GpsDeviceId == deviceId);
            if (row == null) db.Add(new GpsDeviceLocationPrivacy { GpsDeviceId = deviceId, PrivacyMode = mode });
            else row.PrivacyMode = mode;
            await db.SaveChangesAsync();
            return 0;
        });

    private Task UpdateAsync(Func<MainDatabaseContext, Task<int>> update) => _fixture.QueryDbAsync(async db => await update(db));

    /// <summary>
    /// Moves every LatestUpdate a long way into the past, so the service's Overlap margins (a few seconds before the cursor)
    /// do not re-send rows the test created a moment ago. The update triggers are switched off while doing it, since they
    /// would stamp "now" again.
    /// </summary>
    private Task BackdateAllAsync() =>
        _fixture.QueryDbAsync(async db =>
        {
            foreach (var table in new[] { "user", "gps_device", "gps_device_map_state", "user_location_privacy", "gps_device_location_privacy" })
            {
                await db.Database.ExecuteSqlRawAsync(
                    $"ALTER TABLE \"{table}\" DISABLE TRIGGER USER; UPDATE \"{table}\" SET \"LatestUpdate\" = now() - interval '1 hour'; ALTER TABLE \"{table}\" ENABLE TRIGGER USER;");
            }
            return 0;
        });

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private sealed record Delta(
        long DbLastUpdate, bool? DoReloadAll, List<UserRecord>? Users, List<DeviceRecord>? Devices,
        List<StateRecord>? DeviceMapStates, List<int>? MemberIds, string? MemberSetHash);

    /// <summary>Dates travel as unix seconds in this API.</summary>
    private sealed record Sensor(double Value, long At);
    private sealed record Sensors(Sensor? Ignition, Sensor? PhoneBatteryPercent, Sensor? Charging, Sensor? FuelLevelPercent, Sensor? OdometerKm, Sensor? EngineHours);
    private sealed record DeviceDetails(int Id, string? Name, int ProviderId, int? UserId, string? UserDisplayName, bool IsHidden, double? Latitude, double? Longitude,
        short? WarningFlags, long? ActivitySince, Sensors? Sensors);
    private sealed record UserDetails(int Id, string DisplayName, string? Phone, string? Email, List<int> DeviceIds);
    private sealed record UserRecord(int Id, string DisplayName, short StatusId);
    private sealed record DeviceRecord(int Id, string? Name, string SerialNumber, int? UserId, short StatusId);
    private sealed record StateRecord(int GpsDeviceId, double? Latitude, double? Longitude, short StatusId, bool IsHidden, short? WarningFlags);
}
