using System.Net;
using System.Text.Json;
using exs.Geocoding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;

namespace api_server.IntegrationTests.Geocoding;

/// <summary>GET /api/geocoding/reverse and /search (geocoding_spec.md section 7): status codes, validation, mapping and the Geocoding:Enabled switch.</summary>
[Collection(ApiCollection.Name)]
public sealed class GeocodingApiTests : IAsyncLifetime
{
    private readonly ApiFixture _fixture;

    public GeocodingApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WithoutToken_BothEndpointsReturn401()
    {
        var geocoder = new FakeGeocoder();
        using var host = GeocodingTestKit.Host(_fixture, s => s.ReplaceGeocoder(geocoder));
        var client = host.CreateClient();

        (await client.GetAsync("/api/geocoding/reverse?lat=32.7&lon=-96.8", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetAsync("/api/geocoding/search?q=dallas", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        geocoder.ReverseRequests.ShouldBeEmpty();
        geocoder.SearchRequests.ShouldBeEmpty();
    }

    [Fact]
    public async Task TheShippedSettings_HaveItSwitchedOff_BothAnswer404WithTheCodeNotFound()
    {
        // the default host reads appsettings.json, where Geocoding:Enabled is false and no key is set
        var client = await _fixture.CreateAuthenticatedClientAsync();

        foreach (var url in new[] { "/api/geocoding/reverse?lat=32.7&lon=-96.8", "/api/geocoding/search?q=dallas" })
        {
            var response = await client.GetAsync(url, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound, url);
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
            problem.RootElement.GetProperty("code").GetString().ShouldBe("NotFound");
            problem.RootElement.GetProperty("detail").GetString().ShouldNotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public async Task SwitchedOffByTheSetting_BothAnswer404AndNothingIsAsked()
    {
        var geocoder = new FakeGeocoder();
        using var host = GeocodingTestKit.Host(_fixture, s => s.ReplaceGeocoder(geocoder), enabled: false);
        var client = await GeocodingTestKit.AuthenticatedAsync(_fixture, host);

        (await client.GetAsync("/api/geocoding/reverse?lat=32.7&lon=-96.8", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.GetAsync("/api/geocoding/search?q=dallas", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        geocoder.ReverseRequests.ShouldBeEmpty();
        geocoder.SearchRequests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Reverse_Found_ReturnsThePlaceFieldForField_AndAsksWithThePointAndLanguage()
    {
        var geocoder = new FakeGeocoder { OnReverse = _ => new GeoReverseResult { Status = GeoResultStatus.Found, Place = GeocodingTestKit.Dallas() } };
        using var host = GeocodingTestKit.Host(_fixture, s => s.ReplaceGeocoder(geocoder));
        var client = await GeocodingTestKit.AuthenticatedAsync(_fixture, host);

        var response = await client.GetAsync("/api/geocoding/reverse?lat=32.78&lon=-96.80&language=uk", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var place = json.RootElement.GetProperty("Place");
        place.GetProperty("Latitude").GetDouble().ShouldBe(32.7767);
        place.GetProperty("Longitude").GetDouble().ShouldBe(-96.797);
        place.GetProperty("Precision").GetString().ShouldBe("Street");
        place.GetProperty("Provider").GetString().ShouldBe("nominatim-us");
        place.GetProperty("Attribution").GetString().ShouldBe("© OpenStreetMap contributors");
        place.TryGetProperty("Name", out _).ShouldBeFalse("nulls are omitted");
        var address = place.GetProperty("Address");
        address.GetProperty("Label").GetString().ShouldBe("Main Street, Dallas, Texas, United States");
        address.GetProperty("StateCode").GetString().ShouldBe("US-TX");
        address.GetProperty("CountryCode").GetString().ShouldBe("US");
        place.GetProperty("Bounds").GetProperty("West").GetDouble().ShouldBe(-96.9);
        place.GetProperty("Bounds").GetProperty("North").GetDouble().ShouldBe(33.0);

        var asked = geocoder.ReverseRequests.ShouldHaveSingleItem();
        asked.Latitude.ShouldBe(32.78);
        asked.Longitude.ShouldBe(-96.80);
        asked.Language.ShouldBe("uk");
        asked.Usage.ShouldBe(GeoUsage.Interactive);
    }

    [Fact]
    public async Task Reverse_NothingThere_Is200WithoutAPlace()
    {
        var geocoder = new FakeGeocoder { OnReverse = _ => new GeoReverseResult { Status = GeoResultStatus.NotFound } };
        using var host = GeocodingTestKit.Host(_fixture, s => s.ReplaceGeocoder(geocoder));
        var client = await GeocodingTestKit.AuthenticatedAsync(_fixture, host);

        var response = await client.GetAsync("/api/geocoding/reverse?lat=0&lon=0", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        json.RootElement.TryGetProperty("Place", out _).ShouldBeFalse();
        geocoder.ReverseRequests.ShouldHaveSingleItem().Language.ShouldBe("en");
    }

    [Fact]
    public async Task Reverse_EveryProviderFailed_Is503WithTheCodeGeocodingUnavailable()
    {
        var geocoder = new FakeGeocoder { OnReverse = _ => new GeoReverseResult { Status = GeoResultStatus.Failed } };
        using var host = GeocodingTestKit.Host(_fixture, s => s.ReplaceGeocoder(geocoder));
        var client = await GeocodingTestKit.AuthenticatedAsync(_fixture, host);

        var response = await client.GetAsync("/api/geocoding/reverse?lat=32.7&lon=-96.8", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        problem.RootElement.GetProperty("code").GetString().ShouldBe("GeocodingUnavailable");
        problem.RootElement.GetProperty("detail").GetString().ShouldNotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("lat=91&lon=0", "Lat")]
    [InlineData("lat=-90.5&lon=0", "Lat")]
    [InlineData("lat=0&lon=181", "Lon")]
    [InlineData("lat=0&lon=-180.1", "Lon")]
    [InlineData("lon=10", "Lat")]
    [InlineData("lat=10", "Lon")]
    [InlineData("lat=abc&lon=10", "Lat")]
    [InlineData("lat=NaN&lon=10", "Lat")]
    [InlineData("lat=1&lon=2&language=abcdefghijklmnop", "Language")]
    public async Task Reverse_BadInput_Is400ValidationFailed_WithTheFieldNamed_AndTheGeocoderIsNotAsked(string query, string field)
    {
        var geocoder = new FakeGeocoder();
        using var host = GeocodingTestKit.Host(_fixture, s => s.ReplaceGeocoder(geocoder));
        var client = await GeocodingTestKit.AuthenticatedAsync(_fixture, host);

        var response = await client.GetAsync("/api/geocoding/reverse?" + query, Ct);

        await ShouldBeValidationFailureAsync(response, field);
        geocoder.ReverseRequests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Search_Found_MapsThePlaces_AndPassesEveryParameterOn()
    {
        var geocoder = new FakeGeocoder
        {
            OnSearch = _ => new GeoSearchResult { Status = GeoResultStatus.Found, Places = [GeocodingTestKit.Dallas(), GeocodingTestKit.Dallas("maptiler")], Limited = ["US"] },
        };
        using var host = GeocodingTestKit.Host(_fixture, s => s.ReplaceGeocoder(geocoder));
        var client = await GeocodingTestKit.AuthenticatedAsync(_fixture, host);

        var response = await client.GetAsync("/api/geocoding/search?q=%20main%20street%20&language=en&countries=us,%20ca,US&near=32.78,-96.80&bounds=-97.1,32.6,-96.5,33.0&limit=3&autocomplete=true", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var places = json.RootElement.GetProperty("Places").EnumerateArray().ToList();
        places.Select(p => p.GetProperty("Provider").GetString()).ToList().ShouldBe(["nominatim-us", "maptiler"]);
        json.RootElement.GetProperty("Limited").EnumerateArray().Select(e => e.GetString()).ToList().ShouldBe(["US"]);

        var asked = geocoder.SearchRequests.ShouldHaveSingleItem();
        asked.Query.ShouldBe("main street");
        asked.IsStructured.ShouldBeFalse();
        asked.Mode.ShouldBe(GeoSearchMode.Autocomplete);
        asked.Countries.ShouldBe(["US", "CA"]);
        asked.Near.ShouldBe(new GeoPoint(32.78, -96.80));
        asked.Bounds.ShouldBe(new GeoBounds(-97.1, 32.6, -96.5, 33.0));
        asked.Limit.ShouldBe(3);
        asked.Language.ShouldBe("en");
        asked.Usage.ShouldBe(GeoUsage.Interactive);
    }

    [Fact]
    public async Task Search_Structured_PassesThePartsOn_WithTheDefaultLimitAndLanguage()
    {
        var geocoder = new FakeGeocoder { OnSearch = _ => new GeoSearchResult { Status = GeoResultStatus.Found, Places = [GeocodingTestKit.Dallas()] } };
        using var host = GeocodingTestKit.Host(_fixture, s => s.ReplaceGeocoder(geocoder));
        var client = await GeocodingTestKit.AuthenticatedAsync(_fixture, host);

        var response = await client.GetAsync("/api/geocoding/search?street=1%20Main%20St&city=Dallas&state=TX&postalCode=75201&country=US", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        json.RootElement.TryGetProperty("Limited", out _).ShouldBeFalse();
        var asked = geocoder.SearchRequests.ShouldHaveSingleItem();
        asked.IsStructured.ShouldBeTrue();
        asked.Query.ShouldBeNull();
        (asked.Street, asked.City, asked.State, asked.PostalCode, asked.Country).ShouldBe(("1 Main St", "Dallas", "TX", "75201", "US"));
        asked.Mode.ShouldBe(GeoSearchMode.Full);
        asked.Limit.ShouldBe(5);
        asked.Language.ShouldBe("en");
        asked.Countries.ShouldBeEmpty();
        asked.Near.ShouldBeNull();
        asked.Bounds.ShouldBeNull();
    }

    [Fact]
    public async Task Search_NothingFound_Is200WithAnEmptyList_AndAllFailedIs503()
    {
        var geocoder = new FakeGeocoder { OnSearch = _ => new GeoSearchResult { Status = GeoResultStatus.NotFound } };
        using var host = GeocodingTestKit.Host(_fixture, s => s.ReplaceGeocoder(geocoder));
        var client = await GeocodingTestKit.AuthenticatedAsync(_fixture, host);

        var empty = await client.GetAsync("/api/geocoding/search?q=nowhere", Ct);
        empty.StatusCode.ShouldBe(HttpStatusCode.OK);
        using (var json = JsonDocument.Parse(await empty.Content.ReadAsStringAsync(Ct)))
        {
            json.RootElement.GetProperty("Places").GetArrayLength().ShouldBe(0);
        }

        geocoder.OnSearch = _ => new GeoSearchResult { Status = GeoResultStatus.Failed };
        var failed = await client.GetAsync("/api/geocoding/search?q=anywhere", Ct);
        failed.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        using var problem = JsonDocument.Parse(await failed.Content.ReadAsStringAsync(Ct));
        problem.RootElement.GetProperty("code").GetString().ShouldBe("GeocodingUnavailable");
    }

    [Theory]
    [InlineData("language=en", "Q")]                                      // neither q nor a structured part
    [InlineData("q=%20%20", "Q")]                                         // blank is neither
    [InlineData("q=main&city=Dallas", "Q")]                               // both
    [InlineData("q=main&limit=0", "Limit")]
    [InlineData("q=main&limit=11", "Limit")]
    [InlineData("q=main&countries=USA", "Countries")]
    [InlineData("q=main&countries=U1", "Countries")]
    [InlineData("q=main&countries=US,,12", "Countries")]
    [InlineData("q=main&near=32.78", "Near")]
    [InlineData("q=main&near=91,0", "Near")]
    [InlineData("q=main&near=a,b", "Near")]
    [InlineData("q=main&bounds=1,2,3", "Bounds")]
    [InlineData("q=main&bounds=-97,40,-96,33", "Bounds")]                // south above north
    [InlineData("q=main&bounds=-181,10,-96,33", "Bounds")]
    public async Task Search_BadInput_Is400ValidationFailed_WithTheFieldNamed_AndTheGeocoderIsNotAsked(string query, string field)
    {
        var geocoder = new FakeGeocoder();
        using var host = GeocodingTestKit.Host(_fixture, s => s.ReplaceGeocoder(geocoder));
        var client = await GeocodingTestKit.AuthenticatedAsync(_fixture, host);

        var response = await client.GetAsync("/api/geocoding/search?" + query, Ct);

        await ShouldBeValidationFailureAsync(response, field);
        geocoder.SearchRequests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Search_TooLongText_Is400()
    {
        var geocoder = new FakeGeocoder();
        using var host = GeocodingTestKit.Host(_fixture, s => s.ReplaceGeocoder(geocoder));
        var client = await GeocodingTestKit.AuthenticatedAsync(_fixture, host);

        var response = await client.GetAsync("/api/geocoding/search?q=" + new string('a', 301), Ct);

        await ShouldBeValidationFailureAsync(response, "Q");
        geocoder.SearchRequests.ShouldBeEmpty();
    }

    [Fact]
    public async Task TheRealGeocoderAndTheRealChain_ServeAnEndpointCall_AndTheCountedProviderIsAskedOnce()
    {
        var provider = new CountingProvider();
        using var host = GeocodingTestKit.Host(_fixture, s =>
        {
            s.RemoveAll<IGeocodingProvider>();
            s.AddSingleton<IGeocodingProvider>(provider);
        });
        var client = await GeocodingTestKit.AuthenticatedAsync(_fixture, host);

        var first = await client.GetAsync("/api/geocoding/reverse?lat=32.7767&lon=-96.7970", Ct);
        var second = await client.GetAsync("/api/geocoding/reverse?lat=32.77671&lon=-96.79701", Ct);   // the same 11 m cell

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await second.Content.ReadAsStringAsync(Ct));
        json.RootElement.GetProperty("Place").GetProperty("Address").GetProperty("Locality").GetString().ShouldBe("Dallas");
        provider.Calls.ShouldBe(1);
    }

    [Fact]
    public void OpenWeatherUsesTheMapWeatherKey_WhenGeocodingHasNoneOfItsOwn_AndItsOwnKeyWins()
    {
        Environment.SetEnvironmentVariable("OPENWEATHER_MAPS_API_KEY", null);
        using (var host = GeocodingTestKit.Host(_fixture).WithWebHostBuilder(b => b.UseSetting("MapWeather:OpenWeather:MapsApiKey", "MAPKEY-test-1")))
        {
            var openWeather = host.Services.GetRequiredService<GeocodingConfiguration>().Providers["openweather"];
            openWeather.Configured.ShouldBeTrue();
            openWeather.KeySource.ShouldBe("setting");
        }
        using (var host = GeocodingTestKit.Host(_fixture).WithWebHostBuilder(b =>
               {
                   b.UseSetting("MapWeather:OpenWeather:MapsApiKey", "MAPKEY-test-1");
                   b.UseSetting("Geocoding:Providers:openweather:ApiKey", "OWNKEY-test-2");
               }))
        {
            host.Services.GetRequiredService<GeocodingConfiguration>().Providers["openweather"].KeySource.ShouldBe("setting");
        }
        using (var host = GeocodingTestKit.Host(_fixture))
        {
            host.Services.GetRequiredService<GeocodingConfiguration>().Providers["openweather"].Configured.ShouldBeFalse("no key anywhere");
        }
    }

    private static async Task ShouldBeValidationFailureAsync(HttpResponseMessage response, string field)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        problem.RootElement.GetProperty("code").GetString().ShouldBe("ValidationFailed");
        var errors = problem.RootElement.GetProperty("errors");
        errors.TryGetProperty(field, out var messages).ShouldBeTrue($"errors has no entry for {field}: {errors}");
        messages.GetArrayLength().ShouldBeGreaterThan(0);
    }
}
