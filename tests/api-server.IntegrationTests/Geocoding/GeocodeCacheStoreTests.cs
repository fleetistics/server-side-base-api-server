using api_server.Geocoding;
using db_model.Geocoding;
using exs.Geocoding;
using mf.aiApi.mainDatabase.DatabaseContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace api_server.IntegrationTests.Geocoding;

/// <summary>The Postgres cache store, its upsert under concurrent writers, the NotFound entry, the version field and the daily cleanup (geocoding_spec.md section 6). Real PostgreSQL in a container.</summary>
[Collection(ApiCollection.Name)]
public sealed class GeocodeCacheStoreTests : IAsyncLifetime
{
    private readonly ApiFixture _fixture;

    public GeocodeCacheStoreTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IGeocodeCacheStore Store => _fixture.Services.GetRequiredService<IGeocodeCacheStore>();

    private static DateTime Now() => new(DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond * TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);

    private static GeocodeCacheEntry Entry(string provider, string? resultJson, DateTime? created = null, TimeSpan? lives = null)
    {
        var start = created ?? Now();
        return new GeocodeCacheEntry(resultJson, provider, start, start + (lives ?? TimeSpan.FromDays(90)));
    }

    private static string Json(string locality) => GeocodeCacheJson.Write([GeocodingTestKit.Dallas() with { Address = new GeoAddress { Label = locality, Locality = locality } }], null);

    [Fact]
    public void TheApiUsesThePostgresStore_NotTheLibrarysMemoryOne()
    {
        Store.ShouldBeOfType<PostgresGeocodeCacheStore>();
    }

    [Fact]
    public async Task Reverse_ASetEntryComesBack_WithItsJson_Provider_AndUtcTimes()
    {
        var entry = Entry("nominatim-us", Json("Dallas"));

        await Store.SetReverseAsync(327767, -967970, "en", entry, Ct);
        var back = await Store.GetReverseAsync(327767, -967970, "en", Ct);

        back.ShouldNotBeNull();
        back.Provider.ShouldBe("nominatim-us");
        back.CreatedUtc.Kind.ShouldBe(DateTimeKind.Utc);
        back.CreatedUtc.ShouldBe(entry.CreatedUtc, TimeSpan.FromMilliseconds(1));
        back.ExpiresUtc.ShouldBe(entry.ExpiresUtc, TimeSpan.FromMilliseconds(1));
        // jsonb keeps the content, not the text: the library reads it back as the same places
        var stored = GeocodeCacheJson.Read(back.ResultJson!);
        stored.ShouldNotBeNull();
        stored.Places.ShouldHaveSingleItem().Address.Locality.ShouldBe("Dallas");
        stored.Places[0].Latitude.ShouldBe(32.7767);
        stored.Places[0].Precision.ShouldBe(GeoPrecision.Street);
    }

