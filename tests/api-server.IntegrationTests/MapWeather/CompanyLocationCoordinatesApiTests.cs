using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using db_model.Companies;
using db_model.Contacts;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace api_server.IntegrationTests.MapWeather;

/// <summary>The latitude and longitude of a company address (PUT /api/contacts/companies/{id}): accepted, returned, validated, and kept when an older form saves the same address.</summary>
[Collection(ApiCollection.Name)]
public sealed class CompanyLocationCoordinatesApiTests : IAsyncLifetime
{
    private readonly ApiFixture _fixture;

    public CompanyLocationCoordinatesApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static object Address(double? lat, double? lon, string street = "1 Main St", int? id = null) =>
        new { Id = id, Name = "HQ", Street = street, City = "Chicago", State = "IL", Zip = "60601", Latitude = lat, Longitude = lon, IsJobSite = true, IsBilling = false };

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, int companyId, params object[] locations) =>
        client.PutAsJsonAsync($"/api/contacts/companies/{companyId}", new { Name = "Own company", Locations = locations });

    private async Task<List<CompanyLocation>> StoredAsync(int companyId) =>
        await _fixture.QueryDbAsync(db => db.Set<CompanyLocation>().AsNoTracking().Where(l => l.CompanyId == companyId).OrderBy(l => l.Id).ToListAsync());

    [Fact]
    public async Task Coordinates_AreStored_AndComeBackInTheCompanyAnswer()
    {
        var companyId = await CreateCompanyAsync();
        var client = await ClientForAsync(companyId);

        var response = await PutAsync(client, companyId, Address(41.8781, -87.6298));

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var location = json.RootElement.GetProperty("Locations")[0];
        location.GetProperty("Latitude").GetDouble().ShouldBe(41.8781);
        location.GetProperty("Longitude").GetDouble().ShouldBe(-87.6298);
        var stored = (await StoredAsync(companyId)).ShouldHaveSingleItem();
        stored.Latitude.ShouldBe(41.8781);
        stored.Longitude.ShouldBe(-87.6298);
    }

    [Fact]
    public async Task WithoutCoordinates_BothStayNull_AndTheAnswerOmitsThem()
    {
        var companyId = await CreateCompanyAsync();
        var client = await ClientForAsync(companyId);

        var response = await PutAsync(client, companyId, Address(null, null));

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("Locations")[0].TryGetProperty("Latitude", out _).ShouldBeFalse();
        var stored = (await StoredAsync(companyId)).ShouldHaveSingleItem();
        stored.Latitude.ShouldBeNull();
        stored.Longitude.ShouldBeNull();
    }

    [Theory]
    [InlineData(41.0, null)]       // one of the two
    [InlineData(null, -87.0)]
    [InlineData(90.5, 10.0)]       // out of range
    [InlineData(-90.5, 10.0)]
    [InlineData(10.0, 180.5)]
    [InlineData(10.0, -180.5)]
    public async Task OneMissingOrOutOfRange_Is400_AndNothingIsStored(double? latitude, double? longitude)
    {
        var companyId = await CreateCompanyAsync();
        var client = await ClientForAsync(companyId);

        var response = await PutAsync(client, companyId, Address(latitude, longitude));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await StoredAsync(companyId)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(90.0, 180.0)]
    [InlineData(-90.0, -180.0)]
    [InlineData(0.0, 0.0)]
    public async Task TheLimitsThemselvesAreAccepted(double latitude, double longitude)
    {
        var companyId = await CreateCompanyAsync();
        var client = await ClientForAsync(companyId);

        (await PutAsync(client, companyId, Address(latitude, longitude))).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await StoredAsync(companyId)).Single().Latitude.ShouldBe(latitude);
    }

    [Fact]
    public async Task SavingTheSameAddressWithoutCoordinates_KeepsThem_ButAChangedAddressDropsThem_AndNewCoordinatesReplaceThem()
    {
        var companyId = await CreateCompanyAsync();
        var client = await ClientForAsync(companyId);
        (await PutAsync(client, companyId, Address(41.8781, -87.6298))).EnsureSuccessStatusCode();
        var id = (await StoredAsync(companyId)).Single().Id;

        // An older form saves the same address and does not know the coordinates.
        (await PutAsync(client, companyId, Address(null, null, id: id))).EnsureSuccessStatusCode();
        var kept = (await StoredAsync(companyId)).Single();
        kept.Latitude.ShouldBe(41.8781);
        kept.Longitude.ShouldBe(-87.6298);

        // New coordinates replace them.
        (await PutAsync(client, companyId, Address(43.65, -79.38, id: id))).EnsureSuccessStatusCode();
        var replaced = (await StoredAsync(companyId)).Single();
        replaced.Latitude.ShouldBe(43.65);
        replaced.Longitude.ShouldBe(-79.38);

        // The street changed and no coordinates came with it: the old ones would point at the old place.
        (await PutAsync(client, companyId, Address(null, null, street: "2 Other Rd", id: id))).EnsureSuccessStatusCode();
        var dropped = (await StoredAsync(companyId)).Single();
        dropped.Street.ShouldBe("2 Other Rd");
        dropped.Latitude.ShouldBeNull();
        dropped.Longitude.ShouldBeNull();
    }

    // ── helpers ────────────────────────────────────────────────────────────────────────────────

    private async Task<HttpClient> ClientForAsync(int companyId)
    {
        var client = _fixture.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth_cookie/portal_login", new { UserName = ApiFixture.TestUserName, Password = ApiFixture.TestPassword });
        login.EnsureSuccessStatusCode();
        var loginBody = await login.Content.ReadFromJsonAsync<JsonElement>();
        var loginToken = loginBody.EnumerateObject().First(p => p.Name.Equals("AccessToken", StringComparison.OrdinalIgnoreCase)).Value.GetString()!;
        var sessionId = SessionIdOf(loginToken);
        await _fixture.QueryDbAsync(db => db.Set<User>().Where(u => u.Id == _fixture.TestUserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.CompanyId, companyId)));
        var tokens = _fixture.Services.GetRequiredService<api_server.Auth.TokenService>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.CreateAccessToken(_fixture.TestUserId.ToString(), sessionId, companyId));
        return client;
    }

    private static string SessionIdOf(string jwt)
    {
        var payload = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        using var json = JsonDocument.Parse(Convert.FromBase64String(payload));
        return json.RootElement.GetProperty("sid").GetString()!;
    }

    private Task<int> CreateCompanyAsync() =>
        _fixture.QueryDbAsync(async db =>
        {
            var company = new Company { Name = "Company " + Guid.NewGuid().ToString("N")[..6], KindId = CompanyKind.Account, StatusId = CompanyStatus.Active };
            db.Add(company);
            await db.SaveChangesAsync();
            return company.Id;
        });
}
