using api_server.MapWeather;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace api_server.IntegrationTests.MapWeather;

/// <summary>The per-device cache, batching, failure handling and answer time of the road conditions (spec section 4.5), against a fake source.</summary>
public sealed class RoadConditionCacheTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static (RoadConditionCache Cache, FakeRoadSource Source, FakeTimeProvider Clock) Create(Action<MapWeatherOptions>? configure = null)
    {
        var options = new MapWeatherOptions();
        configure?.Invoke(options);
        var source = new FakeRoadSource();
        var clock = new FakeTimeProvider(Now);
        return (new RoadConditionCache(source, options, clock, NullLogger<RoadConditionCache>.Instance), source, clock);
    }

    private static RoadDevicePosition Device(int id, double lat = 41.88, double lon = -87.63) => new(id, lat, lon);

    [Fact]
    public async Task ADeviceIsAskedOnceAndItsAnswerIsReturnedWithThePositionAsked()
    {
        var (cache, source, _) = Create();

        var result = await cache.GetAsync([Device(1)], CancellationToken.None);

        var item = result.ShouldHaveSingleItem();
        item.DeviceId.ShouldBe(1);
        item.Latitude.ShouldBe(41.88);
        item.Longitude.ShouldBe(-87.63);
        item.Reading.RoadState.ShouldBe(16);
        source.Calls.ShouldBe(1);
        source.AllPoints.Single().Time.ShouldBe(Now.ToUnixTimeSeconds());   // dt = now
    }

    [Fact]
    public async Task ASecondCallWithinTheRefreshTimeMakesNoProviderCall()
    {
        var (cache, source, clock) = Create();
        await cache.GetAsync([Device(1)], CancellationToken.None);

        clock.Advance(TimeSpan.FromMinutes(14));
        var again = await cache.GetAsync([Device(1)], CancellationToken.None);

        again.Count.ShouldBe(1);
        source.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task AnEntryOlderThanTheRefreshTimeIsAskedAgain()
    {
        var (cache, source, clock) = Create();
        await cache.GetAsync([Device(1)], CancellationToken.None);

        clock.Advance(TimeSpan.FromMinutes(16));
        await cache.GetAsync([Device(1)], CancellationToken.None);

        source.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task ADeviceThatMovedMoreThanTheLimitIsAskedAgain_AndOneThatMovedLessIsNot()
    {
        var (cache, source, _) = Create();
        await cache.GetAsync([Device(1, 41.88, -87.63)], CancellationToken.None);

        await cache.GetAsync([Device(1, 41.90, -87.63)], CancellationToken.None);   // 2.2 km north
        source.Calls.ShouldBe(1);

        var moved = await cache.GetAsync([Device(1, 41.95, -87.63)], CancellationToken.None);   // 7.8 km north
        source.Calls.ShouldBe(2);
        moved.Single().Latitude.ShouldBe(41.95);
    }

    [Fact]
    public async Task TheDevicesDueAreSentInBatchesOfTheConfiguredSize()
    {
        var (cache, source, _) = Create(o => o.RoadBatchSize = 2);

        var result = await cache.GetAsync(Enumerable.Range(1, 5).Select(i => Device(i)).ToList(), CancellationToken.None);

        result.Count.ShouldBe(5);
        source.Batches.Select(b => b.Count).OrderDescending().ToList().ShouldBe([2, 2, 1]);
    }

    [Fact]
    public async Task AtMostTheUpstreamConcurrencyBatchesRunAtOnce()
    {
        var (cache, source, _) = Create(o => { o.RoadBatchSize = 1; o.UpstreamConcurrency = 2; });
        source.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var running = cache.GetAsync(Enumerable.Range(1, 6).Select(i => Device(i)).ToList(), CancellationToken.None);
        await Task.Delay(300);
        source.Calls.ShouldBe(2);
        source.Gate.SetResult();
        (await running).Count.ShouldBe(6);
        source.Calls.ShouldBe(6);
    }

    [Fact]
    public async Task AFailingBatchLeavesOnlyItsDevicesOut()
    {
        var (cache, source, _) = Create(o => o.RoadBatchSize = 2);
        source.FailWhen = batch => batch.Any(p => p.Key == 3);   // devices 3 and 4 are in one batch

        var result = await cache.GetAsync(Enumerable.Range(1, 4).Select(i => Device(i)).ToList(), CancellationToken.None);

        result.Select(r => r.DeviceId).Order().ToList().ShouldBe([1, 2]);
    }

    [Fact]
    public async Task AFailedDeviceIsNotAskedAgainForAMinute_ThenItIsAsked()
    {
        var (cache, source, clock) = Create();
        source.FailWhen = _ => true;
        await cache.GetAsync([Device(1)], CancellationToken.None);

        clock.Advance(TimeSpan.FromSeconds(30));
        await cache.GetAsync([Device(1)], CancellationToken.None);
        source.Calls.ShouldBe(1);

        source.FailWhen = null;
        clock.Advance(TimeSpan.FromSeconds(31));
        (await cache.GetAsync([Device(1)], CancellationToken.None)).Count.ShouldBe(1);
        source.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task APreviousEntryIsStillUsedWhenTheRefreshFails_UpToTwiceTheRefreshTime()
    {
        var (cache, source, clock) = Create();
        await cache.GetAsync([Device(1)], CancellationToken.None);
        source.FailWhen = _ => true;

        clock.Advance(TimeSpan.FromMinutes(16));
        (await cache.GetAsync([Device(1)], CancellationToken.None)).Count.ShouldBe(1);   // asked again, failed, the old answer stays

        clock.Advance(TimeSpan.FromMinutes(15));   // 31 minutes: more than twice 15
        (await cache.GetAsync([Device(1)], CancellationToken.None)).ShouldBeEmpty();
    }

    [Fact]
    public async Task ADeviceTheProviderGaveNoAnswerFor_IsNotAskedAgainAtEveryPoll()
    {
        var (cache, source, _) = Create();
        source.Answer = _ => null;

        (await cache.GetAsync([Device(1)], CancellationToken.None)).ShouldBeEmpty();
        (await cache.GetAsync([Device(1)], CancellationToken.None)).ShouldBeEmpty();

        source.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task TwoOverlappingRequestsForTheSameDeviceMakeOneProviderCall()
    {
        var (cache, source, _) = Create();
        source.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = cache.GetAsync([Device(1)], CancellationToken.None);
        var second = cache.GetAsync([Device(1)], CancellationToken.None);
        await Task.Delay(200);
        source.Gate.SetResult();

        (await first).Count.ShouldBe(1);
        (await second).Count.ShouldBe(1);
        source.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task AfterTheAnswerTimeTheCallerGetsWhatIsReady_AndTheBatchFillsTheCacheForTheNextPoll()
    {
        var (cache, source, _) = Create(o => o.RoadAnswerSeconds = 1);
        source.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var started = DateTime.UtcNow;
        var first = await cache.GetAsync([Device(1)], CancellationToken.None);
        (DateTime.UtcNow - started).ShouldBeLessThan(TimeSpan.FromSeconds(5));
        first.ShouldBeEmpty();

        source.Gate.SetResult();
        await Task.Delay(300);
        var next = await cache.GetAsync([Device(1)], CancellationToken.None);
        next.Count.ShouldBe(1);
        source.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task EntriesOfDevicesNotSeenForADayAreDropped()
    {
        var (cache, _, clock) = Create();
        await cache.GetAsync([Device(1), Device(2)], CancellationToken.None);
        cache.EntryCount.ShouldBe(2);

        clock.Advance(TimeSpan.FromHours(25));
        await cache.GetAsync([Device(2)], CancellationToken.None);

        cache.EntryCount.ShouldBe(1);
    }

    [Fact]
    public async Task ADeviceThatIsNotInTheListIsNeverAnswered()
    {
        var (cache, _, _) = Create();
        await cache.GetAsync([Device(1)], CancellationToken.None);

        (await cache.GetAsync([Device(2)], CancellationToken.None)).Select(r => r.DeviceId).ShouldBe([2]);
    }
}
