using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>GET and PUT /api/companies/current/settings, and how a company default reaches the merged user settings.</summary>
[Collection(ApiCollection.Name)]
public sealed class CompanySettingsApiTests : IAsyncLifetime
{
    private const string Url = "/api/companies/current/settings";
    private readonly ApiFixture _fixture;

    public CompanySettingsApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed record Setting(string Name, string? Value);

    private static Task<HttpResponseMessage> Put(HttpClient client, string name, string? value) => client.PutAsJsonAsync(Url, new { Name = name, Value = value });

    private async Task SeedAsync(string name, string? value, int? userId, int? companyId, short? app = null)
    {
        await _fixture.QueryDbAsync(async db =>
        {
            db.Set<UserSettings>().Add(new UserSettings { Name = name, Value = value, UserId = userId, CompanyId = companyId, ClientApplicationId = app });
            await db.SaveChangesAsync();
            return 0;
        });
    }

    private static async Task<JsonElement> ProblemOf(HttpResponseMessage response) => (await response.Content.ReadFromJsonAsync<JsonElement>());

    [Fact]
    public async Task WithoutToken_Returns401()
    {
        var client = _fixture.CreateClient();

        (await client.GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Put(client, "units", "\"Metric\"")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_ReturnsOnlyThisCompanysRows()
    {
        var (_, otherCompany) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var (client, company) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        (await client.GetFromJsonAsync<List<Setting>>(Url))!.ShouldBeEmpty();
        await SeedAsync("units", "\"Metric\"", null, company);
        await SeedAsync("timeZone", "\"UTC\"", null, otherCompany);
        await SeedAsync("dateFormat", "\"MM/DD/YYYY\"", _fixture.TestUserId, null);
        await SeedAsync("taxRate", "5", null, null);
        await SeedAsync("businessHours", "[]", null, company, app: 5);

        var rows = (await client.GetFromJsonAsync<List<Setting>>(Url))!;

        rows.ShouldBe([new Setting("units", "\"Metric\"")]);
    }

    [Fact]
    public async Task Put_CreatesTheCompanyRow_AndUpdatesItWithoutDuplicating()
    {
        var (client, company) = await CompanyTestClients.CreateAdministratorAsync(_fixture);

        var first = await Put(client, "units", "\"Metric\"");
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await first.Content.ReadFromJsonAsync<Setting>()).ShouldBe(new Setting("units", "\"Metric\""));
        (await Put(client, "units", "\"Standard\"")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var rows = await _fixture.QueryDbAsync(db => db.Set<UserSettings>().AsNoTracking().Where(s => s.Name == "units").ToListAsync());
        var row = rows.ShouldHaveSingleItem();
        row.UserId.ShouldBeNull();
        row.CompanyId.ShouldBe(company);
        row.ClientApplicationId.ShouldBeNull();
        row.ClientDevicePlatformId.ShouldBeNull();
        row.Value.ShouldBe("\"Standard\"");
    }

    [Fact]
    public async Task Put_StoresCanonicalText()
    {
        var (client, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);

        var response = await Put(client, "taxRate", " 7.500 ");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetFromJsonAsync<List<Setting>>(Url))!.ShouldBe([new Setting("taxRate", "7.5")]);
    }

    [Fact]
    public async Task Put_SameNameInTwoCompanies_IsIndependent()
    {
        var (a, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var (b, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);

        await Put(a, "units", "\"Metric\"");
        await Put(b, "units", "\"Standard\"");

        (await a.GetFromJsonAsync<List<Setting>>(Url))!.Single().Value.ShouldBe("\"Metric\"");
        (await b.GetFromJsonAsync<List<Setting>>(Url))!.Single().Value.ShouldBe("\"Standard\"");
    }

    [Fact]
    public async Task Put_NullValue_RemovesTheRow_AndRemovingAgainIsStillOk()
    {
        var (client, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        await Put(client, "units", "\"Metric\"");

        var removed = await Put(client, "units", null);
        removed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await removed.Content.ReadFromJsonAsync<Setting>())!.Value.ShouldBeNull();
        (await Put(client, "units", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await _fixture.QueryDbAsync(db => db.Set<UserSettings>().AsNoTracking().Where(s => s.Name == "units").ToListAsync())).ShouldBeEmpty();
    }

    [Fact]
    public async Task Put_NullValue_LeavesOtherRowsAlone()
    {
        var (client, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var (other, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        await Put(client, "units", "\"Metric\"");
        await Put(other, "units", "\"Metric\"");
        await SeedAsync("units", "\"Standard\"", null, null);

        await Put(client, "units", null);

        (await _fixture.QueryDbAsync(db => db.Set<UserSettings>().AsNoTracking().Where(s => s.Name == "units").CountAsync())).ShouldBe(2);
    }

    [Fact]
    public async Task Put_UnknownName_Returns400UnknownSetting()
    {
        var (client, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);

        var response = await Put(client, "currency", "\"USD\"");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ProblemOf(response)).GetProperty("code").GetString().ShouldBe("UnknownSetting");
        (await Put(client, "Units", "\"Metric\"")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Put(client, "currency", null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("units", "\"Imperial\"")]
    [InlineData("units", "not json")]
    [InlineData("timeZone", "\"Europe/Paris\"")]
    [InlineData("dateFormat", "\"DD-MM-YYYY\"")]
    [InlineData("businessHours", "[]")]
    [InlineData("taxRate", "100")]
    [InlineData("taxRate", "-1")]
    [InlineData("taxRate", "7.5555")]
    [InlineData("taxRate", "\"7.5\"")]
    public async Task Put_InvalidValue_Returns400InvalidSettingValue_WithTheReasonOnValue(string name, string value)
    {
        var (client, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);

        var response = await Put(client, name, value);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await ProblemOf(response);
        problem.GetProperty("code").GetString().ShouldBe("InvalidSettingValue");
        problem.GetProperty("errors").GetProperty("Value")[0].GetString().ShouldNotBeNullOrWhiteSpace();
        problem.GetProperty("detail").GetString().ShouldNotBeNullOrWhiteSpace();
        (await _fixture.QueryDbAsync(db => db.Set<UserSettings>().AsNoTracking().CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task Put_TooLongNameOrValue_ReturnsValidationFailed()
    {
        var (client, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);

        var longName = await Put(client, new string('n', CompanySettings.CompanySettingLimits.Name + 1), "1");
        var longValue = await Put(client, "businessHours", new string(' ', CompanySettings.CompanySettingLimits.Value + 1));

        longName.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ProblemOf(longName)).GetProperty("code").GetString().ShouldBe("ValidationFailed");
        longValue.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Put_ValidBusinessHours_RoundTrips()
    {
        var (client, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var hours = JsonSerializer.Serialize(Enumerable.Range(0, 7).Select(d => new { Day = d, Open = d != 0, Opens = "07:00", Closes = "18:00" }));

        (await Put(client, "businessHours", hours)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await client.GetFromJsonAsync<List<Setting>>(Url))!.Single().Value.ShouldBe(hours);
    }

    [Fact]
    public async Task CompanyDefault_ReachesMembersMergedSettings_NotOtherCompanies_AndTheUsersOwnValueWins()
    {
        var (member, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var (outsider, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        await SeedAsync("units", "\"Standard\"", null, null);
        await Put(member, "units", "\"Metric\"");

        string? Merged(List<Setting> s) => s.SingleOrDefault(x => x.Name == "units")?.Value;
        const string merged = "/api/users/me/settings?clientApplicationId=5&clientDevicePlatformId=1";

        Merged((await member.GetFromJsonAsync<List<Setting>>(merged))!).ShouldBe("\"Metric\"");
        Merged((await outsider.GetFromJsonAsync<List<Setting>>(merged))!).ShouldBe("\"Standard\"");

        await member.PutAsJsonAsync("/api/users/me/settings", new { Name = "units", Value = "\"Standard\"" });
        await Put(member, "units", "\"Metric\"");
        Merged((await member.GetFromJsonAsync<List<Setting>>(merged))!).ShouldBe("\"Standard\"");

        await member.PutAsJsonAsync("/api/users/me/settings", new { Name = "units", Value = (string?)null });
        Merged((await member.GetFromJsonAsync<List<Setting>>(merged))!).ShouldBe("\"Metric\"");
    }
}
