using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using db_model.Gps;
using db_model.Map;
using NetTopologySuite.Geometries;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>GET /api/fleet/devices and /api/fleet/devices/{id}: Fleet ▸ Fleet Status read model. JSON is PascalCase, dates are unix seconds, nulls are omitted.</summary>
[Collection(ApiCollection.Name)]
public sealed class FleetDevicesApiTests : IAsyncLifetime
{
    private static readonly DateTime Comm = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Last = new(2026, 11, 30, 9, 30, 0, DateTimeKind.Utc);
    private static readonly DateTime First = new(2026, 11, 29, 8, 15, 0, DateTimeKind.Utc);

    private readonly ApiFixture _fixture;

    public FleetDevicesApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static long Unix(DateTime utc) => new DateTimeOffset(utc).ToUnixTimeSeconds();

    private async Task<int> AddDeviceAsync(int companyId, string serial, string? name = null, short status = GpsDeviceStatus.Active,
        int providerId = GpsDeviceProvider.Geotab, int? typeId = null, string? data = null,
        DateTime? comm = null, DateTime? last = null, DateTime? first = null, short? mapStatus = null, GpsDeviceWarning warnings = GpsDeviceWarning.None)
    {
        return await _fixture.QueryDbAsync(async db =>
        {
            var device = new GpsDevice { SerialNumber = serial, Name = name, CompanyId = companyId, ProviderId = providerId, TypeId = typeId, StatusId = status };
            db.Set<GpsDevice>().Add(device);
            await db.SaveChangesAsync();
            if (data != null || comm != null || last != null || first != null)
            {
                db.Set<GpsDeviceStateData>().Add(new GpsDeviceStateData
                {
                    GpsDeviceId = device.Id, Data = data ?? "{}",
                    LastCommunicationDeviceDate = comm, LastLocationDeviceDate = last, FirstLocationDeviceDate = first,
                });
            }
            if (mapStatus != null)
            {
                db.Set<GpsDeviceMapState>().Add(new GpsDeviceMapState
                {
                    GpsDeviceId = device.Id, CompanyId = companyId, Location = new Point(-80.0, 40.0) { SRID = 4326 },
                    StatusId = mapStatus.Value, WarningFlags = warnings,
                });
            }
            await db.SaveChangesAsync();
            return device.Id;
        });
    }

    private static async Task<JsonElement> ListAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/fleet/devices");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static JsonElement ById(JsonElement list, int id) =>
        list.EnumerateArray().Single(d => d.GetProperty("Id").GetInt32() == id);

