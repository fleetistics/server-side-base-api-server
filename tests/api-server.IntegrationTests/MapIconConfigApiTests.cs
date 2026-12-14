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
/// GET /api/company/map-icons/config and the <c>IconConfigVersion</c> of POST /api/company/map-context (companyMapIcons_spec.md sections 6.1
/// and 6.7) over HTTP against a real PostgreSQL. Icons and assignments are made through the real endpoints.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MapIconConfigApiTests : IAsyncLifetime
{
    private const string Url = "/api/company/map-icons/config";
    private const string Assignments = "/api/map-icons/assignments";

    private readonly ApiFixture _fixture;

    public MapIconConfigApiTests(ApiFixture fixture) => _fixture = fixture;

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

    private static async Task SetAsync(HttpClient client, string scope, string category, string? kind, string? state, int iconId, string color)
    {
        var response = await client.PutAsJsonAsync(Assignments, new { Scope = scope, Category = category, Kind = kind, State = state, IconId = iconId, ColorKey = color });
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private static HttpRequestMessage ConfigRequest(string? ifNoneMatch)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, Url);
        if (ifNoneMatch != null) request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);
        return request;
    }

    // ---- who may read ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task WithoutTokenIs401AndAnOutsiderOrSuspendedUserIs403()
    {
        (await _fixture.CreateClient().GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var other = await CreateCompanyAsync();
        var outsider = await ClientAsync(owner: false, companyClaim: other);
        var outsiderResponse = await outsider.GetAsync(Url);
        outsiderResponse.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        Prop(await JsonOf(outsiderResponse), "code").GetString().ShouldBe("NotAllowed");

        var suspended = await ClientAsync(owner: false);
        await Db(async db => await db.Set<User>().Where(u => u.Id == _fixture.TestUserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.StatusId, UserStatus.Suspended)));
        (await suspended.GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---- the content ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task WithNothingConfiguredTheVersionIsZeroAndThereAreCategoriesButNoRows()
    {
        var member = await ClientAsync(owner: false);

        var response = await member.GetAsync(Url);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var config = await JsonOf(response);
        Prop(config, "configVersion").GetString().ShouldBe("0.0");
        Prop(config, "rows").GetArrayLength().ShouldBe(0);
        var categories = Prop(config, "categories").EnumerateArray().ToList();
        categories.Select(c => Prop(c, "key").GetString()).ShouldBe(["assets", "asset_alert", "weather"]);
        Prop(categories[0], "iconSize").GetInt32().ShouldBeGreaterThan(0);
        Prop(categories[0], "anchorX").GetDouble().ShouldBe(0.5);
        response.Headers.ETag!.Tag.ShouldBe("\"0.0\"");
        response.Headers.CacheControl!.Private.ShouldBeTrue();
        response.Headers.CacheControl.NoCache.ShouldBeTrue();
    }

    [Fact]
    public async Task TheConfigHasTheCompanysRowsThenThePlatformsWithTheirFilesAndTheVersionPair()
    {
        var iconId = await CreateIconAsync("Rows");
        var owner = await ClientAsync(owner: true);
        var member = await ClientAsync(owner: false);
        await SetAsync(owner, "platform", "assets", null, "moving", iconId, "blue");
        await SetAsync(owner, "platform", "asset_alert", "low_battery", null, iconId, "orange");
        await SetAsync(member, "company", "assets", "truck", null, iconId, "red");

        var response = await member.GetAsync(Url);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var config = await JsonOf(response);
        Prop(config, "configVersion").GetString().ShouldBe("2.1");   // two platform changes, one company change
        response.Headers.ETag!.Tag.ShouldBe("\"2.1\"");
        var rows = Prop(config, "rows").EnumerateArray().ToList();
        rows.Select(r => Prop(r, "scope").GetString()).ShouldBe(["company", "platform", "platform"]);   // the company's first
        Prop(rows[0], "category").GetString().ShouldBe("assets");
        Prop(rows[0], "kind").GetString().ShouldBe("truck");
        IsNullOrMissing(rows[0], "state").ShouldBeTrue();
        Prop(rows[0], "colorKey").GetString().ShouldBe("red");
        Prop(rows[0], "iconId").GetInt32().ShouldBe(iconId);
        Prop(rows[0], "fileUrl").GetString()!.ShouldStartWith("http://media.test/map-icons/");
        Prop(rows[0], "fileUrl").GetString()!.ShouldEndWith(".svg");
        Prop(rows[0], "fileVersion").GetInt32().ShouldBe(1);
        IsNullOrMissing(rows[1], "kind").ShouldBeTrue();
        Prop(rows[1], "state").GetString().ShouldBe("moving");
        Prop(rows[2], "category").GetString().ShouldBe("asset_alert");
        Prop(rows[2], "kind").GetString().ShouldBe("low_battery");
    }

    [Fact]
    public async Task AnotherCompanysRowsAreNeverSentAndACompanyChangeDoesNotMoveAnotherCompanysVersion()
    {
        var iconId = await CreateIconAsync("Private");
        var other = await CreateCompanyAsync();
        await Db(async db =>
        {
            db.Add(new MapIconAssignment { CompanyId = other, CategoryId = MapIconCategory.Assets, KindId = MapIconKind.Car, StateId = null, IconId = iconId, ColorId = MapIconColor.Red });
            return await db.SaveChangesAsync();
        });
        var member = await ClientAsync(owner: false);
        await SetAsync(member, "company", "assets", "van", null, iconId, "blue");

        var config = await JsonOf(await member.GetAsync(Url));

        Prop(config, "rows").EnumerateArray().Select(r => Prop(r, "kind").GetString()).ShouldBe(["van"]);
        Prop(config, "configVersion").GetString().ShouldBe("0.1");
        (await Db(db => db.Set<MapIconConfigVersion>().CountAsync(v => v.CompanyId == other))).ShouldBe(0);   // the other company's version never moved
    }

    [Fact]
    public async Task APlatformChangeMovesEveryCompanysVersionAndAReplacedFileChangesTheUrlAndFileVersion()
    {
        var iconId = await CreateIconAsync("Repaint");
        var owner = await ClientAsync(owner: true);
        var member = await ClientAsync(owner: false);
        await SetAsync(owner, "platform", "assets", null, "idle", iconId, "orange");
        var before = await JsonOf(await member.GetAsync(Url));
        var beforeRow = Prop(before, "rows")[0];

        var form = new MultipartFormDataContent();
        var part = new ByteArrayContent(Svg("a different orange"));
        part.Headers.ContentType = new MediaTypeHeaderValue("image/svg+xml");
        form.Add(part, "File", "new.svg");
        (await owner.PutAsync($"/api/map-icons/{iconId}/files/orange", form)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var after = await JsonOf(await member.GetAsync(Url));
        var afterRow = Prop(after, "rows")[0];

        Prop(before, "configVersion").GetString().ShouldBe("1.0");
        Prop(after, "configVersion").GetString().ShouldBe("2.0");   // the replace bumped the platform version, which every company sees
        Prop(afterRow, "fileVersion").GetInt32().ShouldBe(2);
        Prop(afterRow, "fileUrl").GetString().ShouldNotBe(Prop(beforeRow, "fileUrl").GetString());
    }

    [Fact]
    public async Task AHiddenIconKeepsBeingSentAndARowWhoseFileIsGoneIsLeftOut()
    {
        var hiddenIcon = await CreateIconAsync("Hidden later");
        var brokenIcon = await CreateIconAsync("Broken");
        var owner = await ClientAsync(owner: true);
        var member = await ClientAsync(owner: false);
        await SetAsync(member, "company", "assets", "bus", null, hiddenIcon, "blue");
        await SetAsync(member, "company", "assets", "car", null, brokenIcon, "red");
        (await owner.PatchAsync($"/api/map-icons/{hiddenIcon}", JsonContent.Create(new { StatusId = MapIconStatus.Hidden }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await Db(async db => await db.Set<MapIconFile>().Where(f => f.IconId == brokenIcon && f.ColorId == MapIconColor.Red).ExecuteDeleteAsync());

        var config = await JsonOf(await member.GetAsync(Url));

        Prop(config, "rows").EnumerateArray().Select(r => Prop(r, "kind").GetString()).ShouldBe(["bus"]);
    }

    // ---- ETag ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task IfNoneMatchWithTheCurrentVersionGets304AndAnythingElseGetsTheConfig()
    {
        var iconId = await CreateIconAsync("Etag");
        var member = await ClientAsync(owner: false);
        await SetAsync(member, "company", "assets", "pickup", null, iconId, "blue");   // version 0.1

        var same = await member.SendAsync(ConfigRequest("\"0.1\""));
        var weak = await member.SendAsync(ConfigRequest("W/\"0.1\""));
        var stale = await member.SendAsync(ConfigRequest("\"0.0\""));
        var several = await member.SendAsync(ConfigRequest("\"0.0\", \"0.1\""));
        var none = await member.SendAsync(ConfigRequest(null));

        same.StatusCode.ShouldBe(HttpStatusCode.NotModified);
        (await same.Content.ReadAsStringAsync()).ShouldBeEmpty();
        same.Headers.ETag!.Tag.ShouldBe("\"0.1\"");
        weak.StatusCode.ShouldBe(HttpStatusCode.NotModified);
        stale.StatusCode.ShouldBe(HttpStatusCode.OK);
        Prop(await JsonOf(stale), "configVersion").GetString().ShouldBe("0.1");
        several.StatusCode.ShouldBe(HttpStatusCode.OK);   // only a single value is honoured
        none.StatusCode.ShouldBe(HttpStatusCode.OK);

        // after a change the old tag no longer matches
        await SetAsync(member, "company", "assets", "pickup", null, iconId, "red");
        (await member.SendAsync(ConfigRequest("\"0.1\""))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ---- the map context -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task TheMapContextCarriesTheIconConfigVersionAndAnIconChangeAloneIsAnAnswer()
    {
        var iconId = await CreateIconAsync("Context");
        var companyId = await CreateCompanyAsync();
        var member = await ClientAsync(owner: false, companyClaim: companyId);
        // after the logins: a login may reset the user's company
        await Db(async db => await db.Set<User>().Where(u => u.Id == _fixture.TestUserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.CompanyId, companyId)));
        const string ContextUrl = "/api/company/map-context";

        var first = await member.PostAsJsonAsync(ContextUrl, new { });
        first.StatusCode.ShouldBe(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        var firstBody = await JsonOf(first);
        Prop(firstBody, "iconConfigVersion").GetString().ShouldBe("0.0");
        var cursor = Prop(firstBody, "dbLastUpdate").GetInt64();
        var hash = Prop(firstBody, "memberSetHash").GetString();   // a client sends it back, or it is told the member list again

        // nothing else may have changed since the cursor, or the next answers would not be about the icons
        foreach (var table in new[] { "user", "gps_device", "gps_device_map_state", "user_location_privacy", "gps_device_location_privacy" })
        {
            await Db(async db => await db.Database.ExecuteSqlRawAsync(
                $"ALTER TABLE \"{table}\" DISABLE TRIGGER USER; UPDATE \"{table}\" SET \"LatestUpdate\" = now() - interval '1 hour'; ALTER TABLE \"{table}\" ENABLE TRIGGER USER;"));
        }

        var quiet = await member.PostAsJsonAsync(ContextUrl, new { DbLastUpdate = cursor, MemberSetHash = hash, IconConfigVersion = "0.0" });
        quiet.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await SetAsync(member, "company", "assets", "truck", null, iconId, "orange");   // company version 1

        var changed = await member.PostAsJsonAsync(ContextUrl, new { DbLastUpdate = cursor, MemberSetHash = hash, IconConfigVersion = "0.0" });
        var current = await member.PostAsJsonAsync(ContextUrl, new { DbLastUpdate = cursor, MemberSetHash = hash, IconConfigVersion = "0.1" });
        var omitted = await member.PostAsJsonAsync(ContextUrl, new { DbLastUpdate = cursor, MemberSetHash = hash });

        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var changedBody = await JsonOf(changed);
        Prop(changedBody, "iconConfigVersion").GetString().ShouldBe("0.1");
        IsNullOrMissing(changedBody, "users").ShouldBeTrue();      // nothing but the icon version changed
        IsNullOrMissing(changedBody, "devices").ShouldBeTrue();
        IsNullOrMissing(changedBody, "doReloadAll").ShouldBeTrue();
        current.StatusCode.ShouldBe(HttpStatusCode.NoContent);     // the client already holds it
        omitted.StatusCode.ShouldBe(HttpStatusCode.NoContent);     // a client that does not send the version is not forced into answers
    }
}
