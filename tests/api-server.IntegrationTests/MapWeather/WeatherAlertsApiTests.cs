using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using api_server.CompanyMap;
using db_model.Companies;
using db_model.Gps;
using db_model.Map;
using db_model.UserManagement;
using db_model.WeatherAlerts;
using Microsoft.EntityFrameworkCore;
using exs.Database.Commons.Interfaces;
using api_server.WeatherAlerts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using Shouldly;

namespace api_server.IntegrationTests.MapWeather;

/// <summary>GET /api/weather-alerts/refs, /areas, /{id}/area and /{id} (v2 plan S4 refs and S5).</summary>
[Collection(ApiCollection.Name)]
public sealed class WeatherAlertsApiTests : IAsyncLifetime
{
    private const string Url = "/api/company/map-context";
    private readonly ApiFixture _fixture;

    public WeatherAlertsApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task EveryEndpointNeedsASignedInUser()
    {
        var client = _fixture.CreateClient();
        foreach (var path in new[] { "/api/weather-alerts/refs", "/api/weather-alerts/areas", "/api/weather-alerts/1/area", "/api/weather-alerts/1" })
        {
            (await client.GetAsync(path)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized, path);
        }
    }

    [Fact]
    public async Task Refs_HaveKindsLevelsWithColoursAndSeverities_AndAnETagGives304()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);

        var response = await client.GetAsync("/api/weather-alerts/refs");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var kinds = json.RootElement.GetProperty("Kinds");
        kinds.EnumerateArray().Any(k => k.GetProperty("Id").GetInt16() == WeatherAlertEventKind.Tornado && k.GetProperty("Name").GetString() == "Tornado").ShouldBeTrue();
        var levels = json.RootElement.GetProperty("Levels").EnumerateArray().ToList();
        levels.Count.ShouldBe(6);
        levels.ShouldAllBe(l => System.Text.RegularExpressions.Regex.IsMatch(l.GetProperty("Color").GetString()!, "^#[0-9A-F]{6}$"));
        levels.Select(l => l.GetProperty("Color").GetString()).Distinct().Count().ShouldBeGreaterThan(4);
        json.RootElement.GetProperty("Severities").GetArrayLength().ShouldBe(5);
        var etag = response.Headers.ETag.ShouldNotBeNull().Tag;

        var again = new HttpRequestMessage(HttpMethod.Get, "/api/weather-alerts/refs");
        again.Headers.IfNoneMatch.ParseAdd(etag);
        (await client.SendAsync(again)).StatusCode.ShouldBe(HttpStatusCode.NotModified);
    }

    [Fact]
    public async Task Refs_CarryTheMapIconKeysOfEveryKindAndLevel()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);

        using var json = JsonDocument.Parse(await (await client.GetAsync("/api/weather-alerts/refs")).Content.ReadAsStringAsync());

        var kinds = json.RootElement.GetProperty("Kinds").EnumerateArray().ToList();
        kinds.Count.ShouldBe(23);
        foreach (var kind in kinds)
        {
            var id = kind.GetProperty("Id").GetInt16();
            kind.GetProperty("MapIconKindId").GetInt16().ShouldBe((short)(200 + id));
            kind.GetProperty("MapIconKindKey").GetString().ShouldBe(db_model.MapIcons.MapIconWeatherCatalog.Kinds.Single(k => k.AlertKindId == id).Key);
        }
        var levels = json.RootElement.GetProperty("Levels").EnumerateArray().ToList();
        levels.Count.ShouldBe(6);
        foreach (var level in levels)
        {
            var id = level.GetProperty("Id").GetInt16();
            level.GetProperty("MapIconStateId").GetInt16().ShouldBe((short)(200 + id));
            level.GetProperty("MapIconStateKey").GetString().ShouldBe(db_model.MapIcons.MapIconWeatherCatalog.Levels.Single(l => l.LevelId == id).Key);
        }
        levels.Single(l => l.GetProperty("Id").GetInt16() == WeatherAlertLevel.Warning).GetProperty("MapIconStateKey").GetString().ShouldBe("warning");
    }

    [Fact]
    public async Task Areas_AreOneFeatureCollectionOfTheActiveShapes_WithOnlyIdAndVersion_MarineFlagAndETag()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var land = await AddAlertAsync("Land");
        var sea = await AddAlertAsync("Sea", marine: true);
        await AddAlertAsync("No area", withArea: false);
        await AddAlertAsync("Ended", ended: true);

        var response = await client.GetAsync("/api/weather-alerts/areas");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/geo+json");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("type").GetString().ShouldBe("FeatureCollection");
        var features = json.RootElement.GetProperty("features").EnumerateArray().ToList();
        features.Select(f => f.GetProperty("properties").GetProperty("id").GetInt32()).ShouldBe(new[] { land, sea }, ignoreOrder: true);
        var first = features[0];
        first.GetProperty("properties").EnumerateObject().Select(p => p.Name).ShouldBe(["id", "areaVersion"]);
        first.GetProperty("properties").GetProperty("areaVersion").GetInt32().ShouldBe(3);
        first.GetProperty("geometry").GetProperty("type").GetString().ShouldBe("MultiPolygon");
        var firstPoint = first.GetProperty("geometry").GetProperty("coordinates")[0][0][0];
        firstPoint[0].GetDouble().ShouldBe(-88.0);   // [lon, lat]
        firstPoint[1].GetDouble().ShouldBe(41.0);

        var withoutMarine = await client.GetAsync("/api/weather-alerts/areas?includeMarine=false");
        using var noSea = JsonDocument.Parse(await withoutMarine.Content.ReadAsStringAsync());
        noSea.RootElement.GetProperty("features").GetArrayLength().ShouldBe(1);

        // ETag: the same version gives 304; a change of an alert's version, or the other marine setting, does not.
        var etag = response.Headers.ETag.ShouldNotBeNull().Tag;
        (await GetWithEtagAsync(client, "/api/weather-alerts/areas", etag)).StatusCode.ShouldBe(HttpStatusCode.NotModified);
        (await GetWithEtagAsync(client, "/api/weather-alerts/areas?includeMarine=false", etag)).StatusCode.ShouldBe(HttpStatusCode.OK);
        withoutMarine.Headers.ETag!.Tag.ShouldNotBe(etag);
        await _fixture.QueryDbAsync(db => db.Set<WeatherAlert>().Where(a => a.Id == land).ExecuteUpdateAsync(s => s.SetProperty(a => a.AreaVersion, 4)));
        (await GetWithEtagAsync(client, "/api/weather-alerts/areas", etag)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Areas_AreGzippedWhenTheClientAccepts_AndSmallerForARealisticShape()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var big = await AddAlertAsync("Detailed shape", ring: Circle(-87.5, 41.5, 0.5, 3000));
        var plain = await (await client.GetAsync("/api/weather-alerts/areas")).Content.ReadAsByteArrayAsync();

        var request = new HttpRequestMessage(HttpMethod.Get, "/api/weather-alerts/areas");
        request.Headers.AcceptEncoding.ParseAdd("gzip");
        using var noAuto = new HttpClient(new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.None }) { BaseAddress = client.BaseAddress };
        var raw = await RawGzipAsync(client, "/api/weather-alerts/areas");

        raw.Encoding.ShouldBe("gzip");
        raw.Length.ShouldBeLessThan(plain.Length / 2);
        using var unzipped = new GZipStream(new MemoryStream(raw.Body), CompressionMode.Decompress);
        using var reader = new MemoryStream();
        unzipped.CopyTo(reader);
        reader.ToArray().Length.ShouldBe(plain.Length);
        Console.WriteLine($"[S5 size] areas, one 3000-vertex shape: {plain.Length / 1024.0:0.0} KB plain, {raw.Length / 1024.0:0.0} KB gzip");
        big.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Area_IsTheFullShape_ImmutableForTheRightVersion_AndRevalidatedOtherwise_And404WithoutAnArea()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var alert = await AddAlertAsync("Blizzard Warning");
        var noArea = await AddAlertAsync("No area", withArea: false);

        var current = await client.GetAsync($"/api/weather-alerts/{alert}/area?v=3");
        var stale = await client.GetAsync($"/api/weather-alerts/{alert}/area?v=2");
        var none = await client.GetAsync($"/api/weather-alerts/{alert}/area");

        current.StatusCode.ShouldBe(HttpStatusCode.OK);
        current.Headers.CacheControl!.ToString().ShouldBe("public, max-age=31536000, immutable");
        using var json = JsonDocument.Parse(await current.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("type").GetString().ShouldBe("Feature");
        json.RootElement.GetProperty("properties").GetProperty("areaVersion").GetInt32().ShouldBe(3);
        json.RootElement.GetProperty("geometry").GetProperty("type").GetString().ShouldBe("MultiPolygon");
        stale.Headers.CacheControl!.ToString().ShouldNotContain("immutable");
        none.Headers.CacheControl!.ToString().ShouldNotContain("immutable");
        (await client.GetAsync($"/api/weather-alerts/{noArea}/area")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.GetAsync("/api/weather-alerts/999999/area")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Area_OfAVeryLargeShape_IsSimplified_ButTheAreasCollectionKeepsTheStoredSimplification()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var alert = await AddAlertAsync("Huge", ring: Circle(-87.5, 41.5, 1.0, 30_000));

        var response = await client.GetAsync($"/api/weather-alerts/{alert}/area?v=3");

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var points = json.RootElement.GetProperty("geometry").GetProperty("coordinates")[0][0].GetArrayLength();
        points.ShouldBeLessThan(30_001 / 4);
        points.ShouldBeGreaterThan(50);
        Console.WriteLine($"[S5 size] single area, 30000 vertices stored -> {points} after simplification, {response.Content.Headers.ContentLength / 1024.0:0.0} KB");
    }

    [Fact]
    public async Task Details_HaveTheTextBothLanguagesAndTheFacts_AndOnlyTheCallersVisibleVehiclesNowOrLeftWithin24Hours()
    {
        var companyId = await CreateCompanyAsync();
        var other = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var alert = await AddAlertAsync("Blizzard Warning");
        var inside = await AddDeviceAsync(companyId, -87.5, 41.5);
        var recentlyLeft = await AddDeviceAsync(companyId, -87.4, 41.5);
        var longGone = await AddDeviceAsync(companyId, -87.3, 41.5);
        var secret = await AddDeviceAsync(companyId, -87.2, 41.5);
        var foreign = await AddDeviceAsync(other, -87.1, 41.5);
        await SetDevicePrivacyAsync(secret, 1);
        await AddStayAsync(alert, inside, companyId);
        var left = await AddStayAsync(alert, recentlyLeft, companyId);
        var old = await AddStayAsync(alert, longGone, companyId);
        await AddStayAsync(alert, secret, companyId);
        await AddStayAsync(alert, foreign, other);
        await _fixture.QueryDbAsync(async db =>
        {
            await db.Set<WeatherAlertDevice>().Where(d => d.Id == left).ExecuteUpdateAsync(s => s.SetProperty(d => d.LeftDate, DateTime.UtcNow.AddHours(-2)).SetProperty(d => d.LeftReasonId, WeatherAlertDeviceLeftReason.DroveOut));
            await db.Set<WeatherAlertDevice>().Where(d => d.Id == old).ExecuteUpdateAsync(s => s.SetProperty(d => d.LeftDate, DateTime.UtcNow.AddHours(-30)).SetProperty(d => d.LeftReasonId, WeatherAlertDeviceLeftReason.DroveOut));
            await db.Set<WeatherAlert>().Where(a => a.Id == alert).ExecuteUpdateAsync(s => s
                .SetProperty(a => a.HeadlineFr, "Avertissement de blizzard").SetProperty(a => a.DescriptionFr, "Description en français").SetProperty(a => a.InstructionsFr, "Restez chez vous"));
            return 0;
        });

        var response = await client.GetAsync($"/api/weather-alerts/{alert}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        root.GetProperty("Description").GetString().ShouldBe("Secret long description that must not be in the map answer.");
        root.GetProperty("Instructions").GetString().ShouldBe("Secret instructions.");
        root.GetProperty("HeadlineFr").GetString().ShouldBe("Avertissement de blizzard");
        root.GetProperty("DescriptionFr").GetString().ShouldBe("Description en français");
        root.GetProperty("InstructionsFr").GetString().ShouldBe("Restez chez vous");
        root.GetProperty("Sender").GetString().ShouldBe("NWS");
        root.GetProperty("Urgency").GetString().ShouldBe("Expected");
        root.GetProperty("Certainty").GetString().ShouldBe("Likely");
        root.GetProperty("LevelId").GetInt16().ShouldBe(WeatherAlertLevel.Warning);
        root.GetProperty("SeverityId").GetInt16().ShouldBe(WeatherAlertSeverity.Severe);
        var devices = root.GetProperty("Devices").EnumerateArray().ToList();
        devices.Select(d => d.GetProperty("GpsDeviceId").GetInt32()).ShouldBe(new[] { inside, recentlyLeft }, ignoreOrder: true);
        devices.Single(d => d.GetProperty("GpsDeviceId").GetInt32() == inside).TryGetProperty("LeftDate", out _).ShouldBeFalse();
        devices.Single(d => d.GetProperty("GpsDeviceId").GetInt32() == recentlyLeft).TryGetProperty("LeftDate", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Details_OfAnAlertThatEndedLongAgoOrDoesNotExist_Is404()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var ended = await AddAlertAsync("Old", ended: true);
        await _fixture.QueryDbAsync(db => db.Set<WeatherAlert>().Where(a => a.Id == ended).ExecuteUpdateAsync(s => s.SetProperty(a => a.EndedDate, DateTime.UtcNow.AddDays(-3))));
        var recent = await AddAlertAsync("Just ended", ended: true);

        (await client.GetAsync($"/api/weather-alerts/{ended}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.GetAsync($"/api/weather-alerts/{recent}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/api/weather-alerts/999999")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ACallerWhoIsNotAMember_Gets403_AndAnUnavailableCompany410_OnAreasAreaAndDetails_ButRefsStayOpen()
    {
        var companyId = await CreateCompanyAsync();
        var alert = await AddAlertAsync("Blizzard Warning");
        var (outsider, _) = await ClientForAsync(companyId, moveCaller: false);   // the token names the company, the user is in the public one
        var mission = await CreateCompanyAsync(kind: CompanyKind.SingleMissionHolder);
        var (gone, _) = await ClientForAsync(mission);

        foreach (var path in new[] { "/api/weather-alerts/areas", $"/api/weather-alerts/{alert}/area", $"/api/weather-alerts/{alert}" })
        {
            (await outsider.GetAsync(path)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, path);
            (await gone.GetAsync(path)).StatusCode.ShouldBe(HttpStatusCode.Gone, path);
        }
        (await outsider.GetAsync("/api/weather-alerts/refs")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static async Task<HttpResponseMessage> GetWithEtagAsync(HttpClient client, string path, string etag)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.IfNoneMatch.ParseAdd(etag);
        return await client.SendAsync(request);
    }

    private sealed record RawAnswer(string? Encoding, byte[] Body) { public int Length => Body.Length; }

    private async Task<RawAnswer> RawGzipAsync(HttpClient authorised, string path)
    {
        // The test server's handler may decompress for us; this client keeps the bytes as sent.
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.AcceptEncoding.ParseAdd("gzip");
        request.Headers.Authorization = authorised.DefaultRequestHeaders.Authorization;
        var response = await authorised.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return new RawAnswer(response.Content.Headers.ContentEncoding.FirstOrDefault(), await response.Content.ReadAsByteArrayAsync());
    }

    private static LinearRing Circle(double lon, double lat, double radius, int vertices)
    {
        var points = new List<Coordinate>();
        for (var i = 0; i < vertices; i++)
        {
            var angle = 2 * Math.PI * i / vertices;
            // a wobbly edge so the simplifier has something to do
            var r = radius * (1 + 0.003 * Math.Sin(angle * 40));
            points.Add(new Coordinate(lon + r * Math.Cos(angle), lat + r * Math.Sin(angle)));
        }
        points.Add(points[0].Copy());
        return new LinearRing(points.ToArray());
    }

    [Fact]
    public async Task Details_ListNearbyVehiclesToo_WithTheirDistance_AndNeverAHiddenOne()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var alert = await AddAlertAsync("Blizzard Warning");
        var inside = await AddDeviceAsync(companyId, -87.5, 41.5);
        var nearby = await AddDeviceAsync(companyId, -87.4, 41.5);
        var hiddenNearby = await AddDeviceAsync(companyId, -87.3, 41.5);
        await SetDevicePrivacyAsync(hiddenNearby, 1);
        await AddStayAsync(alert, inside, companyId);
        await AddStayAsync(alert, nearby, companyId, WeatherAlertProximity.Nearby, distanceM: 8_500, approaching: true);
        await AddStayAsync(alert, hiddenNearby, companyId, WeatherAlertProximity.Nearby, distanceM: 2_000);

        var response = await client.GetAsync($"/api/weather-alerts/{alert}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var devices = json.RootElement.GetProperty("Devices").EnumerateArray().ToList();
        devices.Select(d => d.GetProperty("GpsDeviceId").GetInt32()).ShouldBe(new[] { inside, nearby }, ignoreOrder: true);
        var near = devices.Single(d => d.GetProperty("GpsDeviceId").GetInt32() == nearby);
        near.GetProperty("ProximityId").GetInt16().ShouldBe(WeatherAlertProximity.Nearby);
        near.GetProperty("DistanceM").GetInt32().ShouldBe(8_500);
        near.GetProperty("IsApproaching").GetBoolean().ShouldBeTrue();
        near.TryGetProperty("InsideEnteredDate", out _).ShouldBeFalse();
        var inn = devices.Single(d => d.GetProperty("GpsDeviceId").GetInt32() == inside);
        inn.GetProperty("ProximityId").GetInt16().ShouldBe(WeatherAlertProximity.Inside);
        inn.TryGetProperty("DistanceM", out _).ShouldBeFalse();
        inn.TryGetProperty("InsideEnteredDate", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Areas_LeaveAnAlertThatPassedItsEnd_AndTheETagChanges_WithoutAnyFeederWrite()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var land = await AddAlertAsync("Land");
        var expires = await AddAlertAsync("Expires");
        var noDates = await AddAlertAsync("No end dates");
        await SetEndsAsync(expires, DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(1));
        await SetEndsAsync(noDates, null, null);

        var before = await client.GetAsync("/api/weather-alerts/areas");
        using (var json = JsonDocument.Parse(await before.Content.ReadAsStringAsync()))
        {
            json.RootElement.GetProperty("features").EnumerateArray().Select(f => f.GetProperty("id").GetInt32()).ShouldBe(new[] { land, expires }, ignoreOrder: true);
        }
        var etag = before.Headers.ETag.ShouldNotBeNull().Tag;
        (await GetWithEtagAsync(client, "/api/weather-alerts/areas", etag)).StatusCode.ShouldBe(HttpStatusCode.NotModified);

        // The end time passes (emulated); the feeder writes nothing, the ETag is made from the active set, so the client is not told "not modified".
        await SetEndsAsync(expires, DateTime.UtcNow.AddSeconds(-1), DateTime.UtcNow.AddSeconds(-1));
        var after = await GetWithEtagAsync(client, "/api/weather-alerts/areas", etag);

        after.StatusCode.ShouldBe(HttpStatusCode.OK);
        after.Headers.ETag!.Tag.ShouldNotBe(etag);
        using var json2 = JsonDocument.Parse(await after.Content.ReadAsStringAsync());
        json2.RootElement.GetProperty("features").EnumerateArray().Select(f => f.GetProperty("id").GetInt32()).ShouldBe([land]);
    }

    [Fact]
    public async Task Details_OfAnAlertPastItsEnd_AreReadableFor24Hours_ThenNotFound_AndAnAlertWithNoEndDatesCountsFromItsLastMessage()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var justOver = await AddAlertAsync("Over a minute ago");
        var longOver = await AddAlertAsync("Over 3 days ago");
        var noDatesNew = await AddAlertAsync("No dates, message now");
        var noDatesOld = await AddAlertAsync("No dates, message 3 days ago");
        await SetEndsAsync(justOver, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(-1));
        await SetEndsAsync(longOver, DateTime.UtcNow.AddDays(-3), DateTime.UtcNow.AddDays(-3));
        await SetEndsAsync(noDatesNew, null, null);
        await SetEndsAsync(noDatesOld, null, null);
        await _fixture.QueryDbAsync(db => db.Set<WeatherAlert>().Where(a => a.Id == noDatesOld).ExecuteUpdateAsync(s => s.SetProperty(a => a.LastSentDate, DateTime.UtcNow.AddDays(-3))));

        (await client.GetAsync($"/api/weather-alerts/{justOver}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync($"/api/weather-alerts/{longOver}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.GetAsync($"/api/weather-alerts/{noDatesNew}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync($"/api/weather-alerts/{noDatesOld}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Details_StartDate_IsTheOnset_ElseTheEffectiveDate_ElseTheFirstMessage()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        static DateTime Whole(DateTime d) => d.AddTicks(-(d.Ticks % TimeSpan.TicksPerSecond));
        var onset = Whole(DateTime.UtcNow.AddHours(30));
        var effective = Whole(DateTime.UtcNow.AddHours(20));
        var firstSent = Whole(DateTime.UtcNow.AddHours(-4));
        var a1 = await AddAlertAsync("Onset");
        var a2 = await AddAlertAsync("Effective");
        var a3 = await AddAlertAsync("First message");
        await _fixture.QueryDbAsync(db => db.Set<WeatherAlert>().Where(a => a.Id == a1).ExecuteUpdateAsync(s => s
            .SetProperty(a => a.OnsetDate, onset).SetProperty(a => a.EffectiveDate, effective).SetProperty(a => a.FirstSentDate, firstSent)));
        await _fixture.QueryDbAsync(db => db.Set<WeatherAlert>().Where(a => a.Id == a2).ExecuteUpdateAsync(s => s
            .SetProperty(a => a.OnsetDate, (DateTime?)null).SetProperty(a => a.EffectiveDate, effective).SetProperty(a => a.FirstSentDate, firstSent)));
        await _fixture.QueryDbAsync(db => db.Set<WeatherAlert>().Where(a => a.Id == a3).ExecuteUpdateAsync(s => s
            .SetProperty(a => a.OnsetDate, (DateTime?)null).SetProperty(a => a.EffectiveDate, (DateTime?)null).SetProperty(a => a.FirstSentDate, firstSent)));

        async Task<long> StartOf(int id)
        {
            using var json = JsonDocument.Parse(await (await client.GetAsync($"/api/weather-alerts/{id}")).Content.ReadAsStringAsync());
            return json.RootElement.GetProperty("StartDate").GetInt64();
        }
        long Unix(DateTime d) => new DateTimeOffset(d, TimeSpan.Zero).ToUnixTimeSeconds();
        (await StartOf(a1)).ShouldBe(Unix(onset));
        (await StartOf(a2)).ShouldBe(Unix(effective));
        (await StartOf(a3)).ShouldBe(Unix(firstSent));
    }

    [Fact]
    public async Task Status_NeedsASignedInMember_AndAnEmptyFeederStateIsStaleWithBothReasons_NotAnError()
    {
        (await _fixture.CreateClient().GetAsync("/api/weather-alerts/status")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);

        var response = await client.GetAsync("/api/weather-alerts/status");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("Stale").GetBoolean().ShouldBeTrue();
        json.RootElement.GetProperty("StaleReasons").EnumerateArray().Select(r => r.GetString()).ShouldBe(["LifecycleStale", "OpenWeatherInboxStale"]);
        json.RootElement.TryGetProperty("LifecycleLastSuccess", out _).ShouldBeFalse();   // nulls are omitted from the JSON
        json.RootElement.TryGetProperty("OpenWeatherInboxNewest", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Status_IsFreshWhenBothAreRecent_StaleForTheOldOne_AndTheAnswerIsKeptFor30Seconds()
    {
        var companyId = await CreateCompanyAsync();
        await ClientForAsync(companyId);   // makes the test user an active member of the company
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var scope = _fixture.Services.CreateScope();
        var cache = new WeatherAlertStatusCache(clock);
        var service = new WeatherAlertStatusService(scope.ServiceProvider.GetRequiredService<IRepository>(), clock, cache,
            Options.Create(new WeatherAlertsOptions { FeederStaleSeconds = 180, OpenWeatherStaleMinutes = 30 }));
        async Task<WeatherAlertStatusDto> Read() => (await service.GetAsync(_fixture.TestUserId, companyId, CancellationToken.None)).Value!;

        // Fresh: the lifecycle job succeeded 20 s ago, the newest push is 5 minutes old.
        await SetFeedAsync(lifecycleSuccess: clock.GetUtcNow().UtcDateTime.AddSeconds(-20), newestPush: clock.GetUtcNow().UtcDateTime.AddMinutes(-5));
        var fresh = await Read();
        fresh.Stale.ShouldBeFalse();
        fresh.StaleReasons.ShouldBeEmpty();
        fresh.LifecycleLastSuccess.ShouldNotBeNull();
        fresh.OpenWeatherInboxNewest.ShouldNotBeNull();

        // The data goes stale in the database, but the answer is kept for 30 s...
        await SetFeedAsync(lifecycleSuccess: clock.GetUtcNow().UtcDateTime.AddMinutes(-10), newestPush: clock.GetUtcNow().UtcDateTime.AddHours(-2));
        clock.Advance(TimeSpan.FromSeconds(29));
        (await Read()).Stale.ShouldBeFalse();

        // ... and after that the new state shows: both reasons.
        clock.Advance(TimeSpan.FromSeconds(2));
        var stale = await Read();
        stale.Stale.ShouldBeTrue();
        stale.StaleReasons.ShouldBe(["LifecycleStale", "OpenWeatherInboxStale"]);

        // Only the lifecycle job is behind: one reason (the thresholds are the setting values, 180 s and 30 min).
        await SetFeedAsync(lifecycleSuccess: clock.GetUtcNow().UtcDateTime.AddSeconds(-181), newestPush: clock.GetUtcNow().UtcDateTime.AddMinutes(-29));
        clock.Advance(TimeSpan.FromSeconds(31));
        (await Read()).StaleReasons.ShouldBe(["LifecycleStale"]);

        // Only the inbox is behind (the lifecycle success is 140 s old now, 171 s when the answer is read again: still inside 180 s).
        await SetFeedAsync(lifecycleSuccess: clock.GetUtcNow().UtcDateTime.AddSeconds(-140), newestPush: clock.GetUtcNow().UtcDateTime.AddMinutes(-31));
        clock.Advance(TimeSpan.FromSeconds(31));
        (await Read()).StaleReasons.ShouldBe(["OpenWeatherInboxStale"]);
    }

    private Task SetFeedAsync(DateTime lifecycleSuccess, DateTime newestPush) =>
        _fixture.QueryDbAsync(async db =>
        {
            await db.Set<WeatherAlertFeedState>().ExecuteDeleteAsync();
            await db.Set<WeatherAlertInbox>().ExecuteDeleteAsync();
            db.Add(new WeatherAlertFeedState { Job = "lifecycle", LastAttemptDate = lifecycleSuccess, LastSuccessDate = lifecycleSuccess, LatestUpdate = DateTime.UtcNow });
            db.Add(new WeatherAlertFeedState { Job = "openweather", LastAttemptDate = DateTime.UtcNow.AddYears(-1), LastSuccessDate = DateTime.UtcNow.AddYears(-1), LatestUpdate = DateTime.UtcNow });   // other jobs do not count
            db.Add(new WeatherAlertInbox { Body = "{}", SourceId = WeatherAlertInboxSource.Relay, ReceivedDate = newestPush.AddHours(-3), LatestUpdate = DateTime.UtcNow });
            db.Add(new WeatherAlertInbox { Body = "{}", SourceId = WeatherAlertInboxSource.Relay, ReceivedDate = newestPush, LatestUpdate = DateTime.UtcNow });
            await db.SaveChangesAsync();
            return 0;
        });

    private Task SetEndsAsync(int alertId, DateTime? end, DateTime? expiration) =>
        _fixture.QueryDbAsync(db => db.Set<WeatherAlert>().Where(a => a.Id == alertId)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.EndDate, end).SetProperty(a => a.ExpirationDate, expiration)));

    // ── helpers ────────────────────────────────────────────────────────────────────────────────

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private sealed record AlertRow(int Id, short ProviderId, short EventKindId, short LevelId, short SeverityId, bool IsMarine, string? Headline, string? AreaDescription,
        double? IconLat, double? IconLon, double? BboxMinLon, double? BboxMinLat, double? BboxMaxLon, double? BboxMaxLat, int AreaVersion, bool HasArea);
    private sealed record StayRow(long Id, int WeatherAlertId, int GpsDeviceId, long EnteredDate, short ProximityId, long? InsideEnteredDate, int? DistanceM, bool IsApproaching);
    private sealed record WeatherDelta(long DbLastUpdate, bool? DoReloadAll, string? MemberSetHash, List<AlertRow>? WeatherAlerts, List<int>? RemovedWeatherAlertIds,
        List<StayRow>? WeatherAlertDevices, List<long>? RemovedWeatherAlertDeviceIds);

    private static async Task<WeatherDelta> ReadAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return JsonSerializer.Deserialize<WeatherDelta>(await response.Content.ReadAsStringAsync(), Json)!;
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, long? cursor = null, string? hash = null, bool? includeMarine = null, bool? includeAlerts = null) =>
        await client.PostAsJsonAsync(Url, new { DbLastUpdate = cursor, MemberSetHash = hash, IncludeMarine = includeMarine, IncludeWeatherAlerts = includeAlerts });

    /// <summary>The service re-sends anything changed within a few seconds of the cursor; tests move every LatestUpdate into the past first.</summary>
    private Task BackdateAsync() =>
        _fixture.QueryDbAsync(async db =>
        {
            foreach (var table in new[] { "user", "gps_device", "gps_device_map_state", "user_location_privacy", "gps_device_location_privacy", "weather_alert", "weather_alert_device" })
            {
                await db.Database.ExecuteSqlRawAsync(
                    $"ALTER TABLE \"{table}\" DISABLE TRIGGER USER; UPDATE \"{table}\" SET \"LatestUpdate\" = now() - interval '1 hour'; ALTER TABLE \"{table}\" ENABLE TRIGGER USER;");
            }
            return 0;
        });

    private static WeatherAlert NewAlert(string headline, bool marine = false, bool withArea = true, bool ended = false, string? areaDescription = null, int headlineLength = 0)
    {
        var alert = new WeatherAlert
        {
            ProviderId = WeatherAlertProvider.Nws,
            FirstProviderMessageId = "urn:test:" + Guid.NewGuid().ToString("N"),
            CurrentProviderMessageId = "urn:test:" + Guid.NewGuid().ToString("N"),
            EventTypeId = 11,   // Blizzard Warning (seeded)
            EventKindId = WeatherAlertEventKind.WinterStorm,
            LevelId = WeatherAlertLevel.Warning,
            SeverityId = WeatherAlertSeverity.Severe,
            UrgencyId = WeatherAlertUrgency.Expected,
            CertaintyId = WeatherAlertCertainty.Likely,
            CategoryId = WeatherAlertCategory.Met,
            IsMarine = marine,
            Headline = headline,
            Description = "Secret long description that must not be in the map answer.",
            Instructions = "Secret instructions.",
            AreaDescription = areaDescription ?? "Cook County",
            FirstSentDate = DateTime.UtcNow,
            LastSentDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddHours(12),
            ExpirationDate = DateTime.UtcNow.AddHours(12),
            AreaVersion = 3,
        };
        if (ended)
        {
            alert.EndedDate = DateTime.UtcNow.AddMinutes(-5);
            alert.EndReasonId = WeatherAlertEndReason.Expired;
        }
        if (withArea)
        {
            var ring = new LinearRing([new Coordinate(-88, 41), new Coordinate(-87, 41), new Coordinate(-87, 42), new Coordinate(-88, 42), new Coordinate(-88, 41)]);
            var area = new MultiPolygon([new Polygon(ring)]) { SRID = 4326 };
            alert.Area = area;
            alert.AreaSimplified = area;
            alert.IconPoint = new Point(-87.5, 41.5) { SRID = 4326 };
            alert.AreaSourceId = WeatherAlertAreaSource.Polygons;
            alert.BboxMinLongitude = -88; alert.BboxMinLatitude = 41; alert.BboxMaxLongitude = -87; alert.BboxMaxLatitude = 42;
        }
        return alert;
    }

    private Task<int> AddAlertAsync(string headline, bool marine = false, bool withArea = true, bool ended = false, LinearRing? ring = null) =>
        _fixture.QueryDbAsync(async db =>
        {
            var alert = NewAlert(headline, marine, withArea, ended);
            if (ring != null)
            {
                var area = new MultiPolygon([new Polygon(ring)]) { SRID = 4326 };
                alert.Area = area;
                alert.AreaSimplified = area;
            }
            db.Add(alert);
            await db.SaveChangesAsync();
            return alert.Id;
        });

    private Task<long> AddStayAsync(int alertId, int deviceId, int companyId, short proximity = WeatherAlertProximity.Inside, int? distanceM = null, bool approaching = false) =>
        _fixture.QueryDbAsync(async db =>
        {
            var entered = DateTime.UtcNow.AddMinutes(-10);
            var inside = proximity == WeatherAlertProximity.Inside;
            var stay = new WeatherAlertDevice
            {
                WeatherAlertId = alertId, GpsDeviceId = deviceId, CompanyId = companyId, EnteredDate = entered,
                EnteredLocation = new Point(-87.5, 41.5) { SRID = 4326 }, LastSeenInsideDate = DateTime.UtcNow, AreaVersion = 3,
                ProximityId = proximity, InsideEnteredDate = inside ? entered : null, DistanceM = inside ? null : distanceM, IsApproaching = !inside && approaching,
            };
            db.Add(stay);
            await db.SaveChangesAsync();
            return stay.Id;
        });

    private async Task<(HttpClient Client, int CallerId)> ClientForAsync(int companyId, bool moveCaller = true)
    {
        var client = _fixture.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth_cookie/portal_login", new { UserName = ApiFixture.TestUserName, Password = ApiFixture.TestPassword });
        login.EnsureSuccessStatusCode();
        var loginBody = await login.Content.ReadFromJsonAsync<JsonElement>();
        var loginToken = loginBody.EnumerateObject().First(p => p.Name.Equals("AccessToken", StringComparison.OrdinalIgnoreCase)).Value.GetString()!;
        var sessionId = SessionIdOf(loginToken);
        if (moveCaller)
        {
            await _fixture.QueryDbAsync(db => db.Set<User>().Where(u => u.Id == _fixture.TestUserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.CompanyId, companyId)));
        }
        var tokens = _fixture.Services.GetRequiredService<api_server.Auth.TokenService>();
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

    private Task<int> CreateCompanyAsync(short kind = CompanyKind.Account) =>
        _fixture.QueryDbAsync(async db =>
        {
            var company = new Company { Name = "Company " + Guid.NewGuid().ToString("N")[..6], KindId = kind, StatusId = CompanyStatus.Active };
            db.Add(company);
            await db.SaveChangesAsync();
            return company.Id;
        });

    private Task<int> CreateUserAsync(int companyId, string name) =>
        _fixture.QueryDbAsync(async db =>
        {
            var user = new User
            {
                CompanyId = companyId, UserName = name.ToLowerInvariant() + Guid.NewGuid().ToString("N")[..6], DisplayName = name, FirstName = name,
                Email = name.ToLowerInvariant() + "@example.test", Phone = "8135550111", StatusId = UserStatus.Active,
            };
            db.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });

    private Task<int> AddDeviceAsync(int companyId, double longitude, double latitude) =>
        _fixture.QueryDbAsync(async db =>
        {
            var device = new GpsDevice { CompanyId = companyId, ProviderId = GpsDeviceProvider.Geotab, StatusId = GpsDeviceStatus.Active, SerialNumber = Guid.NewGuid().ToString("N"), Name = "Truck" };
            db.Add(device);
            await db.SaveChangesAsync();
            db.Add(new GpsDeviceMapState { GpsDeviceId = device.Id, CompanyId = companyId, Location = new Point(longitude, latitude), StatusId = GpsDeviceMapStatus.Visible, ActivityStatusId = GpsDeviceActivityStatus.Idle });
            await db.SaveChangesAsync();
            return device.Id;
        });

    private Task<int> AddPhoneAsync(int userId, int companyId, double longitude, double latitude) =>
        _fixture.QueryDbAsync(async db =>
        {
            var device = new GpsDevice
            {
                CompanyId = companyId, ProviderId = GpsDeviceProvider.Mobile, TypeId = GpsDeviceType.MobileAndroid, StatusId = GpsDeviceStatus.Active,
                SerialNumber = Guid.NewGuid().ToString("N"), UserId = userId,
            };
            db.Add(device);
            await db.SaveChangesAsync();
            db.Add(new GpsDeviceMapState { GpsDeviceId = device.Id, CompanyId = companyId, Location = new Point(longitude, latitude), StatusId = GpsDeviceMapStatus.Visible, ActivityStatusId = GpsDeviceActivityStatus.Idle });
            await db.SaveChangesAsync();
            return device.Id;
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
            var row = await db.Set<GpsDeviceLocationPrivacy>().SingleOrDefaultAsync(p => p.GpsDeviceId == deviceId);
            if (row == null) db.Add(new GpsDeviceLocationPrivacy { GpsDeviceId = deviceId, PrivacyMode = mode });
            else row.PrivacyMode = mode;
            await db.SaveChangesAsync();
            return 0;
        });
}
