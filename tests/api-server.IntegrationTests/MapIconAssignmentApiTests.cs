using System.IO.Compression;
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
/// The assignment endpoints (companyMapIcons_spec.md sections 5 and 6.5) over HTTP against a real PostgreSQL. The seeded test user is a member
/// of their own company; a token that names another company (which they are not a member of) stands for an outsider, and a host copy in which
/// <see cref="IMapIconPortalOwner"/> names them stands for the portal owner.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MapIconAssignmentApiTests : IAsyncLifetime
{
    private const string Url = "/api/map-icons/assignments";

    private readonly ApiFixture _fixture;

    public MapIconAssignmentApiTests(ApiFixture fixture) => _fixture = fixture;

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

    /// <summary>Creates a library icon with its four files through the library endpoint (as the portal owner) and returns its id.</summary>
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

    private static object Body(string scope, string category, string? kind, string? state, int iconId, string color) =>
        new { Scope = scope, Category = category, Kind = kind, State = state, IconId = iconId, ColorKey = color };

    private Task<long> VersionAsync(int? companyId) =>
        Db(db => db.Set<MapIconConfigVersion>().Where(v => v.CompanyId == companyId).Select(v => v.Version).SingleOrDefaultAsync());

    // ---- who may call --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task WithoutTokenEveryEndpointIs401()
    {
        var anonymous = _fixture.CreateClient();

        (await anonymous.GetAsync(Url + "?scope=company")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await anonymous.PutAsJsonAsync(Url, Body("company", "assets", null, null, 1, "blue"))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await anonymous.DeleteAsync(Url + "/1")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await anonymous.GetAsync("/api/map-icons/resolve?category=assets")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TheListChecksTheScopeAndWhoMayReadIt()
    {
        var member = await ClientAsync(owner: false);

        var company = await member.GetAsync(Url + "?scope=company");
        var platform = await member.GetAsync(Url + "?scope=platform");
        var unknown = await member.GetAsync(Url + "?scope=galaxy");

        company.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(company)).GetArrayLength().ShouldBe(0);
        platform.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        Prop(await JsonOf(platform), "code").GetString().ShouldBe("NotAllowed");
        unknown.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await (await ClientAsync(owner: true)).GetAsync(Url + "?scope=platform")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ATokenThatNamesACompanyTheUserIsNotAnActiveMemberOfGetsNothing()
    {
        var iconId = await CreateIconAsync("Guarded");
        var otherCompany = await CreateCompanyAsync();
        var outsider = await ClientAsync(owner: false, companyClaim: otherCompany);

        (await outsider.GetAsync(Url + "?scope=company")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await outsider.PutAsJsonAsync(Url, Body("company", "assets", "truck", "idle", iconId, "blue"))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await outsider.GetAsync("/api/map-icons/resolve?category=assets&kind=truck&state=idle")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Db(db => db.Set<MapIconAssignment>().CountAsync())).ShouldBe(0);

        // a user of the real company who is suspended after signing in is refused too, whatever the token says
        var suspended = await ClientAsync(owner: false, companyClaim: await OwnCompanyAsync());
        await Db(async db => await db.Set<User>().Where(u => u.Id == _fixture.TestUserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.StatusId, UserStatus.Suspended)));
        (await suspended.PutAsJsonAsync(Url, Body("company", "assets", "truck", "idle", iconId, "blue"))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---- set -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task AMemberSetsTheirOwnCompanysRowAndOnlyTheCompanyVersionMoves()
    {
        var iconId = await CreateIconAsync("Hauler");
        var companyId = await OwnCompanyAsync();
        var member = await ClientAsync(owner: false);

        var response = await member.PutAsJsonAsync(Url, Body("company", "assets", "truck", "idle", iconId, "orange"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var row = await JsonOf(response);
        Prop(row, "scope").GetString().ShouldBe("company");
        Prop(row, "categoryKey").GetString().ShouldBe("assets");
        Prop(row, "kindKey").GetString().ShouldBe("truck");
        Prop(row, "stateKey").GetString().ShouldBe("idle");
        Prop(row, "colorKey").GetString().ShouldBe("orange");
        Prop(row, "iconId").GetInt32().ShouldBe(iconId);
        Prop(row, "fileUrl").GetString()!.ShouldStartWith("http://media.test/map-icons/");

        var stored = await Db(db => db.Set<MapIconAssignment>().SingleAsync());
        stored.CompanyId.ShouldBe(companyId);   // always the caller's company, nothing in the body names one
        stored.UpdatedByUserId.ShouldBe(_fixture.TestUserId);
        (await VersionAsync(companyId)).ShouldBe(1);
        (await VersionAsync(null)).ShouldBe(0);
        var log = await Db(db => db.Set<MapIconChangeLog>().SingleAsync(l => l.ActionId == MapIconChangeAction.AssignmentSet));
        log.CompanyId.ShouldBe(companyId);
        log.AssignmentId.ShouldBe(stored.Id);

        var listed = await JsonOf(await member.GetAsync(Url + "?scope=company"));
        listed.GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task ChoosingWhatTheSlotAlreadyHasChangesNothingAndAnotherChoiceUpdatesTheSameRow()
    {
        var first = await CreateIconAsync("First");
        var second = await CreateIconAsync("Second");
        var companyId = await OwnCompanyAsync();
        var member = await ClientAsync(owner: false);
        var created = await JsonOf(await member.PutAsJsonAsync(Url, Body("company", "assets", "van", null, first, "blue")));
        var id = Prop(created, "id").GetInt32();

        var again = await member.PutAsJsonAsync(Url, Body("company", "assets", "van", null, first, "blue"));
        var versionAfterSame = await VersionAsync(companyId);
        var logsAfterSame = await Db(db => db.Set<MapIconChangeLog>().CountAsync(l => l.ActionId == MapIconChangeAction.AssignmentSet));
        var changed = await member.PutAsJsonAsync(Url, Body("company", "assets", "van", null, second, "red"));

        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        Prop(await JsonOf(again), "id").GetInt32().ShouldBe(id);
        versionAfterSame.ShouldBe(1);
        logsAfterSame.ShouldBe(1);
        Prop(await JsonOf(changed), "id").GetInt32().ShouldBe(id);
        var row = await Db(db => db.Set<MapIconAssignment>().SingleAsync());
        row.IconId.ShouldBe(second);
        row.ColorId.ShouldBe(MapIconColor.Red);
        (await VersionAsync(companyId)).ShouldBe(2);
        (await Db(db => db.Set<MapIconChangeLog>().CountAsync(l => l.ActionId == MapIconChangeAction.AssignmentSet))).ShouldBe(2);
    }

    [Fact]
    public async Task PlatformRowsAreForThePortalOwnerAndBumpThePlatformVersion()
    {
        var iconId = await CreateIconAsync("Default");
        var member = await ClientAsync(owner: false);
        var owner = await ClientAsync(owner: true);

        var refused = await member.PutAsJsonAsync(Url, Body("platform", "assets", null, "moving", iconId, "blue"));
        var allowed = await owner.PutAsJsonAsync(Url, Body("platform", "assets", null, "moving", iconId, "blue"));

        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK, await allowed.Content.ReadAsStringAsync());
        Prop(await JsonOf(allowed), "scope").GetString().ShouldBe("platform");
        var stored = await Db(db => db.Set<MapIconAssignment>().SingleAsync());
        stored.CompanyId.ShouldBeNull();
        (await VersionAsync(null)).ShouldBe(1);
        (await VersionAsync(await OwnCompanyAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task SetRefusesUnknownThingsMismatchedCategoriesHiddenIconsAndMissingColourFiles()
    {
        var iconId = await CreateIconAsync("Picky");
        var hiddenId = await CreateIconAsync("Hidden one");
        var owner = await ClientAsync(owner: true);
        (await owner.PatchAsync($"/api/map-icons/{hiddenId}", JsonContent.Create(new { StatusId = MapIconStatus.Hidden }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await Db(async db => await db.Set<MapIconFile>().Where(f => f.IconId == iconId && f.ColorId == MapIconColor.Black).ExecuteDeleteAsync());
        var member = await ClientAsync(owner: false);

        async Task<(HttpStatusCode Status, JsonElement Body)> Put(object body)
        {
            var response = await member.PutAsJsonAsync(Url, body);
            return (response.StatusCode, await JsonOf(response));
        }
        static bool Names(JsonElement body, string field) =>
            Prop(body, "errors").EnumerateObject().Any(p => p.Name.Equals(field, StringComparison.OrdinalIgnoreCase));

        var scope = await Put(Body("galaxy", "assets", null, null, iconId, "blue"));
        var category = await Put(Body("company", "nothing", null, null, iconId, "blue"));
        var notDrawn = await Put(Body("company", "road", null, null, iconId, "blue"));      // a library-only category takes no assignments
        var notDrawnEither = await Put(Body("company", "controls", null, null, iconId, "blue"));
        var kind = await Put(Body("company", "assets", "tank", null, iconId, "blue"));
        var kindOfAnotherCategory = await Put(Body("company", "assets", "low_battery", null, iconId, "blue"));
        var stateOfAnotherCategory = await Put(Body("company", "asset_alert", "low_battery", "idle", iconId, "blue"));
        var color = await Put(Body("company", "assets", null, null, iconId, "purple"));
        var noIcon = await Put(Body("company", "assets", null, null, 999999, "blue"));
        var hidden = await Put(Body("company", "assets", null, null, hiddenId, "blue"));
        var noFile = await Put(Body("company", "assets", null, null, iconId, "black"));
        var blankCategory = await member.PutAsJsonAsync(Url, new { Scope = "company", IconId = iconId, ColorKey = "blue" });

        scope.Status.ShouldBe(HttpStatusCode.BadRequest); Names(scope.Body, "scope").ShouldBeTrue();
        category.Status.ShouldBe(HttpStatusCode.BadRequest); Names(category.Body, "category").ShouldBeTrue();
        notDrawn.Status.ShouldBe(HttpStatusCode.BadRequest); Names(notDrawn.Body, "category").ShouldBeTrue();
        notDrawnEither.Status.ShouldBe(HttpStatusCode.BadRequest); Names(notDrawnEither.Body, "category").ShouldBeTrue();
        kind.Status.ShouldBe(HttpStatusCode.BadRequest); Names(kind.Body, "kind").ShouldBeTrue();
        kindOfAnotherCategory.Status.ShouldBe(HttpStatusCode.BadRequest); Names(kindOfAnotherCategory.Body, "kind").ShouldBeTrue();
        stateOfAnotherCategory.Status.ShouldBe(HttpStatusCode.BadRequest); Names(stateOfAnotherCategory.Body, "state").ShouldBeTrue();
        color.Status.ShouldBe(HttpStatusCode.BadRequest); Names(color.Body, "colorKey").ShouldBeTrue();
        noIcon.Status.ShouldBe(HttpStatusCode.BadRequest); Names(noIcon.Body, "iconId").ShouldBeTrue();
        hidden.Status.ShouldBe(HttpStatusCode.BadRequest); Names(hidden.Body, "iconId").ShouldBeTrue();
        noFile.Status.ShouldBe(HttpStatusCode.BadRequest); Names(noFile.Body, "colorKey").ShouldBeTrue();
        blankCategory.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Db(db => db.Set<MapIconAssignment>().CountAsync())).ShouldBe(0);
        (await VersionAsync(await OwnCompanyAsync())).ShouldBe(0);
    }

    // ---- delete --------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task AMemberResetsTheirOwnRowToTheDefaultAndTheCompanyVersionMoves()
    {
        var iconId = await CreateIconAsync("Temporary");
        var companyId = await OwnCompanyAsync();
        var member = await ClientAsync(owner: false);
        var id = Prop(await JsonOf(await member.PutAsJsonAsync(Url, Body("company", "assets", "bus", "parked", iconId, "red"))), "id").GetInt32();

        var response = await member.DeleteAsync($"{Url}/{id}");

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Db(db => db.Set<MapIconAssignment>().CountAsync())).ShouldBe(0);
        (await VersionAsync(companyId)).ShouldBe(2);   // set, then reset
        var log = await Db(db => db.Set<MapIconChangeLog>().SingleAsync(l => l.ActionId == MapIconChangeAction.AssignmentReset));
        log.CompanyId.ShouldBe(companyId);
        log.AssignmentId.ShouldBeNull();
        (await member.DeleteAsync($"{Url}/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ACompanyCannotTouchAPlatformRowOrAnotherCompanysRow()
    {
        var iconId = await CreateIconAsync("Shared");
        var otherCompany = await CreateCompanyAsync();
        var owner = await ClientAsync(owner: true);
        var platformId = Prop(await JsonOf(await owner.PutAsJsonAsync(Url, Body("platform", "assets", null, "idle", iconId, "orange"))), "id").GetInt32();
        var otherId = await Db(async db =>
        {
            var row = new MapIconAssignment { CompanyId = otherCompany, CategoryId = MapIconCategory.Assets, KindId = MapIconKind.Car, StateId = null, IconId = iconId, ColorId = MapIconColor.Blue };
            db.Add(row);
            await db.SaveChangesAsync();
            return row.Id;
        });
        var member = await ClientAsync(owner: false);

        var platform = await member.DeleteAsync($"{Url}/{platformId}");
        var foreign = await member.DeleteAsync($"{Url}/{otherId}");
        var missing = await member.DeleteAsync($"{Url}/999999");
        var ownerForeign = await owner.DeleteAsync($"{Url}/{otherId}");

        platform.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        foreign.StatusCode.ShouldBe(HttpStatusCode.NotFound);   // as if it did not exist
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        ownerForeign.StatusCode.ShouldBe(HttpStatusCode.NotFound);   // the owner works on the platform's rows, not on a company's
        (await Db(db => db.Set<MapIconAssignment>().CountAsync())).ShouldBe(2);
        (await owner.DeleteAsync($"{Url}/{platformId}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await VersionAsync(null)).ShouldBe(2);   // set, then reset
    }

    // ---- resolve -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task ResolveRunsTheChainForTheCallersCompany()
    {
        var iconId = await CreateIconAsync("Chain");
        var owner = await ClientAsync(owner: true);
        var member = await ClientAsync(owner: false);
        await owner.PutAsJsonAsync(Url, Body("platform", "assets", null, "idle", iconId, "orange"));     // platform, state only
        await member.PutAsJsonAsync(Url, Body("company", "assets", "truck", null, iconId, "blue"));       // company, kind only

        var truckIdle = await JsonOf(await member.GetAsync("/api/map-icons/resolve?category=assets&kind=truck&state=idle"));
        var vanIdle = await JsonOf(await member.GetAsync("/api/map-icons/resolve?category=assets&kind=van&state=idle"));
        var vanMoving = await JsonOf(await member.GetAsync("/api/map-icons/resolve?category=assets&kind=van&state=moving"));
        var unknownKind = await JsonOf(await member.GetAsync("/api/map-icons/resolve?category=assets&kind=zeppelin&state=idle"));
        var noKindNoState = await JsonOf(await member.GetAsync("/api/map-icons/resolve?category=assets"));

        Prop(truckIdle, "found").GetBoolean().ShouldBeTrue();
        Prop(truckIdle, "step").GetInt32().ShouldBe(2);   // the company's kind-only row beats the platform's
        Prop(Prop(truckIdle, "assignment"), "scope").GetString().ShouldBe("company");
        Prop(vanIdle, "step").GetInt32().ShouldBe(7);     // nothing of the company's, the platform's state row
        Prop(Prop(vanIdle, "assignment"), "scope").GetString().ShouldBe("platform");
        Prop(vanMoving, "found").GetBoolean().ShouldBeFalse();
        IsNullOrMissing(vanMoving, "assignment").ShouldBeTrue();
        Prop(unknownKind, "step").GetInt32().ShouldBe(7);   // a kind we do not know resolves like no kind
        Prop(noKindNoState, "found").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task ResolveRefusesAnUnknownCategoryAndLeavesOtherCompaniesRowsOut()
    {
        var iconId = await CreateIconAsync("Private");
        var otherCompany = await CreateCompanyAsync();
        await Db(async db =>
        {
            db.Add(new MapIconAssignment { CompanyId = otherCompany, CategoryId = MapIconCategory.Assets, KindId = MapIconKind.Truck, StateId = MapIconState.Idle, IconId = iconId, ColorId = MapIconColor.Red });
            return await db.SaveChangesAsync();
        });
        var member = await ClientAsync(owner: false);

        var unknown = await member.GetAsync("/api/map-icons/resolve?category=nothing");
        var foreignRow = await JsonOf(await member.GetAsync("/api/map-icons/resolve?category=assets&kind=truck&state=idle"));

        unknown.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        Prop(foreignRow, "found").GetBoolean().ShouldBeFalse();
    }
}
