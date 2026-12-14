using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using api_server.Controllers.Fleet.Services;
using db_model.Gps;
using db_model.Map;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>GET /api/fleet/fuel: Fleet ▸ Fuel read model. JSON is PascalCase, dates are unix seconds, nulls are omitted.</summary>
[Collection(ApiCollection.Name)]
public sealed class FleetFuelApiTests : IAsyncLifetime
{
    private static readonly DateTime Day = new(2026, 10, 28, 0, 0, 0, DateTimeKind.Utc);

    private readonly ApiFixture _fixture;

    public FleetFuelApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static long Unix(DateTime utc) => new DateTimeOffset(utc).ToUnixTimeSeconds();

    private async Task<int> AddDeviceAsync(int companyId, string serial, string? name = null, short status = GpsDeviceStatus.Active, int providerId = GpsDeviceProvider.Geotab)
    {
        return await _fixture.QueryDbAsync(async db =>
        {
            var device = new GpsDevice { SerialNumber = serial, Name = name, CompanyId = companyId, ProviderId = providerId, StatusId = status };
            db.Set<GpsDevice>().Add(device);
            await db.SaveChangesAsync();
            return device.Id;
        });
    }

    private Task AddRowsAsync(int deviceId, params (int Hour, double? Odometer, double? Engine, double? Fuel, double? Idle)[] rows) =>
        _fixture.QueryDbAsync(async db =>
        {
            foreach (var r in rows)
            {
                db.Set<GpsDeviceHourlyTotal>().Add(new GpsDeviceHourlyTotal
                {
                    GpsDeviceId = deviceId, HourUtc = Day.AddHours(r.Hour), Odometer = r.Odometer, EngineHours = r.Engine, FuelTotal = r.Fuel, FuelIdleTotal = r.Idle,
                });
            }
            await db.SaveChangesAsync();
            return 0;
        });

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, DateTime from, DateTime to, int bucketDays = 1) =>
        await client.GetAsync($"/api/fleet/fuel?from={Unix(from)}&to={Unix(to)}&bucketDays={bucketDays}");

    private static async Task<JsonElement> OkAsync(HttpClient client, DateTime from, DateTime to, int bucketDays = 1)
    {
        var response = await GetAsync(client, from, to, bucketDays);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static JsonElement DeviceOf(JsonElement result, int id) => result.GetProperty("Devices").EnumerateArray().Single(d => d.GetProperty("DeviceId").GetInt32() == id);

    [Fact]
    public async Task Without_a_token_the_endpoint_answers_401()
    {
        var response = await GetAsync(_fixture.CreateClient(), Day, Day.AddDays(1));
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Only_the_callers_company_counts_and_phones_and_other_statuses_are_left_out()
    {
        var (client, companyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var (_, otherCompanyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var mine = await AddDeviceAsync(companyId, "MINE");
        var loggedOutVehicle = await AddDeviceAsync(companyId, "LOGGED-OUT", status: GpsDeviceStatus.MobileLogOutInactive);
        var phone = await AddDeviceAsync(companyId, "PHONE", providerId: GpsDeviceProvider.Mobile);
        var archived = await AddDeviceAsync(companyId, "ARCHIVED", status: 14);
        var suspended = await AddDeviceAsync(companyId, "SUSPENDED", status: 13);
        var inactive = await AddDeviceAsync(companyId, "INACTIVE", status: GpsDeviceStatus.Inactive);
        var theirs = await AddDeviceAsync(otherCompanyId, "THEIRS");
        foreach (var id in new[] { mine, loggedOutVehicle, phone, archived, suspended, inactive, theirs })
            await AddRowsAsync(id, (-2, 0, null, 100, 10), (5, 50_000, null, 110, 12));

        var result = await OkAsync(client, Day, Day.AddDays(1));

        result.GetProperty("Devices").EnumerateArray().Select(d => d.GetProperty("DeviceId").GetInt32()).OrderBy(i => i)
            .ShouldBe(new[] { mine, loggedOutVehicle }.OrderBy(i => i));
        result.GetProperty("Totals").GetProperty("DeviceCount").GetInt32().ShouldBe(2);
        result.GetProperty("Totals").GetProperty("FuelLitres").GetDouble().ShouldBe(0 + 10 + 10); // each of the two devices used 10 L
    }

    [Fact]
    public async Task The_name_falls_back_to_the_serial_number()
    {
        var (client, companyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var named = await AddDeviceAsync(companyId, "ESN-1", name: "Truck 7");
        var unnamed = await AddDeviceAsync(companyId, "ESN-2", name: " ");

        var result = await OkAsync(client, Day, Day.AddDays(1));

        DeviceOf(result, named).GetProperty("Name").GetString().ShouldBe("Truck 7");
        DeviceOf(result, unnamed).GetProperty("Name").GetString().ShouldBe("ESN-2");
    }

    [Theory]
    [InlineData("from=1000&to=1000&bucketDays=1", "FleetFuelPeriodInvalid")]                   // to <= from
    [InlineData("from=1000&to=1500&bucketDays=1", "FleetFuelPeriodInvalid")]                   // the same hour after rounding
    [InlineData("from=0&to=40000000&bucketDays=7", "FleetFuelPeriodInvalid")]                   // longer than MaxPeriodDays
    [InlineData("from=0&to=7776000&bucketDays=1", "FleetFuelPeriodInvalid")]                    // 90 daily buckets
    [InlineData("from=0&to=864000&bucketDays=3", "FleetFuelPeriodInvalid")]                     // bucketDays not 1 or 7
    [InlineData("from=0&to=999999999999&bucketDays=1", "FleetFuelPeriodInvalid")]               // not a date
    [InlineData("to=864000&bucketDays=1", "ValidationFailed")]                                  // from missing
    [InlineData("from=0&to=864000", "ValidationFailed")]                                        // bucketDays missing
    [InlineData("from=abc&to=864000&bucketDays=1", "ValidationFailed")]
    public async Task An_invalid_request_is_400_with_a_code(string query, string code)
    {
        var (client, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);

        var response = await client.GetAsync("/api/fleet/fuel?" + query);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("code").GetString().ShouldBe(code);
        if (code == "FleetFuelPeriodInvalid") problem.GetProperty("detail").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task The_range_is_echoed_rounded_and_the_last_bucket_is_clipped()
    {
        var (client, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);

        var result = await OkAsync(client, Day.AddMinutes(20), Day.AddDays(2).AddHours(7).AddMinutes(30));

        result.GetProperty("From").GetInt64().ShouldBe(Unix(Day));
        result.GetProperty("To").GetInt64().ShouldBe(Unix(Day.AddDays(2).AddHours(7)));
        result.GetProperty("BucketDays").GetInt32().ShouldBe(1);
        var buckets = result.GetProperty("Buckets").EnumerateArray().ToList();
        buckets.Count.ShouldBe(3);
        buckets[1].GetProperty("From").GetInt64().ShouldBe(Unix(Day.AddDays(1)));
        buckets[1].GetProperty("To").GetInt64().ShouldBe(Unix(Day.AddDays(2)));
        buckets[2].GetProperty("To").GetInt64().ShouldBe(Unix(Day.AddDays(2).AddHours(7)));
        buckets[2].TryGetProperty("FuelLitres", out _).ShouldBeFalse(); // no device: nulls are omitted
    }

    [Fact]
    public async Task A_device_without_readings_is_counted_but_not_reporting_and_has_no_figures()
    {
        var (client, companyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var silent = await AddDeviceAsync(companyId, "SILENT");
        var active = await AddDeviceAsync(companyId, "ACTIVE");
        await AddRowsAsync(active, (-1, 0, null, 100, null), (3, 20_000, null, 102, null));

        var result = await OkAsync(client, Day, Day.AddDays(1));

        var totals = result.GetProperty("Totals");
        totals.GetProperty("DeviceCount").GetInt32().ShouldBe(2);
        totals.GetProperty("ReportingCount").GetInt32().ShouldBe(1);
        var device = DeviceOf(result, silent);
        device.GetProperty("Coverage").GetInt16().ShouldBe((short)0);
        device.TryGetProperty("FuelLitres", out _).ShouldBeFalse();
        device.GetProperty("Resets").GetInt32().ShouldBe(0);
        DeviceOf(result, active).GetProperty("Coverage").GetInt16().ShouldBe((short)2);
    }

    [Fact]
    public async Task A_company_without_devices_gets_empty_lists_not_an_error()
    {
        var (client, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);

        var result = await OkAsync(client, Day, Day.AddDays(2));

        result.GetProperty("Devices").GetArrayLength().ShouldBe(0);
        result.GetProperty("Totals").GetProperty("DeviceCount").GetInt32().ShouldBe(0);
        result.GetProperty("Buckets").GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public async Task Whole_range_figures_of_each_device_equal_FuelEconomyService_and_the_buckets_add_up()
    {
        var (client, companyId) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var full = await AddDeviceAsync(companyId, "FULL", name: "A full device");
        var partial = await AddDeviceAsync(companyId, "PARTIAL", name: "B starts inside");
        var reset = await AddDeviceAsync(companyId, "RESET", name: "C reset");
        var none = await AddDeviceAsync(companyId, "NONE", name: "D silent");
        await AddRowsAsync(full, (-30, 100_000, 3600, 500, 50), (3, 130_000, 7200, 510, 52), (30, 190_000, 9000, 530, 55), (60, 250_000, 12000, 548, 58), (80, 280_000, 14000, 560, 60));
        await AddRowsAsync(partial, (40, 5_000, 100, 10, 1), (55, 65_000, 900, 18, 2), (70, 80_000, 1500, 22, 2.5));
        await AddRowsAsync(reset, (-5, 900_000, null, 3000, 300), (20, 940_000, null, 3030, 310), (30, 10_000, null, 5, 1), (45, 50_000, null, 20, 3));
        var from = Day;
        var to = Day.AddHours(96);

        var result = await OkAsync(client, from, to);

        List<FuelEconomy> expected;
        using (var scope = _fixture.Services.CreateScope())
        {
            expected = (await scope.ServiceProvider.GetRequiredService<IFuelEconomyService>()
                .CalculateAsync([full, partial, reset, none], from, to, CancellationToken.None)).ToList();
        }
        foreach (var e in expected)
        {
            var dto = DeviceOf(result, e.GpsDeviceId);
            dto.GetProperty("Coverage").GetInt16().ShouldBe(e.Coverage switch { FuelEconomyCoverage.None => (short)0, FuelEconomyCoverage.Partial => (short)1, _ => (short)2 });
            double? get(string name) => dto.TryGetProperty(name, out var v) ? v.GetDouble() : null;
            get("DistanceMetres").ShouldBe(e.DistanceMetres);
            get("EngineSeconds").ShouldBe(e.EngineSeconds);
            get("FuelLitres").ShouldBe(e.FuelLitres);
            get("IdleFuelLitres").ShouldBe(e.IdleFuelLitres);
            get("LitresPer100Km").ShouldBe(e.LitresPer100Km);
            get("IdleShare").ShouldBe(e.IdleShare);
            dto.GetProperty("Resets").GetInt32().ShouldBe(e.Resets);
        }
        expected.Single(e => e.GpsDeviceId == partial).Coverage.ShouldBe(FuelEconomyCoverage.Partial);
        expected.Single(e => e.GpsDeviceId == reset).Resets.ShouldBeGreaterThan(0);

        // The fleet totals are the sums of the devices; the buckets add up to them (a reset skips a step in both).
        var totals = result.GetProperty("Totals");
        totals.GetProperty("FuelLitres").GetDouble().ShouldBe(expected.Sum(e => e.FuelLitres ?? 0), 1e-6);
        totals.GetProperty("DistanceMetres").GetDouble().ShouldBe(expected.Sum(e => e.DistanceMetres ?? 0), 1e-6);
        var buckets = result.GetProperty("Buckets").EnumerateArray().ToList();
        buckets.Count.ShouldBe(4);
        buckets.Sum(b => b.TryGetProperty("FuelLitres", out var v) ? v.GetDouble() : 0).ShouldBe(totals.GetProperty("FuelLitres").GetDouble(), 1e-6);
        buckets.Sum(b => b.TryGetProperty("DistanceMetres", out var v) ? v.GetDouble() : 0).ShouldBe(totals.GetProperty("DistanceMetres").GetDouble(), 1e-6);
    }
}