    [Fact]
    public async Task Reverse_TheKeyIsTheCellAndTheLanguage()
    {
        await Store.SetReverseAsync(100, 200, "en", Entry("a", Json("English")), Ct);
        await Store.SetReverseAsync(100, 200, "uk", Entry("a", Json("Ukrainian")), Ct);
        await Store.SetReverseAsync(101, 200, "en", Entry("a", Json("Next cell")), Ct);

        GeocodeCacheJson.Read((await Store.GetReverseAsync(100, 200, "en", Ct))!.ResultJson!)!.Places[0].Address.Locality.ShouldBe("English");
        GeocodeCacheJson.Read((await Store.GetReverseAsync(100, 200, "uk", Ct))!.ResultJson!)!.Places[0].Address.Locality.ShouldBe("Ukrainian");
        GeocodeCacheJson.Read((await Store.GetReverseAsync(101, 200, "en", Ct))!.ResultJson!)!.Places[0].Address.Locality.ShouldBe("Next cell");
        (await Store.GetReverseAsync(100, 201, "en", Ct)).ShouldBeNull();
        (await Store.GetReverseAsync(100, 200, "de", Ct)).ShouldBeNull();
        (await Store.GetReverseAsync(-100, 200, "en", Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Reverse_NegativeCells_AreKept()
    {
        await Store.SetReverseAsync(-337000, -1511000, "en", Entry("a", Json("Sydney")), Ct);

        var back = await Store.GetReverseAsync(-337000, -1511000, "en", Ct);

        GeocodeCacheJson.Read(back!.ResultJson!)!.Places[0].Address.Locality.ShouldBe("Sydney");
    }

    [Fact]
    public async Task Reverse_NotFound_IsAnEntryWithoutAResult_AndIsKeptAsSuch()
    {
        await Store.SetReverseAsync(5, 6, "en", Entry("nominatim-us", null, lives: TimeSpan.FromHours(24)), Ct);

        var back = await Store.GetReverseAsync(5, 6, "en", Ct);

        back.ShouldNotBeNull("a NotFound answer is cached as an entry");
        back.ResultJson.ShouldBeNull();
        (back.ExpiresUtc - back.CreatedUtc).ShouldBe(TimeSpan.FromHours(24), TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task Reverse_ASecondWriteOfTheSameKey_ReplacesTheFirst_WithoutADuplicateRow()
    {
        var t0 = Now();
        await Store.SetReverseAsync(7, 8, "en", Entry("nominatim-us", Json("Old"), t0), Ct);
        await Store.SetReverseAsync(7, 8, "en", Entry("maptiler", null, t0.AddDays(1), TimeSpan.FromHours(24)), Ct);

        var back = await Store.GetReverseAsync(7, 8, "en", Ct);

        back!.Provider.ShouldBe("maptiler");
        back.ResultJson.ShouldBeNull();
        back.CreatedUtc.ShouldBe(t0.AddDays(1), TimeSpan.FromMilliseconds(1));
        (await CountAsync<GeocodeReverseCache>()).ShouldBe(1);
    }

    [Fact]
    public async Task Reverse_ManyWritersOfTheSameNewKeyAtOnce_AllSucceed_AndOneRowIsLeft()
    {
        var writes = Enumerable.Range(0, 24).Select(i => Task.Run(() => Store.SetReverseAsync(9, 9, "en", Entry($"p{i}", Json($"City{i}")), Ct), Ct)).ToArray();

        await Task.WhenAll(writes);   // an INSERT without ON CONFLICT would throw a unique violation here

        (await CountAsync<GeocodeReverseCache>()).ShouldBe(1);
        var back = await Store.GetReverseAsync(9, 9, "en", Ct);
        back!.Provider.ShouldStartWith("p");
        GeocodeCacheJson.Read(back.ResultJson!)!.Places[0].Address.Locality.ShouldBe("City" + back.Provider[1..]);   // one writer's whole entry, not a mix
    }

    [Fact]
    public async Task Search_RoundTrip_Upsert_AndNotFound()
    {
        var key = new string('a', 64);
        (await Store.GetSearchAsync(key, Ct)).ShouldBeNull();

        await Store.SetSearchAsync(key, "en", Entry("nominatim-us", Json("Dallas"), lives: TimeSpan.FromDays(30)), Ct);
        var found = await Store.GetSearchAsync(key, Ct);
        found!.Provider.ShouldBe("nominatim-us");
        GeocodeCacheJson.Read(found.ResultJson!)!.Places[0].Address.Locality.ShouldBe("Dallas");

        await Store.SetSearchAsync(key, "uk", Entry("nominatim-us", null, lives: TimeSpan.FromHours(24)), Ct);
        var notFound = await Store.GetSearchAsync(key, Ct);
        notFound.ShouldNotBeNull();
        notFound.ResultJson.ShouldBeNull();
        (await CountAsync<GeocodeSearchCache>()).ShouldBe(1);
        (await ReadAsync(db => db.Set<GeocodeSearchCache>().Select(e => e.Language).SingleAsync(Ct))).ShouldBe("uk");
    }

    [Fact]
    public async Task Search_ManyWritersOfTheSameNewKeyAtOnce_AllSucceed_AndOneRowIsLeft()
    {
        var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData("same"u8.ToArray())).ToLowerInvariant();
        var writes = Enumerable.Range(0, 24).Select(i => Task.Run(() => Store.SetSearchAsync(key, "en", Entry($"p{i}", Json($"City{i}")), Ct), Ct)).ToArray();

        await Task.WhenAll(writes);

        (await CountAsync<GeocodeSearchCache>()).ShouldBe(1);
    }

    [Fact]
    public async Task TheSearchTableHoldsOnlyTheHash_NeverTheTextTheUserTyped()
    {
        var request = new GeoSearchRequest { Query = "12 Secret Home Street, Dallas" };
        var key = GeocodeCacheKeys.SearchKey(request, "en", 5);
        await Store.SetSearchAsync(key, "en", Entry("nominatim-us", Json("Dallas")), Ct);

        var row = await ReadAsync(db => db.Set<GeocodeSearchCache>().AsNoTracking().SingleAsync(Ct));

        row.QueryKey.ShouldBe(key);
        row.QueryKey.Length.ShouldBe(64);
        row.QueryKey.ShouldNotContain("Secret", Case.Insensitive);
    }

    [Fact]
    public async Task Cleanup_DeletesOnlyExpiredRows_InBothTables()
    {
        var now = Now();
        await Store.SetReverseAsync(1, 1, "en", Entry("a", Json("Old"), now.AddDays(-100), TimeSpan.FromDays(90)), Ct);      // expired 10 days ago
        await Store.SetReverseAsync(2, 2, "en", Entry("a", null, now.AddDays(-2), TimeSpan.FromHours(24)), Ct);              // an expired NotFound
        await Store.SetReverseAsync(3, 3, "en", Entry("a", Json("Fresh"), now.AddDays(-1), TimeSpan.FromDays(90)), Ct);
        await Store.SetSearchAsync("k-old", "en", Entry("a", Json("Old"), now.AddDays(-40), TimeSpan.FromDays(30)), Ct);
        await Store.SetSearchAsync("k-fresh", "en", Entry("a", Json("Fresh"), now, TimeSpan.FromDays(30)), Ct);

        var result = await Run(now);

        result.ShouldBe(new GeocodeCacheCleanupResult(2, 1));
        (await Store.GetReverseAsync(3, 3, "en", Ct)).ShouldNotBeNull();
        (await Store.GetReverseAsync(1, 1, "en", Ct)).ShouldBeNull();
        (await Store.GetReverseAsync(2, 2, "en", Ct)).ShouldBeNull();
        (await Store.GetSearchAsync("k-fresh", Ct)).ShouldNotBeNull();
        (await Store.GetSearchAsync("k-old", Ct)).ShouldBeNull();
        (await Run(now)).ShouldBe(new GeocodeCacheCleanupResult(0, 0));
    }

    [Fact]
    public async Task AnEntryOfAnOtherVersion_IsAMissForTheGeocoder()
    {
        // the store hands the text over; the library decides that "v":2 is not an entry it can read
        await Store.SetReverseAsync(4, 4, "en", Entry("a", """{"v":2,"places":[{"latitude":1,"longitude":2}]}"""), Ct);

        var back = await Store.GetReverseAsync(4, 4, "en", Ct);

        back.ShouldNotBeNull();
        GeocodeCacheJson.Read(back.ResultJson!).ShouldBeNull();
    }

    [Fact]
    public async Task TheRealGeocoder_KeepsAStoredAnswer_AndAFreshProcessReadsItWithoutAskingTheProvider()
    {
        var first = new CountingProvider();
        using (var host = GeocodingTestKit.Host(_fixture, s => ReplaceProviders(s, first)))
        {
            var geocoder = host.Services.GetRequiredService<IGeocoder>();
            var result = await geocoder.ReverseAsync(new GeoReverseRequest { Latitude = 32.7767, Longitude = -96.797 }, Ct);
            result.Status.ShouldBe(GeoResultStatus.Found);
            result.FromCache.ShouldBeFalse();
        }
        first.Calls.ShouldBe(1);
        (await CountAsync<GeocodeReverseCache>()).ShouldBe(1);

        // a new host has an empty memory cache: only the table can answer
        var second = new CountingProvider();
        using (var host = GeocodingTestKit.Host(_fixture, s => ReplaceProviders(s, second)))
        {
            var geocoder = host.Services.GetRequiredService<IGeocoder>();
            var result = await geocoder.ReverseAsync(new GeoReverseRequest { Latitude = 32.77671, Longitude = -96.79699 }, Ct);
            result.Status.ShouldBe(GeoResultStatus.Found);
            result.FromCache.ShouldBeTrue();
            result.Place!.Address.Locality.ShouldBe("Dallas");
        }
        second.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task TheRealGeocoder_KeepsANotFoundAnswer_ForADay_ButNeverAFailure()
    {
        var provider = new CountingProvider { Answer = GeoProviderAnswer.NotFound };
        using (var host = GeocodingTestKit.Host(_fixture, s => ReplaceProviders(s, provider)))
        {
            var geocoder = host.Services.GetRequiredService<IGeocoder>();
            (await geocoder.ReverseAsync(new GeoReverseRequest { Latitude = 33.0, Longitude = -97.0 }, Ct)).Status.ShouldBe(GeoResultStatus.NotFound);
        }
        var kept = await ReadAsync(db => db.Set<GeocodeReverseCache>().AsNoTracking().SingleAsync(Ct));
        kept.Result.ShouldBeNull();
        (kept.ExpirationDate - kept.CreationDate).ShouldBe(TimeSpan.FromHours(24), TimeSpan.FromSeconds(1));

        var failing = new CountingProvider { Answer = () => GeoProviderAnswer.Fail(GeoFailure.Timeout) };
        using (var host = GeocodingTestKit.Host(_fixture, s => ReplaceProviders(s, failing)))
        {
            var geocoder = host.Services.GetRequiredService<IGeocoder>();
            (await geocoder.ReverseAsync(new GeoReverseRequest { Latitude = 34.0, Longitude = -97.0 }, Ct)).Status.ShouldBe(GeoResultStatus.Failed);
        }
        (await CountAsync<GeocodeReverseCache>()).ShouldBe(1, "a failure is never cached");
    }

    private static void ReplaceProviders(IServiceCollection services, IGeocodingProvider provider)
    {
        foreach (var d in services.Where(d => d.ServiceType == typeof(IGeocodingProvider)).ToList()) services.Remove(d);
        services.AddSingleton(provider);
    }

    private async Task<GeocodeCacheCleanupResult> Run(DateTime now)
    {
        using var scope = _fixture.Services.CreateScope();
        return await GeocodeCacheCleanup.RunOnceAsync(scope.ServiceProvider.GetRequiredService<MainDatabaseContext>(), now, Ct);
    }

    private async Task<int> CountAsync<T>() where T : class => await ReadAsync(db => db.Set<T>().CountAsync(Ct));

    private async Task<TResult> ReadAsync<TResult>(Func<MainDatabaseContext, Task<TResult>> query)
    {
        using var scope = _fixture.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<MainDatabaseContext>());
    }
}
