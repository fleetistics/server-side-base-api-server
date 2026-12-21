using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using api_server.MapIcons;
using db_model.MapIcons;
using db_model.WeatherAlerts;
using mf.aiApi.mainDatabase.DatabaseContext;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>
/// POST /api/map-icons/defaults/seed (companyMapIcons_spec.md section 8): the platform default assignments, looked up by pack code after
/// the pack is imported. The library is filled by importing a small pack over HTTP that holds exactly the codes the defaults name.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MapIconDefaultsSeedTests : IAsyncLifetime
{
    private const string Url = "/api/map-icons/defaults/seed";

    private readonly ApiFixture _fixture;

    public MapIconDefaultsSeedTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed class OwnerIs(int userId) : IMapIconPortalOwner
    {
        public bool IsPortalOwner(int id) => id == userId;
    }

    private async Task<HttpClient> SignedInAsync(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth_cookie/portal_login", new { UserName = ApiFixture.TestUserName, Password = ApiFixture.TestPassword });
        login.EnsureSuccessStatusCode();
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        var token = body.EnumerateObject().First(p => p.Name.Equals("AccessToken", StringComparison.OrdinalIgnoreCase)).Value.GetString()!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private Task<HttpClient> OwnerAsync() => SignedInAsync(_fixture.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        s.Replace(ServiceDescriptor.Singleton<IMapIconPortalOwner>(new OwnerIs(_fixture.TestUserId))))));

    private Task<T> Db<T>(Func<MainDatabaseContext, Task<T>> query) => _fixture.QueryDbAsync(query);

    private static readonly string[] AllCodes = [.. MapIconDefaults.All.Select(s => s.IconCode).Distinct()];

    private static byte[] Svg(string text) => Encoding.UTF8.GetBytes(
        $"""<svg xmlns="http://www.w3.org/2000/svg" width="65" height="65" viewBox="0 0 65 65"><title>{text}</title><path d="M10 10h45v45h-45z" fill="#336699"/></svg>""");

    private static byte[] Pack(IEnumerable<string> codes)
    {
        var rows = new List<string> { "id,name,section,source,original_file,color,svg,png" };
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var code in codes)
            {
                foreach (var color in new[] { "blue", "orange", "red", "black" })
                {
                    var svg = $"SVG/Assets/{code}-{color}.svg";
                    var png = $"PNG/Assets/{code}-{color}.png";
                    using (var entry = zip.CreateEntry("Map Icons/" + svg).Open()) entry.Write(Svg(code + " " + color));
                    using (var entry = zip.CreateEntry("Map Icons/" + png).Open()) entry.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3]);
                    rows.Add($"{code},{code},Assets,upload,{code}.svg,{color},{svg},{png}");
                }
            }
            using var manifest = zip.CreateEntry("Map Icons/index.csv").Open();
            manifest.Write(Encoding.UTF8.GetBytes(string.Join("\n", rows) + "\n"));
        }
        return buffer.ToArray();
    }

    private static async Task ImportAsync(HttpClient client, IEnumerable<string> codes)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(Pack(codes)), "File", "pack.zip" }, { new StringContent("false"), "DryRun" } };
        var response = await client.PostAsync("/api/map-icons/import", form);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>();

    private static JsonElement Prop(JsonElement element, string name) =>
        element.EnumerateObject().First(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;

    private Task<long> PlatformVersionAsync() =>
        Db(db => db.Set<MapIconConfigVersion>().Where(v => v.CompanyId == null).Select(v => v.Version).SingleOrDefaultAsync());

    private Task<int> PlatformRowsAsync() => Db(db => db.Set<MapIconAssignment>().CountAsync(a => a.CompanyId == null));

    // ---- the list itself ----------------------------------------------------------------------------------------------------

    [Fact]
    public void TheListHasThe183ApprovedSlotsWithNoDuplicateSlot()
    {
        // 38 for the assets and their badges, 145 for the weather (companyMapWeatherIcons_plan.md section 2.5)
        MapIconDefaults.All.Count.ShouldBe(183);
        MapIconDefaults.All.Select(s => (s.CategoryId, s.KindId, s.StateId)).Distinct().Count().ShouldBe(183);
        MapIconDefaults.All.Count(s => s.CategoryId == MapIconCategory.Weather).ShouldBe(145);
        MapIconDefaults.All.Count(s => s.CategoryId != MapIconCategory.Weather).ShouldBe(38);
        AllCodes.Length.ShouldBe(70);   // 14 + the 56 weather drawings
        MapIconDefaults.All.Count(s => s.KindId == null && s.CategoryId == MapIconCategory.Assets).ShouldBe(4);
        MapIconDefaults.All.Count(s => s.CategoryId == MapIconCategory.AssetAlert).ShouldBe(2);
        // Motorcycle and Other have no icon of their own yet
        MapIconDefaults.All.Any(s => s.KindId is MapIconKind.Motorcycle or MapIconKind.Other).ShouldBeFalse();
    }

    // ---- who may call ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task WithoutTokenIs401AndANonOwnerIs403AndChangesNothing()
    {
        (await _fixture.CreateClient().PostAsync(Url, null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var client = await SignedInAsync(_fixture);
        var response = await client.PostAsync(Url, null);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        Prop(await JsonOf(response), "code").GetString().ShouldBe("NotAllowed");
        (await PlatformRowsAsync()).ShouldBe(0);
    }

    // ---- seeding ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task WithAnEmptyLibraryNothingIsCreatedAndTheMissingPackIsReportedOnce()
    {
        var client = await OwnerAsync();

        var response = await client.PostAsync(Url, null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await JsonOf(response);
        Prop(body, "created").GetArrayLength().ShouldBe(0);
        // not one line per icon: a single clear line that the pack is not imported
        var problems = Prop(body, "problems").EnumerateArray().Select(p => p.GetString()).ToList();
        problems.Count.ShouldBe(1);
        problems[0]!.ShouldContain("not imported");
        problems[0]!.ShouldContain("70");
        (await PlatformRowsAsync()).ShouldBe(0);
        (await PlatformVersionAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task DryRunSaysWhatWouldBeCreatedAndWritesNothingThenTheRealRunCreatesAll183()
    {
        var client = await OwnerAsync();
        await ImportAsync(client, AllCodes);
        var versionBefore = await PlatformVersionAsync();

        var dry = await JsonOf(await client.PostAsync(Url + "?dryRun=true", null));
        var rowsAfterDry = await PlatformRowsAsync();
        var versionAfterDry = await PlatformVersionAsync();
        var real = await JsonOf(await client.PostAsync(Url, null));

        Prop(dry, "dryRun").GetBoolean().ShouldBeTrue();
        Prop(dry, "created").GetArrayLength().ShouldBe(183);
        rowsAfterDry.ShouldBe(0);
        versionAfterDry.ShouldBe(versionBefore);

        Prop(real, "dryRun").GetBoolean().ShouldBeFalse();
        Prop(real, "created").GetArrayLength().ShouldBe(183);
        Prop(real, "existing").GetInt32().ShouldBe(0);
        Prop(real, "problems").GetArrayLength().ShouldBe(0);
        (await PlatformRowsAsync()).ShouldBe(183);
        (await PlatformVersionAsync()).ShouldBe(versionBefore + 1);   // one bump for the whole seed
        (await Db(db => db.Set<MapIconChangeLog>().CountAsync(l => l.ActionId == MapIconChangeAction.AssignmentSet))).ShouldBe(183);
    }

    [Fact]
    public async Task TheRowsPointAtTheApprovedIconsAndColours()
    {
        var client = await OwnerAsync();
        await ImportAsync(client, AllCodes);
        await client.PostAsync(Url, null);

        var rows = await Db(async db =>
        {
            var assignments = await db.Set<MapIconAssignment>().Where(a => a.CompanyId == null).ToListAsync();
            var icons = await db.Set<MapIcon>().ToDictionaryAsync(i => i.Id, i => i.Code);
            return assignments.Select(a => (a.CategoryId, a.KindId, a.StateId, Code: icons[a.IconId], a.ColorId, a.UpdatedByUserId)).ToList();
        });

        rows.ShouldContain((MapIconCategory.Assets, (short?)null, (short?)MapIconState.Moving, "up-asset-loc-mov", MapIconColor.Blue, (int?)_fixture.TestUserId));
        rows.ShouldContain((MapIconCategory.Assets, (short?)null, (short?)MapIconState.Offline, "up-not-reporting", MapIconColor.Black, (int?)_fixture.TestUserId));
        rows.ShouldContain((MapIconCategory.Assets, (short?)MapIconKind.Car, (short?)MapIconState.Idle, "cc-car", MapIconColor.Orange, (int?)_fixture.TestUserId));
        rows.ShouldContain((MapIconCategory.Assets, (short?)MapIconKind.Truck, (short?)MapIconState.Parked, "cc-box-truck", MapIconColor.Red, (int?)_fixture.TestUserId));
        rows.ShouldContain((MapIconCategory.AssetAlert, (short?)MapIconKind.LowBattery, (short?)null, "cc-low-battery", MapIconColor.Orange, (int?)_fixture.TestUserId));
        rows.ShouldContain((MapIconCategory.AssetAlert, (short?)MapIconKind.EngineFault, (short?)null, "cc-check-engine", MapIconColor.Red, (int?)_fixture.TestUserId));
        rows.Count(r => r.KindId == MapIconKind.Phone).ShouldBe(4);
        rows.Any(r => r.KindId is MapIconKind.Motorcycle or MapIconKind.Other).ShouldBeFalse();

        // the weather rows: the drawing and the colour of the level, for an exact pair, a level on its own and the category
        var tornado = MapIconWeatherCatalog.KindId(WeatherAlertEventKind.Tornado);
        var user = (int?)_fixture.TestUserId;
        rows.ShouldContain((MapIconCategory.Weather, (short?)tornado, (short?)MapIconWeatherCatalog.StateId(WeatherAlertLevel.Warning), "wx-tornado-warning", MapIconColor.Red, user));
        rows.ShouldContain((MapIconCategory.Weather, (short?)tornado, (short?)MapIconWeatherCatalog.StateId(WeatherAlertLevel.Watch), "wx-tornado-watch", MapIconColor.Orange, user));
        rows.ShouldContain((MapIconCategory.Weather, (short?)tornado, (short?)MapIconWeatherCatalog.StateId(WeatherAlertLevel.Advisory), "wx-tornado", MapIconColor.Blue, user));
        rows.ShouldContain((MapIconCategory.Weather, (short?)null, (short?)MapIconWeatherCatalog.StateId(WeatherAlertLevel.Other), "wx-weather", MapIconColor.Black, user));
        rows.ShouldContain((MapIconCategory.Weather, (short?)null, (short?)null, "wx-weather", MapIconColor.Black, user));
        rows.Count(r => r.CategoryId == MapIconCategory.Weather).ShouldBe(145);
    }

    [Fact]
    public async Task RunningItAgainChangesNothingAndDoesNotBumpTheVersion()
    {
        var client = await OwnerAsync();
        await ImportAsync(client, AllCodes);
        await client.PostAsync(Url, null);
        var version = await PlatformVersionAsync();
        var logRows = await Db(db => db.Set<MapIconChangeLog>().CountAsync());

        var again = await JsonOf(await client.PostAsync(Url, null));

        Prop(again, "created").GetArrayLength().ShouldBe(0);
        Prop(again, "existing").GetInt32().ShouldBe(183);
        (await PlatformRowsAsync()).ShouldBe(183);
        (await PlatformVersionAsync()).ShouldBe(version);
        (await Db(db => db.Set<MapIconChangeLog>().CountAsync())).ShouldBe(logRows);
    }

    [Fact]
    public async Task AnOwnersOwnChoiceIsNeverOverwrittenAndADeletedDefaultIsAddedBack()
    {
        var client = await OwnerAsync();
        await ImportAsync(client, [.. AllCodes, "up-other-icon"]);
        await client.PostAsync(Url, null);
        var otherId = await Db(db => db.Set<MapIcon>().Where(i => i.Code == "up-other-icon").Select(i => i.Id).SingleAsync());
        // the owner picked another icon for Car / Idle and removed the Bus / Moving default
        await Db(async db => await db.Set<MapIconAssignment>().Where(a => a.CompanyId == null && a.KindId == MapIconKind.Car && a.StateId == MapIconState.Idle)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.IconId, otherId).SetProperty(a => a.ColorId, MapIconColor.Black)));
        await Db(async db => await db.Set<MapIconAssignment>().Where(a => a.CompanyId == null && a.KindId == MapIconKind.Bus && a.StateId == MapIconState.Moving).ExecuteDeleteAsync());
        var version = await PlatformVersionAsync();

        var response = await JsonOf(await client.PostAsync(Url, null));

        Prop(response, "created").GetArrayLength().ShouldBe(1);
        Prop(response, "existing").GetInt32().ShouldBe(182);
        var car = await Db(db => db.Set<MapIconAssignment>().SingleAsync(a => a.CompanyId == null && a.KindId == MapIconKind.Car && a.StateId == MapIconState.Idle));
        car.IconId.ShouldBe(otherId);
        car.ColorId.ShouldBe(MapIconColor.Black);
        (await PlatformRowsAsync()).ShouldBe(183);
        (await PlatformVersionAsync()).ShouldBe(version + 1);
    }

    [Fact]
    public async Task ADefaultWhoseIconIsMissingFromTheLibraryIsReportedAndTheRestIsSeeded()
    {
        var client = await OwnerAsync();
        await ImportAsync(client, AllCodes.Where(c => c != "cc-bus"));

        var response = await JsonOf(await client.PostAsync(Url, null));

        Prop(response, "created").GetArrayLength().ShouldBe(179);   // the four Bus rows are left out
        var problems = Prop(response, "problems").EnumerateArray().Select(p => p.GetString()).ToList();
        problems.Count.ShouldBe(1);
        problems[0]!.ShouldContain("cc-bus");
        (await PlatformRowsAsync()).ShouldBe(179);

        // after the pack is complete a second run adds exactly the missing four
        await ImportAsync(client, AllCodes);
        var second = await JsonOf(await client.PostAsync(Url, null));
        Prop(second, "created").GetArrayLength().ShouldBe(4);
        Prop(second, "problems").GetArrayLength().ShouldBe(0);
        (await PlatformRowsAsync()).ShouldBe(183);
    }

    [Fact]
    public async Task AMissingWeatherDrawingLeavesOutOnlyItsOwnSlots_AndTheNextRunAddsThem()
    {
        var client = await OwnerAsync();
        await ImportAsync(client, AllCodes.Where(c => c != "wx-tornado-warning"));

        var response = await JsonOf(await client.PostAsync(Url, null));

        // Tornado at Emergency and at Warning use that drawing; nothing else does
        Prop(response, "created").GetArrayLength().ShouldBe(181);
        var problems = Prop(response, "problems").EnumerateArray().Select(p => p.GetString()).ToList();
        problems.Count.ShouldBe(1);
        problems[0]!.ShouldContain("wx-tornado-warning");
        (await PlatformRowsAsync()).ShouldBe(181);

        await ImportAsync(client, AllCodes);
        var second = await JsonOf(await client.PostAsync(Url, null));
        Prop(second, "created").GetArrayLength().ShouldBe(2);
        (await PlatformRowsAsync()).ShouldBe(183);
    }
}
