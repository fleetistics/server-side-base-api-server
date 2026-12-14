using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using api_server.MapIcons;
using db_model.Companies;
using db_model.MapIcons;
using db_model.UserManagement;
using mf.aiApi.mainDatabase.DatabaseContext;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>
/// GET /api/map-icons/change-log (companyMapIcons_spec.md section 6.6) over HTTP against a real PostgreSQL. The entries come from the real
/// endpoints (create an icon, set and reset an assignment); a row of another company is inserted directly.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MapIconChangeLogApiTests : IAsyncLifetime
{
    private const string Url = "/api/map-icons/change-log";
    private const string Assignments = "/api/map-icons/assignments";

    private readonly ApiFixture _fixture;

    public MapIconChangeLogApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed class OwnerIs(int userId) : IMapIconPortalOwner
    {
        public bool IsPortalOwner(int id) => id == userId;
    }

    private WebApplicationFactory<Program> Host(bool owner) => owner
        ? _fixture.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.Replace(ServiceDescriptor.Singleton<IMapIconPortalOwner>(new OwnerIs(_fixture.TestUserId)))))
        : _fixture;

    /// <summary>A signed-in client; with <paramref name="companyClaim"/> the token names that company instead of the user's own.</summary>
    private async Task<HttpClient> ClientAsync(bool owner, int? companyClaim = null)
    {
        var host = Host(owner);
        var client = host.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth_cookie/portal_login", new { UserName = ApiFixture.TestUserName, Password = ApiFixture.TestPassword });
        login.EnsureSuccessStatusCode();
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        var token = body.EnumerateObject().First(p => p.Name.Equals("AccessToken", StringComparison.OrdinalIgnoreCase)).Value.GetString()!;
        if (companyClaim != null)
        {
            var payload = token.Split('.')[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
            using var json = JsonDocument.Parse(Convert.FromBase64String(payload));
            var sessionId = json.RootElement.GetProperty("sid").GetString()!;
            token = host.Services.GetRequiredService<api_server.Auth.TokenService>().CreateAccessToken(_fixture.TestUserId.ToString(), sessionId, companyClaim.Value);
        }
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private Task<T> Db<T>(Func<MainDatabaseContext, Task<T>> query) => _fixture.QueryDbAsync(query);

    private Task<int> OwnCompanyAsync() => Db(db => db.Set<User>().Where(u => u.Id == _fixture.TestUserId).Select(u => u.CompanyId).SingleAsync());

    private Task<int> CreateCompanyAsync() => Db(async db =>
    {
        var company = new Company { Name = "Company " + Guid.NewGuid().ToString("N")[..6], KindId = CompanyKind.Account, StatusId = CompanyStatus.Active };
        db.Add(company);
        await db.SaveChangesAsync();
        return company.Id;
    });

    private static byte[] Svg(string text) => Encoding.UTF8.GetBytes(
        $"""<svg xmlns="http://www.w3.org/2000/svg" width="65" height="65" viewBox="0 0 65 65"><title>{text}</title><path d="M10 10h45v45h-45z" fill="#336699"/></svg>""");

    private async Task<int> CreateIconAsync(string name)
    {
        var owner = await ClientAsync(owner: true);
        var form = new MultipartFormDataContent { { new StringContent(name), "Name" }, { new StringContent(MapIconCategory.Assets.ToString()), "CategoryId" } };
        foreach (var color in new[] { "Blue", "Orange", "Red", "Black" })
        {
            var part = new ByteArrayContent(Svg(name + color));
            part.Headers.ContentType = new MediaTypeHeaderValue("image/svg+xml");
            form.Add(part, "File" + color, color + ".svg");
        }
        var response = await owner.PostAsync("/api/map-icons", form);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return Prop(await response.Content.ReadFromJsonAsync<JsonElement>(), "id").GetInt32();
    }

    private static JsonElement Prop(JsonElement element, string name) =>
        element.EnumerateObject().First(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;

    private static bool IsNullOrMissing(JsonElement element, string name) =>
        !element.EnumerateObject().Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind != JsonValueKind.Null);

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<int> SetAsync(HttpClient client, string scope, string category, string? kind, string? state, int iconId, string color)
    {
        var response = await client.PutAsJsonAsync(Assignments, new { Scope = scope, Category = category, Kind = kind, State = state, IconId = iconId, ColorKey = color });
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return Prop(await JsonOf(response), "id").GetInt32();
    }

    private static List<JsonElement> Items(JsonElement page) => Prop(page, "items").EnumerateArray().ToList();

    // ---- who may read ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task WithoutTokenIs401AndAnOutsiderOrSuspendedUserIs403()
    {
        (await _fixture.CreateClient().GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var outsider = await ClientAsync(owner: false, companyClaim: await CreateCompanyAsync());
        var refused = await outsider.GetAsync(Url);
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        Prop(await JsonOf(refused), "code").GetString().ShouldBe("NotAllowed");

        var suspended = await ClientAsync(owner: false);
        await Db(async db => await db.Set<User>().Where(u => u.Id == _fixture.TestUserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.StatusId, UserStatus.Suspended)));
        (await suspended.GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---- what the owner sees -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task TheOwnerSeesEveryEntryNewestFirstWithNamesAndTheDetailsAsAValue()
    {
        var iconId = await CreateIconAsync("History");                                    // IconCreated, library
        var owner = await ClientAsync(owner: true);
        var member = await ClientAsync(owner: false);
        await SetAsync(owner, "platform", "assets", null, "idle", iconId, "orange");     // AssignmentSet, platform
        var companyId = await OwnCompanyAsync();
        var rowId = await SetAsync(member, "company", "assets", "truck", null, iconId, "blue");   // AssignmentSet, the company's
        (await member.DeleteAsync($"{Assignments}/{rowId}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);   // AssignmentReset
        var otherCompany = await CreateCompanyAsync();
        await Db(async db =>
        {
            db.Add(new MapIconChangeLog { CreationDate = DateTime.UtcNow, LatestUpdate = DateTime.UtcNow, CompanyId = otherCompany, ActionId = MapIconChangeAction.AssignmentSet, Details = "{\"note\":\"other\"}" });
            return await db.SaveChangesAsync();
        });

        var response = await owner.GetAsync(Url);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var page = await JsonOf(response);
        Prop(page, "total").GetInt32().ShouldBe(5);
        var items = Items(page);
        items.Select(i => Prop(i, "action").GetString()).ShouldBe(["Assignment set", "Assignment reset to default", "Assignment set", "Assignment set", "Icon created"]);   // newest first
        var ids = items.Select(i => Prop(i, "id").GetInt64()).ToList();
        ids.ShouldBe(ids.OrderByDescending(x => x).ToList());

        var other = items[0];
        Prop(other, "companyId").GetInt32().ShouldBe(otherCompany);
        Prop(other, "companyName").GetString().ShouldStartWith("Company ");
        IsNullOrMissing(other, "userName").ShouldBeTrue();   // no user was recorded
        Prop(Prop(other, "details"), "note").GetString().ShouldBe("other");   // JSON, not an escaped string

        var reset = items[1];
        Prop(reset, "companyId").GetInt32().ShouldBe(companyId);
        IsNullOrMissing(reset, "assignmentId").ShouldBeTrue();   // the row is gone
        Prop(reset, "details").ValueKind.ShouldBe(JsonValueKind.Object);   // the slot it had

        var created = items[4];
        Prop(created, "iconId").GetInt32().ShouldBe(iconId);
        Prop(created, "iconName").GetString().ShouldBe("History");
        IsNullOrMissing(created, "companyId").ShouldBeTrue();
        Prop(created, "userId").GetInt32().ShouldBe(_fixture.TestUserId);
        Prop(created, "userName").GetString().ShouldNotBeNullOrWhiteSpace();
        Prop(created, "creationDate").GetInt64().ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeSeconds());   // dates travel as unix seconds in this API
    }

    [Fact]
    public async Task ACompanyMemberSeesOnlyTheirOwnCompanysEntries()
    {
        var iconId = await CreateIconAsync("Mine and theirs");
        var owner = await ClientAsync(owner: true);
        var member = await ClientAsync(owner: false);
        var companyId = await OwnCompanyAsync();
        await SetAsync(owner, "platform", "assets", null, "idle", iconId, "orange");
        await SetAsync(member, "company", "assets", "van", null, iconId, "red");
        var otherCompany = await CreateCompanyAsync();
        await Db(async db =>
        {
            db.Add(new MapIconChangeLog { CreationDate = DateTime.UtcNow, LatestUpdate = DateTime.UtcNow, CompanyId = otherCompany, ActionId = MapIconChangeAction.AssignmentSet });
            return await db.SaveChangesAsync();
        });

        var response = await member.GetAsync(Url);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await JsonOf(response);
        Prop(page, "total").GetInt32().ShouldBe(1);
        var only = Items(page).Single();
        Prop(only, "companyId").GetInt32().ShouldBe(companyId);
        Prop(only, "action").GetString().ShouldBe("Assignment set");
    }

    // ---- paging and filter -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task PagingTakesNewestFirstAndTheTotalIgnoresTheWindow()
    {
        var iconId = await CreateIconAsync("Pages");
        var member = await ClientAsync(owner: false);
        foreach (var (kind, color) in new[] { ("car", "blue"), ("bus", "red"), ("van", "orange"), ("truck", "black") })
        {
            await SetAsync(member, "company", "assets", kind, null, iconId, color);
        }

        var first = await JsonOf(await member.GetAsync(Url + "?take=3"));
        var second = await JsonOf(await member.GetAsync(Url + "?skip=3&take=3"));
        var beyond = await JsonOf(await member.GetAsync(Url + "?skip=10"));

        Prop(first, "total").GetInt32().ShouldBe(4);
        Items(first).Count.ShouldBe(3);
        Prop(second, "total").GetInt32().ShouldBe(4);
        Items(second).Count.ShouldBe(1);
        var all = Items(first).Concat(Items(second)).Select(i => Prop(i, "id").GetInt64()).ToList();
        all.Distinct().Count().ShouldBe(4);                                   // no entry twice, none missing
        all.ShouldBe(all.OrderByDescending(x => x).ToList());                 // newest first across the pages
        Prop(beyond, "total").GetInt32().ShouldBe(4);
        Items(beyond).Count.ShouldBe(0);
    }

    [Fact]
    public async Task BadPagingIs400NamingTheField()
    {
        var member = await ClientAsync(owner: false);

        async Task<JsonElement> Bad(string query)
        {
            var response = await member.GetAsync(Url + query);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, query);
            return await JsonOf(response);
        }
        static bool Names(JsonElement body, string field) =>
            Prop(body, "errors").EnumerateObject().Any(p => p.Name.Equals(field, StringComparison.OrdinalIgnoreCase));

        Names(await Bad("?skip=-1"), "skip").ShouldBeTrue();
        Names(await Bad("?take=0"), "take").ShouldBeTrue();
        Names(await Bad("?take=201"), "take").ShouldBeTrue();
        (await member.GetAsync(Url + "?take=200")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await member.GetAsync(Url + "?take=1&skip=0")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TheIconFilterKeepsOnlyThatIconsEntries()
    {
        var one = await CreateIconAsync("One");
        var two = await CreateIconAsync("Two");
        var owner = await ClientAsync(owner: true);
        await SetAsync(owner, "platform", "assets", null, "idle", one, "orange");
        await SetAsync(owner, "platform", "assets", null, "moving", two, "blue");

        var forOne = await JsonOf(await owner.GetAsync(Url + $"?iconId={one}"));
        var forNobody = await JsonOf(await owner.GetAsync(Url + "?iconId=999999"));

        Prop(forOne, "total").GetInt32().ShouldBe(2);   // its creation and its platform assignment
        Items(forOne).Select(i => Prop(i, "iconId").GetInt32()).Distinct().ShouldBe([one]);
        Prop(forNobody, "total").GetInt32().ShouldBe(0);
    }
}
