using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using api_server.MapIcons;
using db_model.MapIcons;
using mf.aiApi.mainDatabase.DatabaseContext;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>
/// The icon library endpoints (companyMapIcons_spec.md sections 6.3 and 6.4) over HTTP against a real PostgreSQL and the fixture's media folder.
/// The default test user is not a portal owner, so they get the 403s; for the owner flows a copy of the host is built in which
/// <see cref="IMapIconPortalOwner"/> names them as the owner.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MapIconLibraryApiTests : IAsyncLifetime
{
    private readonly ApiFixture _fixture;

    public MapIconLibraryApiTests(ApiFixture fixture) => _fixture = fixture;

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
        // The login answer's shape changed since ApiFixture.LoginResponse was written, so the token is read by its name.
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        var token = body.EnumerateObject().First(p => p.Name.Equals("AccessToken", StringComparison.OrdinalIgnoreCase)).Value.GetString()!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private Task<HttpClient> NotOwnerAsync() => SignedInAsync(_fixture);

    private Task<HttpClient> OwnerAsync() => SignedInAsync(_fixture.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        s.Replace(ServiceDescriptor.Singleton<IMapIconPortalOwner>(new OwnerIs(_fixture.TestUserId))))));

    private static byte[] Svg(string text, string extra = "") => Encoding.UTF8.GetBytes(
        $"""<svg xmlns="http://www.w3.org/2000/svg" width="65" height="65" viewBox="0 0 65 65"><title>{text}</title><path d="M10 10h45v45h-45z" fill="#336699"/>{extra}</svg>""");

    private static ByteArrayContent SvgPart(byte[] bytes)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/svg+xml");
        return content;
    }

    private static MultipartFormDataContent CreateForm(string name, short categoryId = MapIconCategory.Assets, string? tags = null, string seed = "x", Func<string, byte[], byte[]?>? files = null)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(name), "Name" },
            { new StringContent(categoryId.ToString()), "CategoryId" },
        };
        if (tags != null) form.Add(new StringContent(tags), "Tags");
        foreach (var color in new[] { "Blue", "Orange", "Red", "Black" })
        {
            var field = "File" + color;
            var bytes = Svg(seed + " " + color.ToLowerInvariant());
            if (files != null) bytes = files(field, bytes)!;   // null leaves the field out
            if (bytes != null) form.Add(SvgPart(bytes), field, color.ToLowerInvariant() + ".svg");
        }
        return form;
    }

    private static MultipartFormDataContent FileForm(byte[] svg, string fileName = "new.svg") => new() { { SvgPart(svg), "File", fileName } };

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>();

    private Task<T> Db<T>(Func<MainDatabaseContext, Task<T>> query) => _fixture.QueryDbAsync(query);

    private string StoredPath(string url) => Path.Combine(_fixture.MediaUploadFolder, url.Replace("http://media.test/", "").Replace('/', Path.DirectorySeparatorChar));

    private static async Task<JsonElement> CreateIconAsync(HttpClient client, string name, short categoryId = MapIconCategory.Assets, string seed = "x")
    {
        var response = await client.PostAsync("/api/map-icons", CreateForm(name, categoryId, seed: seed));
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return await JsonOf(response);
    }

    // ---- who may call --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task WithoutToken_Returns401()
    {
        (await _fixture.CreateClient().GetAsync("/api/map-icons/catalog")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await _fixture.CreateClient().GetAsync("/api/map-icons")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TheCatalogIsOpenToAnySignedInUser()
    {
        var client = await NotOwnerAsync();

        var response = await client.GetAsync("/api/map-icons/catalog");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var catalog = await JsonOf(response);
        catalog.HasProp("sections", out _).ShouldBeFalse();   // the library is grouped by category now
        catalog.Prop("colors").EnumerateArray().Select(c => c.Prop("key").GetString()).ShouldBe(["blue", "orange", "red", "black"]);
        catalog.Prop("colors")[0].Prop("hex").GetString().ShouldBe("#1565c0");
        // Five categories in the order the screens show them; the two library-only ones have no size and no anchor.
        var categories = catalog.Prop("categories").EnumerateArray().OrderBy(c => c.Prop("sortOrder").GetInt32()).ToList();
        categories.Select(c => c.Prop("key").GetString()).ShouldBe(["weather", "assets", "asset_alert", "road", "controls"]);
        categories.Select(c => c.Prop("name").GetString()).ShouldBe(["Weather", "Assets", "Alerts", "Road, HOS & other", "Map controls & app"]);
        // A null is not sent at all, so "no size" is a missing property.
        static bool Has(JsonElement category, string name) => category.HasProp(name, out var value) && value.ValueKind != JsonValueKind.Null;
        categories.Select(c => Has(c, "iconSize")).ShouldBe([true, true, true, false, false]);
        categories.Select(c => Has(c, "anchorX") && Has(c, "anchorY")).ShouldBe([true, true, true, false, false]);
        catalog.Prop("kinds").GetArrayLength().ShouldBe(35);   // 10 assets, 2 asset alerts, 23 weather
        catalog.Prop("states").GetArrayLength().ShouldBe(10);   // 4 assets, 6 weather
    }

    [Fact]
    public async Task ANonOwnerIsRefusedEverywhereElse()
    {
        var client = await NotOwnerAsync();
        var codes = new List<(HttpStatusCode Status, string? Code)>();
        async Task Check(HttpResponseMessage response)
        {
            var body = await JsonOf(response);
            codes.Add((response.StatusCode, body.HasProp("code", out var c) ? c.GetString() : null));
        }

        await Check(await client.GetAsync("/api/map-icons"));
        await Check(await client.GetAsync("/api/map-icons/1"));
        await Check(await client.PostAsync("/api/map-icons", CreateForm("Truck")));
        await Check(await client.PatchAsync("/api/map-icons/1", JsonContent.Create(new { Name = "x" })));
        await Check(await client.PutAsync("/api/map-icons/1/files/blue", FileForm(Svg("a"))));
        await Check(await client.GetAsync("/api/map-icons/1/files/blue/download"));
        await Check(await client.PostAsync("/api/map-icons/1/files/reset", null));
        await Check(await client.PostAsync("/api/map-icons/import", new MultipartFormDataContent { { SvgPart([1, 2, 3]), "File", "pack.zip" } }));

        codes.Count.ShouldBe(8);
        codes.ShouldAllBe(c => c.Status == HttpStatusCode.Forbidden && c.Code == "NotAllowed");
        (await Db(db => db.Set<MapIcon>().CountAsync())).ShouldBe(0);
    }

    // ---- create --------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task CreateStoresFourCleanedFilesAndAnswers201WithTheIcon()
    {
        var client = await OwnerAsync();

        var response = await client.PostAsync("/api/map-icons", CreateForm("Armored Truck", MapIconCategory.Assets, "  armor   truck ", seed: "a"));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var icon = await JsonOf(response);
        response.Headers.Location!.ToString().ShouldBe($"/api/map-icons/{icon.Prop("id").GetInt32()}");
        icon.Prop("code").GetString().ShouldBe("up-armored-truck");
        icon.Prop("name").GetString().ShouldBe("Armored Truck");
        icon.Prop("tags").GetString().ShouldBe("armor truck");
        icon.Prop("statusId").GetInt32().ShouldBe(MapIconStatus.Active);
        var files = icon.Prop("files").EnumerateArray().ToList();
        files.Select(f => f.Prop("colorKey").GetString()).ShouldBe(["blue", "orange", "red", "black"]);
        files.ShouldAllBe(f => f.Prop("fileUrl").GetString()!.StartsWith("http://media.test/map-icons/") && f.Prop("fileVersion").GetInt32() == 1);
        files.ShouldAllBe(f => f.IsNullOrMissing("previewUrl"));
        foreach (var file in files)
        {
            File.Exists(StoredPath(file.Prop("fileUrl").GetString()!)).ShouldBeTrue();
        }
        files[0].Prop("originalFileName").GetString().ShouldBe("blue.svg");

        (await Db(db => db.Set<MapIconChangeLog>().Where(l => l.ActionId == MapIconChangeAction.IconCreated).CountAsync())).ShouldBe(1);
        (await Db(db => db.Set<MapIconConfigVersion>().CountAsync())).ShouldBe(0);   // an unassigned icon changes nothing anyone draws
    }

    [Fact]
    public async Task CreateSanitizesAScriptOutOfTheStoredFile()
    {
        var client = await OwnerAsync();
        var response = await client.PostAsync("/api/map-icons", CreateForm("Sneaky", files: (field, bytes) =>
            field == "FileRed" ? Svg("red", "<script>alert(1)</script>") : bytes));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var icon = await JsonOf(response);
        var red = icon.Prop("files").EnumerateArray().First(f => f.Prop("colorKey").GetString() == "red");
        var stored = await File.ReadAllTextAsync(StoredPath(red.Prop("fileUrl").GetString()!));
        stored.ShouldNotContain("alert(1)");
        stored.ShouldNotContain("<script");
    }

    [Fact]
    public async Task CreateRefusesAFileThatIsNotAnSvgNamingTheField()
    {
        var client = await OwnerAsync();
        var response = await client.PostAsync("/api/map-icons", CreateForm("Bad", files: (field, bytes) =>
            field == "FileOrange" ? Encoding.UTF8.GetBytes("<html><body>hi</body></html>") : bytes));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await JsonOf(response);
        body.Prop("code").GetString().ShouldBe("Invalid");
        body.Prop("errors").HasProp("FileOrange", out _).ShouldBeTrue();
        (await Db(db => db.Set<MapIcon>().CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task CreateRefusesAMissingFileAnUnknownCategoryAndABlankName()
    {
        var client = await OwnerAsync();

        var missing = await client.PostAsync("/api/map-icons", CreateForm("NoBlack", files: (field, bytes) => field == "FileBlack" ? null : bytes));
        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var category = await client.PostAsync("/api/map-icons", CreateForm("Nowhere", categoryId: 99));
        category.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await JsonOf(category)).Prop("errors").HasProp("CategoryId", out _).ShouldBeTrue();

        var blank = await client.PostAsync("/api/map-icons", CreateForm("   "));
        blank.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await Db(db => db.Set<MapIcon>().CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task CreateRefusesAnOverlongName()
    {
        var client = await OwnerAsync();

        var response = await client.PostAsync("/api/map-icons", CreateForm(new string('n', MapIconLimits.NameMaxLength + 1)));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Db(db => db.Set<MapIcon>().CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task TheSameNameInTheSameCategoryIsRefusedInAnyLetterCaseButAnotherCategoryIsFine()
    {
        var client = await OwnerAsync();
        await CreateIconAsync(client, "Tow Truck");

        var again = await client.PostAsync("/api/map-icons", CreateForm("tow TRUCK"));
        var elsewhere = await client.PostAsync("/api/map-icons", CreateForm("Tow Truck", MapIconCategory.AssetAlert));

        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var body = await JsonOf(again);
        body.Prop("code").GetString().ShouldBe("NameTaken");
        body.Prop("errors").HasProp("Name", out _).ShouldBeTrue();
        elsewhere.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await JsonOf(elsewhere)).Prop("code").GetString().ShouldBe("up-tow-truck-2");   // the code clashed, the name did not
    }

    // ---- read ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task ListAndGetReturnTheIconsAndNotFoundForAnUnknownId()
    {
        var client = await OwnerAsync();
        var a = await CreateIconAsync(client, "Alpha", seed: "a");
        await CreateIconAsync(client, "Beta", seed: "b");

        var list = await JsonOf(await client.GetAsync("/api/map-icons"));
        var one = await client.GetAsync($"/api/map-icons/{a.Prop("id").GetInt32()}");
        var missing = await client.GetAsync("/api/map-icons/999999");

        list.Prop("icons").EnumerateArray().Select(i => i.Prop("name").GetString()).ShouldBe(["Alpha", "Beta"]);
        list.Prop("editedCount").GetInt32().ShouldBe(0);
        one.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(one)).Prop("files").GetArrayLength().ShouldBe(4);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await JsonOf(missing)).Prop("code").GetString().ShouldBe("MapIconNotFound");
    }

    [Fact]
    public async Task TheListIsInTheOrderOfTheCategoriesNotTheirIds_ThenByName()
    {
        var client = await OwnerAsync();
        // Ids are Assets 1, Alerts 2, Weather 3, Road 4; the screens show Weather, Assets, Alerts, Road.
        await CreateIconAsync(client, "R", MapIconCategory.Road, seed: "r");
        await CreateIconAsync(client, "A2", MapIconCategory.AssetAlert, seed: "a2");
        await CreateIconAsync(client, "B", MapIconCategory.Assets, seed: "b");
        await CreateIconAsync(client, "W", MapIconCategory.Weather, seed: "w");
        await CreateIconAsync(client, "a", MapIconCategory.Assets, seed: "a");

        var list = await JsonOf(await client.GetAsync("/api/map-icons"));

        list.Prop("icons").EnumerateArray().Select(i => i.Prop("name").GetString()).ShouldBe(["W", "a", "B", "A2", "R"]);
    }

    // ---- patch ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task PatchChangesOnlyTheFieldsSentAndWritesOneLogRowPerChange()
    {
        var client = await OwnerAsync();
        var icon = await CreateIconAsync(client, "Old Name");
        var id = icon.Prop("id").GetInt32();

        var response = await client.PatchAsync($"/api/map-icons/{id}", JsonContent.Create(new { Name = "  New Name ", Tags = "one  two" }));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await JsonOf(response);
        body.Prop("name").GetString().ShouldBe("New Name");
        body.Prop("tags").GetString().ShouldBe("one two");
        body.Prop("categoryId").GetInt32().ShouldBe(MapIconCategory.Assets);   // not sent, not changed
        body.Prop("editedDate").ValueKind.ShouldNotBe(JsonValueKind.Null);
        var actions = await Db(db => db.Set<MapIconChangeLog>().Where(l => l.IconId == id && l.ActionId != MapIconChangeAction.IconCreated).Select(l => l.ActionId).OrderBy(a => a).ToListAsync());
        actions.ShouldBe([MapIconChangeAction.Renamed, MapIconChangeAction.Retagged]);
        (await Db(db => db.Set<MapIconConfigVersion>().CountAsync())).ShouldBe(0);   // a rename changes nothing anyone draws
    }

    [Fact]
    public async Task PatchThatChangesNothingWritesNothing()
    {
        var client = await OwnerAsync();
        var icon = await CreateIconAsync(client, "Same");
        var id = icon.Prop("id").GetInt32();

        var response = await client.PatchAsync($"/api/map-icons/{id}", JsonContent.Create(new { Name = "Same" }));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(response)).IsNullOrMissing("editedDate").ShouldBeTrue();
        (await Db(db => db.Set<MapIconChangeLog>().CountAsync(l => l.IconId == id))).ShouldBe(1);   // the creation only
    }

    [Fact]
    public async Task PatchHidesAndShowsAnIconAndTheListFollows()
    {
        var client = await OwnerAsync();
        var icon = await CreateIconAsync(client, "Shy");
        var id = icon.Prop("id").GetInt32();

        (await client.PatchAsync($"/api/map-icons/{id}", JsonContent.Create(new { StatusId = MapIconStatus.Hidden }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        var shown = await JsonOf(await client.GetAsync("/api/map-icons"));
        var all = await JsonOf(await client.GetAsync("/api/map-icons?includeHidden=true"));
        (await client.PatchAsync($"/api/map-icons/{id}", JsonContent.Create(new { StatusId = MapIconStatus.Active }))).StatusCode.ShouldBe(HttpStatusCode.OK);

        shown.Prop("icons").GetArrayLength().ShouldBe(0);
        all.Prop("icons").GetArrayLength().ShouldBe(1);
        all.Prop("editedCount").GetInt32().ShouldBe(1);
        var actions = await Db(db => db.Set<MapIconChangeLog>().Where(l => l.IconId == id).Select(l => l.ActionId).ToListAsync());
        actions.ShouldContain(MapIconChangeAction.Hidden);
        actions.ShouldContain(MapIconChangeAction.Unhidden);
    }

    [Fact]
    public async Task PatchThatMakesANameCollideInTheTargetCategoryIs409AndChangesNothing()
    {
        var client = await OwnerAsync();
        await CreateIconAsync(client, "Taken", MapIconCategory.AssetAlert, seed: "t");
        var other = await CreateIconAsync(client, "Taken", MapIconCategory.Assets, seed: "u");
        var id = other.Prop("id").GetInt32();

        var moved = await client.PatchAsync($"/api/map-icons/{id}", JsonContent.Create(new { CategoryId = MapIconCategory.AssetAlert }));
        var renamed = await client.PatchAsync($"/api/map-icons/{id}", JsonContent.Create(new { Name = "taken", CategoryId = MapIconCategory.AssetAlert }));

        moved.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        renamed.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Db(db => db.Set<MapIcon>().Where(i => i.Id == id).Select(i => i.CategoryId).SingleAsync())).ShouldBe(MapIconCategory.Assets);
    }

    [Fact]
    public async Task PatchRefusesEmptyBlankUnknownAndMissing()
    {
        var client = await OwnerAsync();
        var icon = await CreateIconAsync(client, "Target");
        var id = icon.Prop("id").GetInt32();

        (await client.PatchAsync($"/api/map-icons/{id}", JsonContent.Create(new { }))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PatchAsync($"/api/map-icons/{id}", JsonContent.Create(new { Name = "  " }))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PatchAsync($"/api/map-icons/{id}", JsonContent.Create(new { CategoryId = 99 }))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PatchAsync($"/api/map-icons/{id}", JsonContent.Create(new { StatusId = 7 }))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PatchAsync("/api/map-icons/999999", JsonContent.Create(new { Name = "x" }))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ---- replace a file -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task ReplacingAFileRaisesTheVersionClearsThePreviewAndBumpsThePlatformConfigVersion()
    {
        var client = await OwnerAsync();
        var icon = await CreateIconAsync(client, "Repaint");
        var id = icon.Prop("id").GetInt32();
        await Db(async db => await db.Set<MapIconFile>().Where(f => f.IconId == id).ExecuteUpdateAsync(s => s.SetProperty(f => f.PreviewKey, new string('a', 64) + ".png")));
        var before = icon.Prop("files").EnumerateArray().First(f => f.Prop("colorKey").GetString() == "red").Prop("fileUrl").GetString();

        var response = await client.PutAsync($"/api/map-icons/{id}/files/red", FileForm(Svg("a brand new red"), "fresh.svg"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var red = (await JsonOf(response)).Prop("files").EnumerateArray().First(f => f.Prop("colorKey").GetString() == "red");
        red.Prop("fileVersion").GetInt32().ShouldBe(2);
        red.IsNullOrMissing("previewUrl").ShouldBeTrue();
        red.Prop("originalFileName").GetString().ShouldBe("fresh.svg");
        var after = red.Prop("fileUrl").GetString();
        after.ShouldNotBe(before);
        File.Exists(StoredPath(after!)).ShouldBeTrue();
        File.Exists(StoredPath(before!)).ShouldBeTrue();   // the old file stays until the cleanup job

        var versions = await Db(db => db.Set<MapIconConfigVersion>().ToListAsync());
        versions.Count.ShouldBe(1);
        versions[0].CompanyId.ShouldBeNull();
        versions[0].Version.ShouldBe(1);
        (await Db(db => db.Set<MapIconChangeLog>().CountAsync(l => l.ActionId == MapIconChangeAction.FileReplaced && l.ColorId == MapIconColor.Red))).ShouldBe(1);
        // the other three colours keep their preview
        (await Db(db => db.Set<MapIconFile>().CountAsync(f => f.IconId == id && f.PreviewKey != null))).ShouldBe(3);
    }

    [Fact]
    public async Task ReplacingWithTheSameDrawingChangesNothing()
    {
        var client = await OwnerAsync();
        var icon = await CreateIconAsync(client, "Twice", seed: "same");
        var id = icon.Prop("id").GetInt32();

        var response = await client.PutAsync($"/api/map-icons/{id}/files/blue", FileForm(Svg("same blue")));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(response)).Prop("files")[0].Prop("fileVersion").GetInt32().ShouldBe(1);
        (await Db(db => db.Set<MapIconConfigVersion>().CountAsync())).ShouldBe(0);
        (await Db(db => db.Set<MapIconChangeLog>().CountAsync(l => l.ActionId == MapIconChangeAction.FileReplaced))).ShouldBe(0);
    }

    [Fact]
    public async Task ReplacingRefusesAnUnknownColourAnUnknownIconAndABadFile()
    {
        var client = await OwnerAsync();
        var icon = await CreateIconAsync(client, "Strict");
        var id = icon.Prop("id").GetInt32();

        var color = await client.PutAsync($"/api/map-icons/{id}/files/purple", FileForm(Svg("p")));
        var unknown = await client.PutAsync("/api/map-icons/999999/files/blue", FileForm(Svg("p")));
        var bad = await client.PutAsync($"/api/map-icons/{id}/files/blue", FileForm(Encoding.UTF8.GetBytes("not xml at all")));

        color.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await JsonOf(color)).Prop("code").GetString().ShouldBe("MapIconColorNotFound");
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        bad.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await JsonOf(bad)).Prop("errors").HasProp("File", out _).ShouldBeTrue();
        (await Db(db => db.Set<MapIconFile>().Where(f => f.IconId == id).AllAsync(f => f.Version == 1))).ShouldBeTrue();
    }

    // ---- reset to library ----------------------------------------------------------------------------------------------------

    private static JsonElement ColorOf(JsonElement icon, string color) => icon.Prop("files").EnumerateArray().First(f => f.Prop("colorKey").GetString() == color);

    [Fact]
    public async Task ANewIconRecordsItsFilesAsTheLibraryOnesAndNothingIsReplacedYet()
    {
        var client = await OwnerAsync();
        var icon = await CreateIconAsync(client, "Original");
        var id = icon.Prop("id").GetInt32();

        icon.Prop("files").EnumerateArray().ShouldAllBe(f => !f.Prop("replacedFromLibrary").GetBoolean());
        var rows = await Db(db => db.Set<MapIconFile>().Where(f => f.IconId == id).ToListAsync());
        rows.Count.ShouldBe(4);
        rows.ShouldAllBe(f => f.LibraryFileKey == f.FileKey && f.LibraryOriginalFileName == f.OriginalFileName && f.LibraryFileKey != null);
    }

    [Fact]
    public async Task ResetPutsAReplacedColourBackToTheLibraryFileAndClearsTheEditedMark()
    {
        var client = await OwnerAsync();
        var icon = await CreateIconAsync(client, "Undo");
        var id = icon.Prop("id").GetInt32();
        var originalUrl = ColorOf(icon, "red").Prop("fileUrl").GetString();
        var replaced = await JsonOf(await client.PutAsync($"/api/map-icons/{id}/files/red", FileForm(Svg("a different red"), "fresh.svg")));
        ColorOf(replaced, "red").Prop("replacedFromLibrary").GetBoolean().ShouldBeTrue();
        ColorOf(replaced, "blue").Prop("replacedFromLibrary").GetBoolean().ShouldBeFalse();
        (await Db(db => db.Set<MapIcon>().Where(i => i.Id == id).Select(i => i.EditedDate).SingleAsync())).ShouldNotBeNull();
        var replacedUrl = ColorOf(replaced, "red").Prop("fileUrl").GetString();

        var response = await client.PostAsync($"/api/map-icons/{id}/files/reset", null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var red = ColorOf(await JsonOf(response), "red");
        red.Prop("fileUrl").GetString().ShouldBe(originalUrl);
        red.Prop("replacedFromLibrary").GetBoolean().ShouldBeFalse();
        red.Prop("fileVersion").GetInt32().ShouldBe(3);   // created 1, replaced 2, reset 3
        red.Prop("originalFileName").GetString().ShouldBe("red.svg");   // the creation's name, not "fresh.svg"
        (await Db(db => db.Set<MapIcon>().Where(i => i.Id == id).Select(i => i.EditedDate).SingleAsync())).ShouldBeNull();
        File.Exists(StoredPath(replacedUrl!)).ShouldBeTrue();   // the replaced file stays until the cleanup job
        var log = await Db(db => db.Set<MapIconChangeLog>().Where(l => l.IconId == id && l.ActionId == MapIconChangeAction.FilesReset).ToListAsync());
        log.Count.ShouldBe(1);
        log[0].ColorId.ShouldBe(MapIconColor.Red);
        (await Db(db => db.Set<MapIconConfigVersion>().SingleAsync())).Version.ShouldBe(2);   // the replace and the reset each bumped it
    }

    [Fact]
    public async Task ResetChangesOnlyTheReplacedColoursAndAnUntouchedIconIsLeftAlone()
    {
        var client = await OwnerAsync();
        var untouched = await CreateIconAsync(client, "Untouched");
        var two = await CreateIconAsync(client, "Two");
        var untouchedId = untouched.Prop("id").GetInt32();
        var twoId = two.Prop("id").GetInt32();
        await client.PutAsync($"/api/map-icons/{twoId}/files/red", FileForm(Svg("r2")));
        await client.PutAsync($"/api/map-icons/{twoId}/files/blue", FileForm(Svg("b2")));
        var versionsBefore = (await Db(db => db.Set<MapIconConfigVersion>().SingleAsync())).Version;

        var nothing = await client.PostAsync($"/api/map-icons/{untouchedId}/files/reset", null);
        var versionsAfterNothing = (await Db(db => db.Set<MapIconConfigVersion>().SingleAsync())).Version;
        var some = await JsonOf(await client.PostAsync($"/api/map-icons/{twoId}/files/reset", null));

        nothing.StatusCode.ShouldBe(HttpStatusCode.OK);
        versionsAfterNothing.ShouldBe(versionsBefore);   // nothing to reset: no bump, no log
        (await Db(db => db.Set<MapIconChangeLog>().CountAsync(l => l.IconId == untouchedId && l.ActionId == MapIconChangeAction.FilesReset))).ShouldBe(0);
        ColorOf(some, "red").Prop("fileVersion").GetInt32().ShouldBe(3);
        ColorOf(some, "blue").Prop("fileVersion").GetInt32().ShouldBe(3);
        ColorOf(some, "orange").Prop("fileVersion").GetInt32().ShouldBe(1);   // never replaced: not touched
        ColorOf(some, "black").Prop("fileVersion").GetInt32().ShouldBe(1);
        (await Db(db => db.Set<MapIconChangeLog>().CountAsync(l => l.IconId == twoId && l.ActionId == MapIconChangeAction.FilesReset))).ShouldBe(2);
        (await Db(db => db.Set<MapIconConfigVersion>().SingleAsync())).Version.ShouldBe(versionsBefore + 1);   // one bump for the whole reset
    }

    [Fact]
    public async Task AColourWithoutARecordedOriginalCannotBeResetAndIsLeftAsItIs()
    {
        var client = await OwnerAsync();
        var icon = await CreateIconAsync(client, "Legacy");
        var id = icon.Prop("id").GetInt32();
        await client.PutAsync($"/api/map-icons/{id}/files/red", FileForm(Svg("r legacy")));
        await Db(async db => await db.Set<MapIconFile>().Where(f => f.IconId == id && f.ColorId == MapIconColor.Red).ExecuteUpdateAsync(s => s.SetProperty(f => f.LibraryFileKey, (string?)null)));

        var body = await JsonOf(await client.PostAsync($"/api/map-icons/{id}/files/reset", null));

        ColorOf(body, "red").Prop("fileVersion").GetInt32().ShouldBe(2);   // still the replaced file
        ColorOf(body, "red").Prop("replacedFromLibrary").GetBoolean().ShouldBeFalse();
        (await Db(db => db.Set<MapIconChangeLog>().CountAsync(l => l.ActionId == MapIconChangeAction.FilesReset))).ShouldBe(0);
    }

    [Fact]
    public async Task ResetOfAnUnknownIconIs404AndAMissingLibraryFileIs409AndChangesNothing()
    {
        var client = await OwnerAsync();
        var icon = await CreateIconAsync(client, "Lost");
        var id = icon.Prop("id").GetInt32();
        var originalUrl = ColorOf(icon, "red").Prop("fileUrl").GetString();
        await client.PutAsync($"/api/map-icons/{id}/files/red", FileForm(Svg("r lost")));
        File.Delete(StoredPath(originalUrl!));   // somebody deleted the library's file from the folder
        var versionBefore = (await Db(db => db.Set<MapIconConfigVersion>().SingleAsync())).Version;

        var unknown = await client.PostAsync("/api/map-icons/999999/files/reset", null);
        var missing = await client.PostAsync($"/api/map-icons/{id}/files/reset", null);

        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        missing.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await JsonOf(missing)).Prop("detail").GetString().ShouldContain("no longer stored");
        (await Db(db => db.Set<MapIconFile>().SingleAsync(f => f.IconId == id && f.ColorId == MapIconColor.Red))).Version.ShouldBe(2);
        (await Db(db => db.Set<MapIconConfigVersion>().SingleAsync())).Version.ShouldBe(versionBefore);
        (await Db(db => db.Set<MapIconChangeLog>().CountAsync(l => l.ActionId == MapIconChangeAction.FilesReset))).ShouldBe(0);
    }

    [Fact]
    public async Task ImportingAPackRecordsItsFilesAsTheLibraryOnesAndFollowsALaterPack()
    {
        var client = await OwnerAsync();
        await client.PostAsync("/api/map-icons/import", ImportForm(Pack(("up-bus", "Bus")), dryRun: false));
        var id = await Db(db => db.Set<MapIcon>().Where(i => i.Code == "up-bus").Select(i => i.Id).SingleAsync());
        var first = await Db(db => db.Set<MapIconFile>().Where(f => f.IconId == id).ToListAsync());
        first.ShouldAllBe(f => f.LibraryFileKey == f.FileKey && f.LibraryPreviewKey == f.PreviewKey && f.LibraryOriginalFileName == "Bus.svg" && f.PreviewKey != null);

        // The owner replaces a colour, then the same pack arrives with different files: the pack is the library, so it wins and becomes the new original.
        await client.PutAsync($"/api/map-icons/{id}/files/blue", FileForm(Svg("owner blue")));
        await client.PostAsync("/api/map-icons/import", ImportForm(PackOf(" v2", ("up-bus", "Bus")), dryRun: false));

        var second = await Db(db => db.Set<MapIconFile>().Where(f => f.IconId == id).ToListAsync());
        second.ShouldAllBe(f => f.LibraryFileKey == f.FileKey);   // nothing counts as replaced now
        second.Select(f => f.FileKey).Intersect(first.Select(f => f.FileKey)).ShouldBeEmpty();   // all four files changed with the new pack
    }

    // ---- download ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task DownloadReturnsTheStoredSvgAsAnAttachmentWithSafeHeaders()
    {
        var client = await OwnerAsync();
        var icon = await CreateIconAsync(client, "Save Me", seed: "dl");
        var id = icon.Prop("id").GetInt32();
        var url = icon.Prop("files").EnumerateArray().First(f => f.Prop("colorKey").GetString() == "orange").Prop("fileUrl").GetString()!;

        var response = await client.GetAsync($"/api/map-icons/{id}/files/orange/download");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("image/svg+xml");
        response.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        response.Content.Headers.ContentDisposition.FileNameStar.ShouldBe("orange-orange.svg");
        response.Headers.GetValues("X-Content-Type-Options").ShouldContain("nosniff");
        response.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("default-src 'none'");
        (await response.Content.ReadAsByteArrayAsync()).ShouldBe(await File.ReadAllBytesAsync(StoredPath(url)));
    }

    [Fact]
    public async Task DownloadOfAMissingStoredFileIs404()
    {
        var client = await OwnerAsync();
        var icon = await CreateIconAsync(client, "Lost", seed: "lost");
        var id = icon.Prop("id").GetInt32();
        var url = icon.Prop("files").EnumerateArray().First(f => f.Prop("colorKey").GetString() == "blue").Prop("fileUrl").GetString()!;
        File.Delete(StoredPath(url));

        var response = await client.GetAsync($"/api/map-icons/{id}/files/blue/download");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.GetAsync($"/api/map-icons/{id}/files/purple/download")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ---- import --------------------------------------------------------------------------------------------------------------

    private static byte[] Pack(params (string Code, string Name)[] icons) => PackOf("", icons);

    /// <summary>A pack whose files carry <paramref name="variant"/> in their drawing, so the same codes can arrive with changed files.</summary>
    private static byte[] PackOf(string variant, params (string Code, string Name)[] icons)
    {
        var rows = new List<string> { "id,name,section,source,original_file,color,svg,png" };
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (code, name) in icons)
            {
                foreach (var color in new[] { "blue", "orange", "red", "black" })
                {
                    var svg = $"SVG/Assets/{code}-{color}.svg";
                    var png = $"PNG/Assets/{code}-{color}.png";
                    using (var entry = zip.CreateEntry("Map Icons/" + svg).Open()) entry.Write(Svg(code + " " + color + variant));
                    using (var entry = zip.CreateEntry("Map Icons/" + png).Open()) entry.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, (byte)(code.Length + color.Length), .. Encoding.UTF8.GetBytes(variant)]);   // at least 24 bytes, so the reader keeps it as a preview
                    rows.Add($"{code},{name},Assets,upload,{name}.svg,{color},{svg},{png}");
                }
            }
            using var manifest = zip.CreateEntry("Map Icons/index.csv").Open();
            manifest.Write(Encoding.UTF8.GetBytes(string.Join("\n", rows) + "\n"));
        }
        return buffer.ToArray();
    }

    private static MultipartFormDataContent ImportForm(byte[] pack, bool dryRun) => new()
    {
        { new ByteArrayContent(pack), "File", "pack.zip" },
        { new StringContent(dryRun ? "true" : "false"), "DryRun" },
    };

    [Fact]
    public async Task ImportDryRunSaysWhatWouldHappenAndChangesNothingThenTheRealRunCreatesIt()
    {
        var client = await OwnerAsync();
        var pack = Pack(("up-bus", "Bus"), ("up-van", "Van"));

        var dry = await client.PostAsync("/api/map-icons/import", ImportForm(pack, dryRun: true));
        var dryBody = await JsonOf(dry);
        var countAfterDry = await Db(db => db.Set<MapIcon>().CountAsync());
        var real = await client.PostAsync("/api/map-icons/import", ImportForm(pack, dryRun: false));
        var realBody = await JsonOf(real);
        var again = await JsonOf(await client.PostAsync("/api/map-icons/import", ImportForm(pack, dryRun: false)));

        dry.StatusCode.ShouldBe(HttpStatusCode.OK);
        dryBody.Prop("dryRun").GetBoolean().ShouldBeTrue();
        dryBody.Prop("created").EnumerateArray().Select(c => c.GetString()).ShouldBe(["up-bus", "up-van"]);
        countAfterDry.ShouldBe(0);
        real.StatusCode.ShouldBe(HttpStatusCode.OK);
        realBody.Prop("created").GetArrayLength().ShouldBe(2);
        realBody.Prop("rejected").GetArrayLength().ShouldBe(0);
        (await Db(db => db.Set<MapIcon>().CountAsync())).ShouldBe(2);
        (await Db(db => db.Set<MapIconFile>().CountAsync())).ShouldBe(8);
        again.Prop("created").GetArrayLength().ShouldBe(0);
        again.Prop("unchanged").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task ImportRefusesAFileThatIsNotAZipOrIsEmpty()
    {
        var client = await OwnerAsync();

        var notZip = await client.PostAsync("/api/map-icons/import", ImportForm(Encoding.UTF8.GetBytes("this is not a zip"), dryRun: false));
        var empty = await client.PostAsync("/api/map-icons/import", ImportForm([], dryRun: false));

        notZip.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await JsonOf(notZip)).Prop("code").GetString().ShouldBe("MapIconPackRefused");
        empty.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Db(db => db.Set<MapIcon>().CountAsync())).ShouldBe(0);
    }
}

/// <summary>The API writes property names in PascalCase; these find a property whatever its letter case, so the tests do not care.</summary>
internal static class JsonLookup
{
    public static JsonElement Prop(this JsonElement element, string name) =>
        element.EnumerateObject().First(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;

    /// <summary>The API leaves out a null property, so "null" means missing or JSON null.</summary>
    public static bool IsNullOrMissing(this JsonElement element, string name) =>
        !element.HasProp(name, out var value) || value.ValueKind == JsonValueKind.Null;

    public static bool HasProp(this JsonElement element, string name, out JsonElement value)
    {
        foreach (var p in element.EnumerateObject())
        {
            if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = p.Value;
                return true;
            }
        }
        value = default;
        return false;
    }
}
