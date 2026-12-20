using api_server.MapWeather;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace api_server.IntegrationTests.MapWeather;

/// <summary>The validation, cache, single-flight and failure memory of the field pictures (spec sections 4.3 and 9.2), against a fake source.</summary>
public sealed class WeatherFieldServiceTests
{
    // 2026-12-16 12:34:56 UTC
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 34, 56, TimeSpan.Zero);
    private static readonly long CurrentHour = Now.ToUnixTimeSeconds() / 3600 * 3600;

    private static (WeatherFieldService Service, FakeFieldSource Source) Create(Action<MapWeatherOptions>? configure = null)
    {
        var options = new MapWeatherOptions();
        configure?.Invoke(options);
        var source = new FakeFieldSource();
        return (new WeatherFieldService(source, options, new FakeTimeProvider(Now)), source);
    }

    [Fact]
    public async Task AKnownKeyAndHour_PassesTheProvidersBytesThroughWithTheScale()
    {
        var (service, source) = Create();
        var expected = MapWeatherTestKit.Jpeg(1);
        source.Answer = (_, _) => new(WeatherSourceOutcome.Ok, expected);

        var result = await service.GetFieldAsync("owm3.precipitation_intensity", CurrentHour, CancellationToken.None);

        result.Outcome.ShouldBe(WeatherFieldOutcome.Done);
        result.Bytes.ShouldBe(expected);
        result.Scale.ShouldBe(3600);
        result.Offset.ShouldBe(0);
        result.IsPast.ShouldBeFalse();
        source.Requests.ShouldBe([("precipitation_intensity", CurrentHour)]);
    }

    [Theory]
    [InlineData("nope")]
    [InlineData("owm3.radar")]
    [InlineData("owm.road")]
    [InlineData("")]
    public async Task AKeyThatIsNotAFieldLayer_IsUnknown(string key)
    {
        var (service, source) = Create();

        (await service.GetFieldAsync(key, CurrentHour, CancellationToken.None)).Outcome.ShouldBe(WeatherFieldOutcome.UnknownLayer);
        source.Calls.ShouldBe(0);
    }

    [Theory]
    [InlineData(1800)]                          // not on the hour
    [InlineData(-3600 * 24 * 31)]               // more than 30 days back
    [InlineData(3600 * 24 * 8)]                 // more than 7 days ahead
    public async Task AnHourOffTheHourOrOutsideTheWindow_IsBad(long offsetSeconds)
    {
        var (service, source) = Create();

        var result = await service.GetFieldAsync("owm3.temperature", CurrentHour + offsetSeconds, CancellationToken.None);

        result.Outcome.ShouldBe(WeatherFieldOutcome.BadHour);
        source.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task TheEdgesOfTheWindow_AreAccepted_AndAPastHourIsMarkedPast()
    {
        var (service, _) = Create();

        var oldest = await service.GetFieldAsync("owm3.temperature", CurrentHour - 30 * 86400, CancellationToken.None);
        var newest = await service.GetFieldAsync("owm3.temperature", CurrentHour + 7 * 86400, CancellationToken.None);
        var now = await service.GetFieldAsync("owm3.temperature", CurrentHour, CancellationToken.None);

        oldest.Outcome.ShouldBe(WeatherFieldOutcome.Done);
        oldest.IsPast.ShouldBeTrue();
        newest.Outcome.ShouldBe(WeatherFieldOutcome.Done);
        newest.IsPast.ShouldBeFalse();
        now.IsPast.ShouldBeFalse();
    }

    [Fact]
    public async Task ASecondRequestForTheSamePicture_IsServedFromTheCache()
    {
        var (service, source) = Create();

        var first = await service.GetFieldAsync("owm3.temperature", CurrentHour, CancellationToken.None);
        var second = await service.GetFieldAsync("owm3.temperature", CurrentHour, CancellationToken.None);

        source.Calls.ShouldBe(1);
        second.Bytes.ShouldBe(first.Bytes);
    }

    [Fact]
    public async Task WindSpeedAndWindDirection_ShareOneDownload()
    {
        var (service, source) = Create();

        var speed = await service.GetFieldAsync("owm3.wind_speed", CurrentHour, CancellationToken.None);
        var direction = await service.GetFieldAsync("owm3.wind_direction", CurrentHour, CancellationToken.None);

        source.Calls.ShouldBe(1);
        source.Requests.ShouldBe([("wind", CurrentHour)]);
        direction.Bytes.ShouldBe(speed.Bytes);
    }

    [Fact]
    public async Task ConcurrentRequestsForOnePicture_MakeOneDownload()
    {
        var (service, source) = Create();
        source.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var requests = Enumerable.Range(0, 5).Select(_ => service.GetFieldAsync("owm3.snow_depth", CurrentHour, CancellationToken.None)).ToList();
        await Task.Delay(100);
        source.Gate.SetResult();
        var results = await Task.WhenAll(requests);

        source.Calls.ShouldBe(1);
        results.ShouldAllBe(r => r.Outcome == WeatherFieldOutcome.Done);
        results.Select(r => r.Bytes).Distinct().Count().ShouldBe(1);
    }

    [Fact]
    public async Task ACallerThatGivesUp_DoesNotCancelTheDownloadOthersWaitFor()
    {
        var (service, source) = Create();
        source.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancel = new CancellationTokenSource();

        var impatient = service.GetFieldAsync("owm3.temperature", CurrentHour, cancel.Token);
        var patient = service.GetFieldAsync("owm3.temperature", CurrentHour, CancellationToken.None);
        await Task.Delay(50);
        cancel.Cancel();
        await Should.ThrowAsync<OperationCanceledException>(impatient);
        source.Gate.SetResult();

        (await patient).Outcome.ShouldBe(WeatherFieldOutcome.Done);
        source.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task AProviderFailure_IsAProviderFailed_AndIsRememberedSoItIsNotAskedAgain()
    {
        var (service, source) = Create();
        source.Answer = (_, _) => new(WeatherSourceOutcome.Failed);

        var first = await service.GetFieldAsync("owm3.temperature", CurrentHour, CancellationToken.None);
        var second = await service.GetFieldAsync("owm3.temperature", CurrentHour, CancellationToken.None);

        first.Outcome.ShouldBe(WeatherFieldOutcome.ProviderFailed);
        second.Outcome.ShouldBe(WeatherFieldOutcome.ProviderFailed);
        source.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task AFailureIsForgottenAfterTheFailureMemory()
    {
        var (service, source) = Create(o => o.FailureMemorySeconds = 1);
        source.Answer = (_, _) => new(WeatherSourceOutcome.Failed);
        await service.GetFieldAsync("owm3.temperature", CurrentHour, CancellationToken.None);
        await Task.Delay(1300);
        source.Answer = (_, _) => new(WeatherSourceOutcome.Ok, MapWeatherTestKit.Jpeg(2));

        var again = await service.GetFieldAsync("owm3.temperature", CurrentHour, CancellationToken.None);

        again.Outcome.ShouldBe(WeatherFieldOutcome.Done);
        source.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task AFrameTheProviderDoesNotHave_IsFrameMissing_AndRemembered()
    {
        var (service, source) = Create();
        source.Answer = (_, _) => new(WeatherSourceOutcome.NotFound);

        var first = await service.GetFieldAsync("owm3.temperature", CurrentHour + 3600, CancellationToken.None);
        var second = await service.GetFieldAsync("owm3.temperature", CurrentHour + 3600, CancellationToken.None);

        first.Outcome.ShouldBe(WeatherFieldOutcome.FrameMissing);
        second.Outcome.ShouldBe(WeatherFieldOutcome.FrameMissing);
        source.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task AMissingKey_IsNotConfigured_AndNotRemembered()
    {
        var (service, source) = Create();
        source.Answer = (_, _) => new(WeatherSourceOutcome.NotConfigured);

        (await service.GetFieldAsync("owm3.temperature", CurrentHour, CancellationToken.None)).Outcome.ShouldBe(WeatherFieldOutcome.NotConfigured);
        source.Answer = (_, _) => new(WeatherSourceOutcome.Ok, MapWeatherTestKit.Jpeg(3));
        (await service.GetFieldAsync("owm3.temperature", CurrentHour, CancellationToken.None)).Outcome.ShouldBe(WeatherFieldOutcome.Done);
    }

    [Fact]
    public async Task ASourceThatThrows_IsAProviderFailure()
    {
        var options = new MapWeatherOptions();
        var service = new WeatherFieldService(new ThrowingSource(), options, new FakeTimeProvider(Now));

        (await service.GetFieldAsync("owm3.temperature", CurrentHour, CancellationToken.None)).Outcome.ShouldBe(WeatherFieldOutcome.ProviderFailed);
    }

    private sealed class ThrowingSource : IWeatherFieldSource
    {
        public Task<WeatherFieldPicture> GetPictureAsync(string providerValue, long hourUnixSeconds, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("boom https://example.test/?appid=SECRET");
    }
}
