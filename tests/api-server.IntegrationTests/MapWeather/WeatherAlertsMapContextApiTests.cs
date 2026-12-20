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
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using Shouldly;

namespace api_server.IntegrationTests.MapWeather;

/// <summary>The weather alert sections of POST /api/company/map-context (v2 plan S4): the cursor protocol, the marine and opt-out flags, and the privacy rule for vehicles inside alerts.</summary>
[Collection(ApiCollection.Name)]
public sealed class WeatherAlertsMapContextApiTests : IAsyncLifetime
{
    private const string Url = "/api/company/map-context";
    private readonly ApiFixture _fixture;

    public WeatherAlertsMapContextApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task AFullReloadHasTheActiveAlertsAsLightRows_NotTheEndedOnes_AndNoGeometryOrText()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var blizzard = await AddAlertAsync("Blizzard Warning", marine: false);
        var marine = await AddAlertAsync("Small Craft Advisory", marine: true);
        var noArea = await AddAlertAsync("Special Weather Statement", withArea: false);
        var ended = await AddAlertAsync("Old one", ended: true);
        await BackdateAsync();

        var response = await PostAsync(client);

        var delta = await ReadAsync(response);
        delta.DoReloadAll.ShouldBe(true);
        delta.WeatherAlerts!.Select(a => a.Id).ShouldBe(new[] { blizzard, marine, noArea }, ignoreOrder: true);
        var row = delta.WeatherAlerts.Single(a => a.Id == blizzard);
        row.Headline.ShouldBe("Blizzard Warning");
        row.EventKindId.ShouldBe(WeatherAlertEventKind.WinterStorm);
        row.LevelId.ShouldBe(WeatherAlertLevel.Warning);
        row.IsMarine.ShouldBeFalse();
        row.HasArea.ShouldBeTrue();
        row.IconLat.ShouldNotBeNull().ShouldBe(41.5, 1e-9);
        row.IconLon.ShouldNotBeNull().ShouldBe(-87.5, 1e-9);
        row.BboxMinLon.ShouldBe(-88.0);
        row.BboxMaxLat.ShouldBe(42.0);
        row.AreaVersion.ShouldBe(3);
        delta.WeatherAlerts.Single(a => a.Id == marine).IsMarine.ShouldBeTrue();
        var none = delta.WeatherAlerts.Single(a => a.Id == noArea);
        none.HasArea.ShouldBeFalse();
        none.IconLat.ShouldBeNull();
        delta.RemovedWeatherAlertIds.ShouldBeNull();
        delta.WeatherAlertDevices.ShouldBeNull();