    [Fact]
    public async Task Without_a_token_the_endpoints_answer_401()
    {
        var client = _fixture.CreateClient();
        (await client.GetAsync("/api/fleet/devices")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetAsync("/api/fleet/devices/1")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Only_the_callers_company_is_listed_and_another_companys_device_is_404()
    {
        var (client, companyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var (_, otherCompanyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var mine = await AddDeviceAsync(companyId, "MINE-1");
        var theirs = await AddDeviceAsync(otherCompanyId, "THEIRS-1");

        var list = await ListAsync(client);

        list.EnumerateArray().Select(d => d.GetProperty("Id").GetInt32()).ShouldBe([mine]);
        (await client.GetAsync($"/api/fleet/devices/{mine}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var other = await client.GetAsync($"/api/fleet/devices/{theirs}");
        other.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await other.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().ShouldBe("FleetDeviceNotFound");
    }

    [Fact]
    public async Task An_unknown_id_is_404_with_a_code_and_a_detail()
    {
        var (client, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);

        var response = await client.GetAsync("/api/fleet/devices/999999");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("code").GetString().ShouldBe("FleetDeviceNotFound");
        problem.GetProperty("detail").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Active_and_MobileLogOutInactive_are_listed_other_statuses_are_not()
    {
        var (client, companyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var active = await AddDeviceAsync(companyId, "ACTIVE");
        var loggedOut = await AddDeviceAsync(companyId, "LOGGED-OUT", status: GpsDeviceStatus.MobileLogOutInactive, providerId: GpsDeviceProvider.Mobile);
        var inactive = await AddDeviceAsync(companyId, "INACTIVE", status: GpsDeviceStatus.Inactive);
        var suspended = await AddDeviceAsync(companyId, "SUSPENDED", status: 13);
        var archived = await AddDeviceAsync(companyId, "ARCHIVED", status: 14);

        var list = await ListAsync(client);

        list.EnumerateArray().Select(d => d.GetProperty("Id").GetInt32()).OrderBy(i => i).ShouldBe(new[] { active, loggedOut }.OrderBy(i => i));
        foreach (var id in new[] { inactive, suspended, archived })
        {
            (await client.GetAsync($"/api/fleet/devices/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }
    }

    [Fact]
    public async Task State_fields_are_mapped_from_the_data_json()
    {
        var (client, companyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var id = await AddDeviceAsync(companyId, "ESN-1", name: "Truck 7", typeId: null, comm: Comm, data: """
            {"odometer":{"v":82415000.0,"t":"2026-12-01T10:00:00Z"},"batteryVoltage":{"v":12.6,"t":"2026-12-01T10:00:00Z"},
             "fuelLevel":{"v":43.5,"t":"2026-12-01T10:00:00Z"},"engineFault":{"v":true,"t":"2026-12-01T10:00:00Z"}}
            """);

        var device = ById(await ListAsync(client), id);

        device.GetProperty("Name").GetString().ShouldBe("Truck 7");
        device.GetProperty("SerialNumber").GetString().ShouldBe("ESN-1");
        device.GetProperty("IsMobile").GetBoolean().ShouldBeFalse();
        device.GetProperty("OdometerMeters").GetDouble().ShouldBe(82415000.0);
        device.GetProperty("BatteryVoltage").GetDouble().ShouldBe(12.6);
        device.GetProperty("FuelLevelPercent").GetDouble().ShouldBe(43.5);
        device.GetProperty("EngineFault").GetBoolean().ShouldBeTrue();
        device.TryGetProperty("BatteryPercent", out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData(0.85, 85)]
    [InlineData(1.0, 100)]
    [InlineData(72.0, 72)]
    public async Task Phone_battery_is_a_percentage_whether_the_phone_sent_a_fraction_or_a_percentage(double stored, int expected)
    {
        var (client, companyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var id = await AddDeviceAsync(companyId, "PHONE-1", providerId: GpsDeviceProvider.Mobile, comm: Comm,
            data: "{\"battery\":{\"v\":" + stored.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"t\":\"2026-12-01T10:00:00Z\"}}");

        var device = ById(await ListAsync(client), id);

        device.GetProperty("BatteryPercent").GetInt32().ShouldBe(expected);
        device.GetProperty("IsMobile").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Unknown_state_gives_no_values_and_engine_fault_false()
    {
        var (client, companyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var id = await AddDeviceAsync(companyId, "ESN-2", comm: Comm, data: "[1,2]"); // jsonb only stores valid JSON; an array is not the object the service expects

        var device = ById(await ListAsync(client), id);

        device.GetProperty("EngineFault").GetBoolean().ShouldBeFalse();
        foreach (var name in new[] { "OdometerMeters", "BatteryPercent", "BatteryVoltage", "FuelLevelPercent" })
        {
            device.TryGetProperty(name, out _).ShouldBeFalse(name);
        }
    }

    [Fact]
    public async Task The_three_dates_are_mapped_as_stored()
    {
        var (client, companyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var id = await AddDeviceAsync(companyId, "ESN-3", comm: Comm, last: Last, first: First);

        var device = await GetAsync(client, id);

        device.GetProperty("HasStateData").GetBoolean().ShouldBeTrue();
        device.GetProperty("LastCommunicationDate").GetInt64().ShouldBe(Unix(Comm));
        device.GetProperty("LastLocationDate").GetInt64().ShouldBe(Unix(Last));
        device.GetProperty("FirstLocationDate").GetInt64().ShouldBe(Unix(First));
        ById(await ListAsync(client), id).GetProperty("LastLocationDate").GetInt64().ShouldBe(Unix(Last));
    }

    [Fact]
    public async Task A_device_without_a_state_row_has_HasStateData_false_and_no_dates()
    {
        var (client, companyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var id = await AddDeviceAsync(companyId, "NEW-1");

        var device = await GetAsync(client, id);

        device.GetProperty("HasStateData").GetBoolean().ShouldBeFalse();
        foreach (var name in new[] { "LastCommunicationDate", "LastLocationDate", "FirstLocationDate" })
        {
            device.TryGetProperty(name, out _).ShouldBeFalse(name);
        }
    }

    [Fact]
    public async Task OnMap_is_true_only_for_a_visible_map_state_and_the_warning_flags_come_from_it()
    {
        var (client, companyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var visible = await AddDeviceAsync(companyId, "VISIBLE", mapStatus: GpsDeviceMapStatus.Visible, warnings: GpsDeviceWarning.LowBattery);
        var invisible = await AddDeviceAsync(companyId, "INVISIBLE", mapStatus: GpsDeviceMapStatus.Invisible);
        var missing = await AddDeviceAsync(companyId, "NO-MAP-STATE");

        var list = await ListAsync(client);

        ById(list, visible).GetProperty("OnMap").GetBoolean().ShouldBeTrue();
        ById(list, visible).GetProperty("WarningFlags").GetInt16().ShouldBe((short)GpsDeviceWarning.LowBattery);
        ById(list, invisible).GetProperty("OnMap").GetBoolean().ShouldBeFalse();
        ById(list, missing).GetProperty("OnMap").GetBoolean().ShouldBeFalse();
        ById(list, missing).GetProperty("WarningFlags").GetInt16().ShouldBe((short)0);
    }

    [Fact]
    public async Task A_device_without_a_provider_row_or_type_is_listed_and_name_falls_back_to_the_serial_number()
    {
        var (client, companyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var id = await AddDeviceAsync(companyId, "ESN-4", name: null, providerId: 99);

        var device = ById(await ListAsync(client), id);

        device.GetProperty("Name").GetString().ShouldBe("ESN-4");
        device.TryGetProperty("ProviderName", out _).ShouldBeFalse();
        device.TryGetProperty("TypeName", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Provider_and_type_names_are_joined_when_the_rows_exist()
    {
        var (client, companyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        await _fixture.QueryDbAsync(async db =>
        {
            db.Set<GpsDeviceProvider>().Add(new GpsDeviceProvider { Id = GpsDeviceProvider.Mobile, Name = "Mobile app" });
            await db.SaveChangesAsync();
            return 0;
        });
        var id = await AddDeviceAsync(companyId, "ANDROID-1", providerId: GpsDeviceProvider.Mobile, typeId: GpsDeviceType.MobileAndroid);

        var device = ById(await ListAsync(client), id);

        device.GetProperty("ProviderName").GetString().ShouldBe("Mobile app");
        device.GetProperty("TypeName").GetString().ShouldBe("Android");
    }

    [Fact]
    public async Task The_list_is_sorted_by_last_communication_descending_then_name_with_never_reported_last()
    {
        var (client, companyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var older = await AddDeviceAsync(companyId, "A", name: "Older", comm: Comm.AddDays(-2));
        var never = await AddDeviceAsync(companyId, "B", name: "Aardvark");
        var newer = await AddDeviceAsync(companyId, "C", name: "Newer", comm: Comm);

        var list = await ListAsync(client);

        list.EnumerateArray().Select(d => d.GetProperty("Id").GetInt32()).ShouldBe([newer, older, never]);
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, int id)
    {
        var response = await client.GetAsync($"/api/fleet/devices/{id}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
}
