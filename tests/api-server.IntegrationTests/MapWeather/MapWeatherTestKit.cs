using System.Net;
using System.Text;
using api_server.MapWeather;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Serilog.Core;
using Serilog.Events;

namespace api_server.IntegrationTests.MapWeather;

/// <summary>Shared fakes of the map weather tests. No test calls OpenWeather: every source is a fake or a fake HTTP handler.</summary>
internal static class MapWeatherTestKit
{
    /// <summary>A recognisable fake key: the key-leak tests search for it everywhere.</summary>
    public const string FakeMapsKey = "OWMTESTKEY-MAPS-7f3a9c1e";
    public const string FakeRoadKey = "OWMTESTKEY-ROAD-b41d02aa";

    /// <summary>The start of a JPEG (the field source checks it) followed by recognisable bytes, so a pass-through can be compared byte for byte.</summary>
    public static byte[] Jpeg(int seed, int length = 300)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        bytes[0] = 0xFF; bytes[1] = 0xD8; bytes[2] = 0xFF;
        return bytes;
    }

    /// <summary>A host whose weather sources are the given fakes, with both keys set and the machine's real key variables ignored.</summary>
    public static WebApplicationFactory<Program> Host(ApiFixture fixture, Action<IServiceCollection>? configure = null, bool enabled = true, string? mapsKey = FakeMapsKey, string? roadKey = FakeRoadKey,
        LogCapture? logs = null, Dictionary<string, string>? settings = null)
    {
        // The environment variables win over the settings: the developer's own keys must never reach a test.
        Environment.SetEnvironmentVariable(MapWeatherOptions.MapsApiKeyEnvironmentVariable, null);
        Environment.SetEnvironmentVariable(MapWeatherOptions.RoadRiskApiKeyEnvironmentVariable, null);
        Environment.SetEnvironmentVariable(MapWeatherOptions.OneCallApiKeyEnvironmentVariable, null);
        return fixture.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("MapWeather:Enabled", enabled ? "true" : "false");
            if (mapsKey != null) builder.UseSetting("MapWeather:OpenWeather:MapsApiKey", mapsKey);
            if (roadKey != null) builder.UseSetting("MapWeather:OpenWeather:RoadRiskApiKey", roadKey);
            foreach (var (name, value) in settings ?? []) builder.UseSetting(name, value);
            if (logs != null) builder.UseSetting("Serilog:MinimumLevel:Default", "Verbose");
            builder.ConfigureServices(services =>
            {
                if (logs != null) services.AddSingleton<ILogEventSink>(logs);
                configure?.Invoke(services);
            });
        });
    }

    public static void Replace<TService>(this IServiceCollection services, TService instance) where TService : class
    {
        services.RemoveAll<TService>();
        services.AddSingleton(instance);
    }
}

/// <summary>Counts calls and returns what the test says per layer and hour.</summary>
internal sealed class FakeFieldSource : IWeatherFieldSource
{
    private int mCalls;
    public int Calls => Volatile.Read(ref mCalls);
    public List<(string Value, long Hour)> Requests { get; } = [];

    /// <summary>The answer for a request; the default is a JPEG whose bytes depend on the layer value and hour.</summary>
    public Func<string, long, WeatherFieldPicture> Answer { get; set; } = (value, hour) => new(WeatherSourceOutcome.Ok, MapWeatherTestKit.Jpeg(value.GetHashCode() ^ (int)hour));

    /// <summary>When set, every call waits for it (to make several requests overlap).</summary>
    public TaskCompletionSource? Gate { get; set; }

    public async Task<WeatherFieldPicture> GetPictureAsync(string providerValue, long hourUnixSeconds, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref mCalls);
        lock (Requests) Requests.Add((providerValue, hourUnixSeconds));
        if (Gate != null) await Gate.Task;
        return Answer(providerValue, hourUnixSeconds);
    }
}

/// <summary>Collects every log line of the host (message and exception text), for the key-leak searches.</summary>
internal sealed class LogCapture : ILogEventSink
{
    private readonly List<string> mLines = [];

    public void Emit(LogEvent logEvent)
    {
        var text = new StringBuilder(logEvent.RenderMessage());
        foreach (var property in logEvent.Properties) text.Append(' ').Append(property.Key).Append('=').Append(property.Value);
        if (logEvent.Exception != null) text.Append(' ').Append(logEvent.Exception);
        lock (mLines) mLines.Add(text.ToString());
    }

    public IReadOnlyList<string> Lines { get { lock (mLines) return [.. mLines]; } }
}

/// <summary>An HTTP handler that answers from a function and remembers every URL it was asked for.</summary>
internal sealed class FakeHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
{
    public List<string> Urls { get; } = [];
    public List<string> Bodies { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (Urls) Urls.Add(request.RequestUri!.ToString());
        if (request.Content != null)
        {
            var body = await request.Content.ReadAsStringAsync(cancellationToken);
            lock (Bodies) Bodies.Add(body);
        }
        return answer(request);
    }
}

/// <summary>A road source that answers from a function, remembers every batch it was asked, and can fail for chosen batches.</summary>
internal sealed class FakeRoadSource : IRoadConditionSource
{
    private readonly object _lock = new();
    public List<IReadOnlyList<RoadPoint>> Batches { get; } = [];
    public int Calls { get { lock (_lock) return Batches.Count; } }
    public IEnumerable<RoadPoint> AllPoints { get { lock (_lock) return Batches.SelectMany(b => b).ToList(); } }

    /// <summary>When set, a batch for which it returns true fails with a provider error.</summary>
    public Func<IReadOnlyList<RoadPoint>, bool>? FailWhen { get; set; }
    public Func<RoadPoint, RoadReading?> Answer { get; set; } = p => new RoadReading(p.Key, p.Time, 16, -3.5, 1.25, 0.4, 5.5, [new RoadAlert("Ice", 3, "Test sender")]);
    /// <summary>When set, every call waits for it first.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public async Task<IReadOnlyList<RoadReading>> GetAsync(IReadOnlyList<RoadPoint> points, CancellationToken cancellationToken)
    {
        lock (_lock) Batches.Add(points);
        if (Gate != null) await Gate.Task;
        if (FailWhen?.Invoke(points) == true) throw new WeatherUpstreamException("Road Risk answered HTTP 500.");
        return points.Select(Answer).OfType<RoadReading>().ToList();
    }
}
