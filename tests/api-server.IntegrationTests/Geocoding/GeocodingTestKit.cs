using api_server.Geocoding;
using exs.Geocoding;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace api_server.IntegrationTests.Geocoding;

/// <summary>Shared fakes of the geocoding tests. No test calls a provider: the geocoder or the providers are fakes.</summary>
internal static class GeocodingTestKit
{
    /// <summary>A host with the address lookup switched on and no real key (the developer's own key variables must never reach a test).</summary>
    public static WebApplicationFactory<Program> Host(ApiFixture fixture, Action<IServiceCollection>? configure = null, bool enabled = true)
    {
        Environment.SetEnvironmentVariable("GEOCODING_MAPTILER_API_KEY", null);
        Environment.SetEnvironmentVariable("OPENWEATHER_API_KEY", null);
        return fixture.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Geocoding:Enabled", enabled ? "true" : "false");
            builder.ConfigureServices(services => configure?.Invoke(services));
        });
    }

    public static async Task<HttpClient> AuthenticatedAsync(ApiFixture fixture, WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient();
        var (token, _) = await fixture.LoginAsync(client);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static void ReplaceGeocoder(this IServiceCollection services, IGeocoder geocoder)
    {
        services.RemoveAll<IGeocoder>();
        services.AddSingleton(geocoder);
    }

    /// <summary>The Dallas address every test answers with.</summary>
    public static GeoPlace Dallas(string provider = "nominatim-us") => new()
    {
        Latitude = 32.7767,
        Longitude = -96.797,
        Precision = GeoPrecision.Street,
        Name = null,
        Address = new GeoAddress
        {
            Label = "Main Street, Dallas, Texas, United States",
            Street = "Main Street",
            Locality = "Dallas",
            State = "Texas",
            StateCode = "US-TX",
            Country = "United States",
            CountryCode = "US",
        },
        Bounds = new GeoBounds(-96.9, 32.6, -96.6, 33.0),
        Provider = provider,
        Attribution = "© OpenStreetMap contributors",
    };
}

/// <summary>The geocoder of the controller tests: answers what the test says and remembers what it was asked.</summary>
internal sealed class FakeGeocoder : IGeocoder
{
    public Func<GeoReverseRequest, GeoReverseResult> OnReverse { get; set; } = _ => new GeoReverseResult { Status = GeoResultStatus.NotFound };
    public Func<GeoSearchRequest, GeoSearchResult> OnSearch { get; set; } = _ => new GeoSearchResult { Status = GeoResultStatus.NotFound };
    public List<GeoReverseRequest> ReverseRequests { get; } = [];
    public List<GeoSearchRequest> SearchRequests { get; } = [];

    public Task<GeoReverseResult> ReverseAsync(GeoReverseRequest request, CancellationToken cancellationToken)
    {
        lock (ReverseRequests) ReverseRequests.Add(request);
        return Task.FromResult(OnReverse(request));
    }

    public Task<GeoSearchResult> SearchAsync(GeoSearchRequest request, CancellationToken cancellationToken)
    {
        lock (SearchRequests) SearchRequests.Add(request);
        return Task.FromResult(OnSearch(request));
    }
}

/// <summary>A provider that is a fake: it replaces the real "nominatim-us" of the settings (same name and country) so the real geocoder, chain and store run around it.</summary>
internal sealed class CountingProvider : IGeocodingProvider
{
    private int mCalls;

    public string Name => "nominatim-us";
    public int Calls => Volatile.Read(ref mCalls);

    public GeoProviderInfo Info { get; } = new()
    {
        Type = "Nominatim",
        Reverse = true,
        Search = true,
        Structured = true,
        Countries = ["US"],
        MaxPrecision = GeoPrecision.House,
        MayStore = true,
        AllowsBulk = true,
        Attribution = "© OpenStreetMap contributors",
    };

    public Func<GeoProviderAnswer> Answer { get; set; } = () => GeoProviderAnswer.Found([GeocodingTestKit.Dallas()]);

    public Task<GeoProviderAnswer> ReverseAsync(GeoReverseRequest request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref mCalls);
        return Task.FromResult(Answer());
    }

    public Task<GeoProviderAnswer> SearchAsync(GeoSearchRequest request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref mCalls);
        return Task.FromResult(Answer());
    }
}