        // What must not be in the answer: the text and the shape (separate requests), and an ended alert.
        var text = await response.Content.ReadAsStringAsync();
        text.ShouldNotContain("Secret long description");
        text.ShouldNotContain("Secret instructions");
        text.ShouldNotContain("\"Instructions\"");
        text.ShouldNotContain("coordinates");
        text.ShouldNotContain("Old one");
    }

    [Fact]
    public async Task TheMarineFlagLeavesMarineAlertsOut_AndTheOptOutLeavesAllFourSectionsOut()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var land = await AddAlertAsync("Land");
        var sea = await AddAlertAsync("Sea", marine: true);
        var truck = await AddDeviceAsync(companyId, -87.5, 41.5);
        await AddStayAsync(sea, truck, companyId);
        await AddStayAsync(land, truck, companyId);
        await BackdateAsync();

        var withoutMarine = await ReadAsync(await PostAsync(client, includeMarine: false));
        var optedOut = await ReadAsync(await PostAsync(client, includeAlerts: false));
        var both = await ReadAsync(await PostAsync(client));

        withoutMarine.WeatherAlerts!.Select(a => a.Id).ShouldBe([land]);
        withoutMarine.WeatherAlertDevices!.Select(d => d.WeatherAlertId).ShouldBe([land]);
        optedOut.WeatherAlerts.ShouldBeNull();
        optedOut.WeatherAlertDevices.ShouldBeNull();
        optedOut.RemovedWeatherAlertIds.ShouldBeNull();
        optedOut.RemovedWeatherAlertDeviceIds.ShouldBeNull();
        both.WeatherAlerts!.Select(a => a.Id).ShouldBe(new[] { land, sea }, ignoreOrder: true);
        both.WeatherAlertDevices!.Count.ShouldBe(2);
    }

    [Fact]
    public async Task OnlyNewOrChangedAlertsComeAfterTheCursor_AnEndedOneIsRemoved_AndNothingNewIs204()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var stays = await AddAlertAsync("Stays the same");
        var changes = await AddAlertAsync("Before");
        var ends = await AddAlertAsync("Ends soon");
        await BackdateAsync();
        var first = await ReadAsync(await PostAsync(client));
        first.WeatherAlerts!.Count.ShouldBe(3);
        await BackdateAsync();   // nothing may look newer than the cursor, except what the test changes next

        (await PostAsync(client, first.DbLastUpdate, first.MemberSetHash)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var added = await AddAlertAsync("Brand new");
        await _fixture.QueryDbAsync(db => db.Set<WeatherAlert>().Where(a => a.Id == changes).ExecuteUpdateAsync(s => s.SetProperty(a => a.Headline, "After").SetProperty(a => a.AreaVersion, 4)));
        await _fixture.QueryDbAsync(db => db.Set<WeatherAlert>().Where(a => a.Id == ends).ExecuteUpdateAsync(s => s.SetProperty(a => a.EndedDate, DateTime.UtcNow).SetProperty(a => a.EndReasonId, WeatherAlertEndReason.Expired)));

        var delta = await ReadAsync(await PostAsync(client, first.DbLastUpdate, first.MemberSetHash));

        delta.DoReloadAll.ShouldBeNull();
        delta.WeatherAlerts!.Select(a => (a.Id, a.Headline, a.AreaVersion)).OrderBy(a => a.Id).ToList()
            .ShouldBe(new[] { (changes, "After", 4), (added, "Brand new", 3) }.OrderBy(a => a.Item1).ToList());
        delta.RemovedWeatherAlertIds.ShouldBe([ends]);
        delta.WeatherAlerts!.ShouldNotContain(a => a.Id == stays);
    }

    [Fact]
    public async Task OnlyTheCompanysOwnVisibleVehiclesAppearInsideAnAlert_NeverAHiddenOne_AndAStayThatClosesOrTurnsPrivateIsRemoved()
    {
        var companyId = await CreateCompanyAsync();
        var other = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var alert = await AddAlertAsync("Blizzard Warning");
        var open = await AddDeviceAsync(companyId, -87.5, 41.5);
        var secret = await AddDeviceAsync(companyId, -87.4, 41.5);
        var annasPhoneUser = await CreateUserAsync(companyId, "Anna");
        var annasPhone = await AddPhoneAsync(annasPhoneUser, companyId, -87.3, 41.5);
        var foreign = await AddDeviceAsync(other, -87.2, 41.5);
        var leaves = await AddDeviceAsync(companyId, -87.1, 41.5);
        var turnsPrivate = await AddDeviceAsync(companyId, -87.0, 41.5);
        await SetDevicePrivacyAsync(secret, 1);
        await SetUserPrivacyAsync(annasPhoneUser, 1);
        var stayOpen = await AddStayAsync(alert, open, companyId);
        await AddStayAsync(alert, secret, companyId);
        await AddStayAsync(alert, annasPhone, companyId);
        await AddStayAsync(alert, foreign, other);
        var stayLeaves = await AddStayAsync(alert, leaves, companyId);
        var stayPrivate = await AddStayAsync(alert, turnsPrivate, companyId);
        await BackdateAsync();

        var first = await ReadAsync(await PostAsync(client));

        first.WeatherAlertDevices!.Select(d => d.GpsDeviceId).ShouldBe(new[] { open, leaves, turnsPrivate }, ignoreOrder: true);
        first.WeatherAlertDevices.Single(d => d.GpsDeviceId == open).Id.ShouldBe(stayOpen);
        first.WeatherAlertDevices.ShouldAllBe(d => d.WeatherAlertId == alert);
        await BackdateAsync();

        // The vehicle left, and another vehicle turned private.
        await _fixture.QueryDbAsync(db => db.Set<WeatherAlertDevice>().Where(d => d.Id == stayLeaves)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.LeftDate, DateTime.UtcNow).SetProperty(d => d.LeftReasonId, WeatherAlertDeviceLeftReason.DroveOut)));
        await SetDevicePrivacyAsync(turnsPrivate, 1);

        var delta = await ReadAsync(await PostAsync(client, first.DbLastUpdate, first.MemberSetHash));

        delta.RemovedWeatherAlertDeviceIds!.ShouldBe(new[] { stayLeaves, stayPrivate }, ignoreOrder: true);
        delta.WeatherAlertDevices.ShouldBeNull();   // the stay that is still shown did not change

        // The stay of a vehicle that is outside again: a new stay appears.
        var back = await AddStayAsync(alert, leaves, companyId);
        var next = await ReadAsync(await PostAsync(client, delta.DbLastUpdate, first.MemberSetHash));
        next.WeatherAlertDevices!.Select(d => d.Id).ShouldBe([back]);
    }

    [Fact]
    public async Task AVehicleThatTurnsVisibleAgainGetsItsStayBack()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var alert = await AddAlertAsync("Blizzard Warning");
        var truck = await AddDeviceAsync(companyId, -87.5, 41.5);
        await SetDevicePrivacyAsync(truck, 1);
        var stay = await AddStayAsync(alert, truck, companyId);
        await BackdateAsync();
        var first = await ReadAsync(await PostAsync(client));
        first.WeatherAlertDevices.ShouldBeNull();
        await BackdateAsync();

        await _fixture.QueryDbAsync(db => db.Set<GpsDeviceLocationPrivacy>().Where(p => p.GpsDeviceId == truck).ExecuteUpdateAsync(s => s.SetProperty(p => p.PrivacyMode, (short)0)));
        var delta = await ReadAsync(await PostAsync(client, first.DbLastUpdate, first.MemberSetHash));

        delta.WeatherAlertDevices!.Single().Id.ShouldBe(stay);
    }

    [Fact]
    public async Task TheFullReloadWithTodaysVolumeIsLight()
    {
        // About 140 land and 430 marine alerts were active on 18 Dec; headline and area text of realistic length.
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        await _fixture.QueryDbAsync(async db =>
        {
            for (var i = 0; i < 570; i++) db.Add(NewAlert($"Winter Weather Advisory issued December 18 at 3:21PM CST until December 19 at 6:00AM CST by NWS Chicago IL (alert {i})", marine: i >= 140, withArea: true, areaDescription: string.Join("; ", Enumerable.Range(0, 12).Select(k => $"County {i}-{k}, IL")), headlineLength: 0));
            await db.SaveChangesAsync();
            return 0;
        });
        await BackdateAsync();

        var response = await PostAsync(client);

        var body = await response.Content.ReadAsByteArrayAsync();
        var delta = JsonSerializer.Deserialize<WeatherDelta>(body, Json)!;
        delta.WeatherAlerts!.Count.ShouldBe(570);
        Console.WriteLine($"[S4 size] full reload with 570 alerts: {body.Length / 1024.0:0.0} KB uncompressed");
        body.Length.ShouldBeLessThan(450 * 1024);
    }

    [Fact]
    public async Task InsideAndNearbyStays_BothArrive_WithProximityDistanceAndTheApproachingFlag()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var alert = await AddAlertAsync("Blizzard Warning");
        var inside = await AddDeviceAsync(companyId, -87.5, 41.5);
        var nearby = await AddDeviceAsync(companyId, -87.4, 41.5);
        var closing = await AddDeviceAsync(companyId, -87.3, 41.5);
        var stayInside = await AddStayAsync(alert, inside, companyId);
        var stayNearby = await AddStayAsync(alert, nearby, companyId, WeatherAlertProximity.Nearby, distanceM: 12_000);
        var stayClosing = await AddStayAsync(alert, closing, companyId, WeatherAlertProximity.Nearby, distanceM: 4_000, approaching: true);
        await BackdateAsync();

        var delta = await ReadAsync(await PostAsync(client));

        delta.WeatherAlertDevices!.Count.ShouldBe(3);   // nearby rows are kept, not filtered out and not reported as inside
        var a = delta.WeatherAlertDevices.Single(d => d.Id == stayInside);
        a.ProximityId.ShouldBe(WeatherAlertProximity.Inside);
        a.InsideEnteredDate.ShouldNotBeNull();
        a.DistanceM.ShouldBeNull();
        a.IsApproaching.ShouldBeFalse();
        var b = delta.WeatherAlertDevices.Single(d => d.Id == stayNearby);
        b.ProximityId.ShouldBe(WeatherAlertProximity.Nearby);
        b.InsideEnteredDate.ShouldBeNull();   // it was never inside
        b.DistanceM.ShouldBe(12_000);
        b.IsApproaching.ShouldBeFalse();
        var c = delta.WeatherAlertDevices.Single(d => d.Id == stayClosing);
        c.ProximityId.ShouldBe(WeatherAlertProximity.Nearby);
        c.DistanceM.ShouldBe(4_000);
        c.IsApproaching.ShouldBeTrue();
    }

    [Fact]
    public async Task AVehicleThatDrivesFromNearbyToInside_ComesAgainAsTheSameStay_WithInsideValues()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var alert = await AddAlertAsync("Blizzard Warning");
        var truck = await AddDeviceAsync(companyId, -87.5, 41.5);
        var stay = await AddStayAsync(alert, truck, companyId, WeatherAlertProximity.Nearby, distanceM: 3_000, approaching: true);
        await BackdateAsync();
        var first = await ReadAsync(await PostAsync(client));
        first.WeatherAlertDevices!.ShouldHaveSingleItem().ProximityId.ShouldBe(WeatherAlertProximity.Nearby);
        await BackdateAsync();

        // The feeder changes the row; it does not start a new stay.
        await _fixture.QueryDbAsync(db => db.Set<WeatherAlertDevice>().Where(d => d.Id == stay).ExecuteUpdateAsync(s => s
            .SetProperty(d => d.ProximityId, WeatherAlertProximity.Inside).SetProperty(d => d.InsideEnteredDate, DateTime.UtcNow)
            .SetProperty(d => d.DistanceM, (int?)null).SetProperty(d => d.IsApproaching, false)));
        var delta = await ReadAsync(await PostAsync(client, first.DbLastUpdate, first.MemberSetHash));

        var row = delta.WeatherAlertDevices!.ShouldHaveSingleItem();
        row.Id.ShouldBe(stay);
        row.ProximityId.ShouldBe(WeatherAlertProximity.Inside);
        row.InsideEnteredDate.ShouldNotBeNull();
        row.DistanceM.ShouldBeNull();
        row.IsApproaching.ShouldBeFalse();
        delta.RemovedWeatherAlertDeviceIds.ShouldBeNull();
    }

    [Fact]
    public async Task ANearbyHiddenVehicleNeverAppears_AndANearbyStayOfAVehicleThatTurnsPrivateIsRemoved()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var alert = await AddAlertAsync("Blizzard Warning");
        var secret = await AddDeviceAsync(companyId, -87.5, 41.5);
        var visible = await AddDeviceAsync(companyId, -87.4, 41.5);
        var turnsPrivate = await AddDeviceAsync(companyId, -87.3, 41.5);
        await SetDevicePrivacyAsync(secret, 1);
        await AddStayAsync(alert, secret, companyId, WeatherAlertProximity.Nearby, distanceM: 5_000);
        await AddStayAsync(alert, visible, companyId, WeatherAlertProximity.Nearby, distanceM: 6_000);
        var stayPrivate = await AddStayAsync(alert, turnsPrivate, companyId, WeatherAlertProximity.Nearby, distanceM: 7_000);
        await BackdateAsync();

        var first = await ReadAsync(await PostAsync(client));
        first.WeatherAlertDevices!.Select(d => d.GpsDeviceId).ShouldBe(new[] { visible, turnsPrivate }, ignoreOrder: true);
        await BackdateAsync();
        await SetDevicePrivacyAsync(turnsPrivate, 1);
        var delta = await ReadAsync(await PostAsync(client, first.DbLastUpdate, first.MemberSetHash));

        delta.RemovedWeatherAlertDeviceIds.ShouldBe([stayPrivate]);
        delta.WeatherAlertDevices.ShouldBeNull();
    }

    [Fact]
    public async Task TheMarineFlagLeavesNearbyStaysOfMarineAlertsOutToo()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var sea = await AddAlertAsync("Sea", marine: true);
        var truck = await AddDeviceAsync(companyId, -87.5, 41.5);
        await AddStayAsync(sea, truck, companyId, WeatherAlertProximity.Nearby, distanceM: 9_000);
        await BackdateAsync();

        (await ReadAsync(await PostAsync(client, includeMarine: false))).WeatherAlertDevices.ShouldBeNull();
        (await ReadAsync(await PostAsync(client))).WeatherAlertDevices!.ShouldHaveSingleItem().ProximityId.ShouldBe(WeatherAlertProximity.Nearby);
    }

    [Fact]
    public async Task AnAlertThatIsOverByTimeBeyondTheGrace_IsNotSent_EvenThoughTheFeederHasNotEndedIt()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var running = await AddAlertAsync("Running");
        var insideGrace = await AddAlertAsync("Over 30 s ago");
        var over = await AddAlertAsync("Over 5 min ago");
        var noDates = await AddAlertAsync("No end dates");
        var expiredOnly = await AddAlertAsync("Only the message expiry is past");
        var endInFuture = await AddAlertAsync("End in the future, expiry past");
        await SetEndsAsync(insideGrace, DateTime.UtcNow.AddSeconds(-30), DateTime.UtcNow.AddSeconds(-30));
        await SetEndsAsync(over, DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(-5));
        await SetEndsAsync(noDates, null, null);
        await SetEndsAsync(expiredOnly, null, DateTime.UtcNow.AddMinutes(-10));            // COALESCE(EndDate, ExpirationDate): the expiry decides
        await SetEndsAsync(endInFuture, DateTime.UtcNow.AddHours(2), DateTime.UtcNow.AddMinutes(-10));   // the end date wins over the expiry (NWS reissues before it)
        await BackdateAsync();

        var full = await ReadAsync(await PostAsync(client));

        full.WeatherAlerts!.Select(a => a.Id).ShouldBe(new[] { running, insideGrace, noDates, endInFuture }, ignoreOrder: true);
    }

    [Fact]
    public async Task AnAlertThatCrossesTheGraceWithoutAnyFeederChange_IsRemovedWithItsStays_AndComesBackWithThemWhenRenewed()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var alert = await AddAlertAsync("Running out");
        var other = await AddAlertAsync("Keeps running");
        var truck = await AddDeviceAsync(companyId, -87.5, 41.5);
        var stay = await AddStayAsync(alert, truck, companyId);
        await SetEndsAsync(alert, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(-1));   // over, but inside the grace: still sent
        await BackdateAsync();
        var first = await ReadAsync(await PostAsync(client));
        first.WeatherAlerts!.Select(a => a.Id).ShouldBe(new[] { alert, other }, ignoreOrder: true);
        first.WeatherAlertDevices!.ShouldHaveSingleItem().Id.ShouldBe(stay);
        await BackdateAsync();

        // Time passes (emulated: the end moves back, so the grace ran out a moment after the cursor). The feeder has not ended it, no row of the alert is "newer".
        await SetEndsAsync(alert, DateTime.UtcNow.AddSeconds(-122), DateTime.UtcNow.AddSeconds(-122));
        await BackdateAsync();
        var gone = await ReadAsync(await PostAsync(client, first.DbLastUpdate, first.MemberSetHash));

        gone.RemovedWeatherAlertIds.ShouldBe([alert]);
        gone.RemovedWeatherAlertDeviceIds.ShouldBe([stay]);
        gone.WeatherAlerts.ShouldBeNull();
        gone.WeatherAlertDevices.ShouldBeNull();

        // The provider renews it: the alert and its (unchanged) stay come back together.
        await SetEndsAsync(alert, DateTime.UtcNow.AddHours(6), DateTime.UtcNow.AddHours(6));
        var back = await ReadAsync(await PostAsync(client, gone.DbLastUpdate, gone.MemberSetHash));

        back.WeatherAlerts!.ShouldHaveSingleItem().Id.ShouldBe(alert);
        back.WeatherAlertDevices!.ShouldHaveSingleItem().Id.ShouldBe(stay);
    }

    [Fact]
    public async Task AnAlertThatIsAlreadyOverBeforeTheCursor_IsNotRemovedAgain()
    {
        var companyId = await CreateCompanyAsync();
        var (client, _) = await ClientForAsync(companyId);
        var old = await AddAlertAsync("Over for ages");
        await AddAlertAsync("Keeps running");
        await SetEndsAsync(old, DateTime.UtcNow.AddHours(-3), DateTime.UtcNow.AddHours(-3));
        await BackdateAsync();
        var first = await ReadAsync(await PostAsync(client));
        first.WeatherAlerts!.ShouldNotContain(a => a.Id == old);
        await BackdateAsync();

        (await PostAsync(client, first.DbLastUpdate, first.MemberSetHash)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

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

    private Task<int> AddAlertAsync(string headline, bool marine = false, bool withArea = true, bool ended = false) =>
        _fixture.QueryDbAsync(async db =>
        {
            var alert = NewAlert(headline, marine, withArea, ended);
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
