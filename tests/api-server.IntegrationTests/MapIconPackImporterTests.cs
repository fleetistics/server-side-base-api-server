using System.IO.Compression;
using System.Text;
using System.Text.Json;
using api_server.MapIcons;
using db_model.MapIcons;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>
/// <see cref="MapIconPackImporter"/> and <see cref="MapIconPackReader"/> (companyMapIcons_spec.md sections 6.4 and 9) against a real
/// PostgreSQL and a temporary icon folder. Small packs are built in memory; the last test imports the real pack when it is on this machine.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MapIconPackImporterTests : IAsyncLifetime
{
    private readonly ApiFixture _fixture;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "map-icon-import-" + Guid.NewGuid().ToString("N"));

    public MapIconPackImporterTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());

    public ValueTask DisposeAsync()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
        return ValueTask.CompletedTask;
    }

    // ---- pack building -------------------------------------------------------------------------------------------------------

    private static readonly string[] Colors = ["blue", "orange", "red", "black"];

    private static byte[] Svg(string text, string extra = "") => Encoding.UTF8.GetBytes(
        $"""<svg xmlns="http://www.w3.org/2000/svg" width="65" height="65" viewBox="0 0 65 65"><title>{text}</title><path d="M10 10h45v45h-45z" fill="#336699"/>{extra}</svg>""");

    private static byte[] Png(string text) => [.. new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, .. Encoding.UTF8.GetBytes("IHDR-stand-in-" + text)];

    private static string Q(string value) => value.Any(c => c is ',' or '"' or '\n') ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;

    private sealed class PackBuilder
    {
        public string Directory { get; set; } = "Map Icons/";
        public Dictionary<string, byte[]> Files { get; } = [];
        public List<string> Rows { get; } = ["id,name,section,source,original_file,color,svg,png"];

        public PackBuilder Icon(string code, string name = "Truck", string section = "Assets", string source = "upload", string? seed = null, Func<string, byte[]>? svg = null, string[]? colors = null)
        {
            foreach (var color in colors ?? Colors)
            {
                var svgPath = $"SVG/{section}/{code}-{color}.svg";
                var pngPath = $"PNG/{section}/{code}-{color}.png";
                Files[Directory + svgPath] = svg != null ? svg(color) : Svg((seed ?? code) + " " + color);
                Files[Directory + pngPath] = Png((seed ?? code) + " " + color);
                Rows.Add($"{Q(code)},{Q(name)},{Q(section)},{source},{Q(name)}.svg,{color},{Q(svgPath)},{Q(pngPath)}");
            }
            return this;
        }

        public byte[] Build(string? manifestName = "index.csv", string lineEnd = "\n")
        {
            using var buffer = new MemoryStream();
            using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var (name, content) in Files)
                {
                    using var entry = zip.CreateEntry(name).Open();
                    entry.Write(content);
                }
                if (manifestName != null)
                {
                    using var entry = zip.CreateEntry(Directory + manifestName).Open();
                    entry.Write(Encoding.UTF8.GetBytes(string.Join(lineEnd, Rows) + lineEnd));
                }
            }
            return buffer.ToArray();
        }
    }

    private MapIconPackImporter Importer(IServiceScope scope, bool configured = true) => new(
        scope.ServiceProvider.GetRequiredService<IRepository>(),
        new SvgIconSanitizer(),
        new FolderMapIconFileStore(Options.Create(new MapIconsOptions { Folder = configured ? _folder : null })),
        TimeProvider.System);

    private async Task<MapIconImportResult> ImportAsync(byte[] pack, bool dryRun = false, bool configured = true, int? userId = null)
    {
        using var scope = _fixture.Services.CreateScope();
        using var zip = new MemoryStream(pack);
        return await Importer(scope, configured).ImportAsync(zip, dryRun, userId, CancellationToken.None);
    }

    private Task<T> Db<T>(Func<mf.aiApi.mainDatabase.DatabaseContext.MainDatabaseContext, Task<T>> query) => _fixture.QueryDbAsync(query);

    private bool Stored(string key) => File.Exists(Path.Combine(_folder, key));

    private static PackBuilder ThreeIcons() => new PackBuilder()
        .Icon("up-truck", "Truck")
        .Icon("up-alert-accident", "ALERT, ACCIDENT", "Alerts")
        .Icon("cc-panic", "Panic \"SOS\"", "Alerts", "designed");

    // ---- import ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task ImportCreatesTheIconsTheirFourFilesTheStoredFilesAndOneLogRow()
    {
        var result = await ImportAsync(ThreeIcons().Build(), userId: _fixture.TestUserId);

        result.Error.ShouldBeNull();
        result.Created.ShouldBe(["up-truck", "up-alert-accident", "cc-panic"]);
        result.Rejected.ShouldBeEmpty();
        result.Warnings.ShouldBeEmpty();

        var icons = await Db(db => db.Set<MapIcon>().OrderBy(i => i.Id).ToListAsync());
        icons.Select(i => i.Code).ShouldBe(["up-truck", "up-alert-accident", "cc-panic"]);
        icons.Select(i => i.Name).ShouldBe(["Truck", "ALERT, ACCIDENT", "Panic \"SOS\""]);   // commas and quotes in a name survive the manifest
        icons.Select(i => i.CategoryId).ShouldBe([MapIconCategory.Assets, MapIconCategory.AssetAlert, MapIconCategory.AssetAlert]);   // the pack's "Alerts" section is the asset alert category
        icons.ShouldAllBe(i => i.StatusId == MapIconStatus.Active && i.EditedDate == null);

        var files = await Db(db => db.Set<MapIconFile>().ToListAsync());
        files.Count.ShouldBe(12);
        files.GroupBy(f => f.IconId).ShouldAllBe(g => g.Select(f => f.ColorId).Order().SequenceEqual(new short[] { 1, 2, 3, 4 }));
        files.ShouldAllBe(f => f.Version == 1 && f.UploadedByUserId == _fixture.TestUserId);
        foreach (var file in files)
        {
            Stored(file.FileKey).ShouldBeTrue();
            Stored(file.PreviewKey!).ShouldBeTrue();
            File.ReadAllBytes(Path.Combine(_folder, file.FileKey)).ShouldNotBeEmpty();
        }

        var logs = await Db(db => db.Set<MapIconChangeLog>().ToListAsync());
        logs.Count.ShouldBe(1);
        logs[0].ActionId.ShouldBe(MapIconChangeAction.ImportPack);
        logs[0].UserId.ShouldBe(_fixture.TestUserId);
        using (var details = JsonDocument.Parse(logs[0].Details!))
        {
            details.RootElement.GetProperty("created").GetInt32().ShouldBe(3);
        }

        (await Db(db => db.Set<MapIconConfigVersion>().Where(v => v.CompanyId == null).Select(v => v.Version).SingleAsync())).ShouldBe(1);
    }

    [Fact]
    public async Task ImportingTheSamePackAgainChangesNothing()
    {
        var pack = ThreeIcons().Build();
        await ImportAsync(pack);

        var again = await ImportAsync(pack);

        again.Created.ShouldBeEmpty();
        again.Replaced.ShouldBeEmpty();
        again.Unchanged.ShouldBe(3);
        (await Db(db => db.Set<MapIcon>().CountAsync())).ShouldBe(3);
        (await Db(db => db.Set<MapIconFile>().CountAsync())).ShouldBe(12);
        (await Db(db => db.Set<MapIconChangeLog>().CountAsync())).ShouldBe(1);
        (await Db(db => db.Set<MapIconConfigVersion>().Select(v => v.Version).SingleAsync())).ShouldBe(1);
    }

    [Fact]
    public async Task AChangedColourFileIsReplacedAndTheVersionsMove()
    {
        await ImportAsync(ThreeIcons().Build());
        var before = await Db(db => db.Set<MapIconFile>().ToListAsync());
        var oldRedKey = before.Single(f => f.ColorId == MapIconColor.Red && f.IconId == before.Min(x => x.IconId)).FileKey;

        // The same pack, but the first icon's red file is different.
        var changed = new PackBuilder()
            .Icon("up-truck", svg: color => Svg(color == "red" ? "a new red drawing" : "up-truck " + color))
            .Icon("up-alert-accident", "ALERT, ACCIDENT", "Alerts")
            .Icon("cc-panic", "Panic \"SOS\"", "Alerts", "designed");
        var result = await ImportAsync(changed.Build());

        result.Replaced.ShouldBe(["up-truck"]);
        result.Unchanged.ShouldBe(2);
        var icons = await Db(db => db.Set<MapIcon>().ToListAsync());
        icons.Single(i => i.Code == "up-truck").EditedDate.ShouldNotBeNull();
        icons.Where(i => i.Code != "up-truck").ShouldAllBe(i => i.EditedDate == null);

        var after = await Db(db => db.Set<MapIconFile>().ToListAsync());
        var truck = icons.Single(i => i.Code == "up-truck").Id;
        var red = after.Single(f => f.IconId == truck && f.ColorId == MapIconColor.Red);
        red.Version.ShouldBe(2);
        red.FileKey.ShouldNotBe(oldRedKey);
        after.Where(f => f.IconId == truck && f.ColorId != MapIconColor.Red).ShouldAllBe(f => f.Version == 1);
        Stored(oldRedKey).ShouldBeTrue();      // the old file stays until the cleanup job
        Stored(red.FileKey).ShouldBeTrue();
        (await Db(db => db.Set<MapIconConfigVersion>().Select(v => v.Version).SingleAsync())).ShouldBe(2);
        (await Db(db => db.Set<MapIconChangeLog>().CountAsync())).ShouldBe(2);
    }

    [Fact]
    public async Task ADryRunReportsWhatWouldHappenAndWritesNothing_EvenWithoutAConfiguredFolder()
    {
        var result = await ImportAsync(ThreeIcons().Build(), dryRun: true, configured: false);

        result.DryRun.ShouldBeTrue();
        result.Created.Count.ShouldBe(3);
        (await Db(db => db.Set<MapIcon>().CountAsync())).ShouldBe(0);
        (await Db(db => db.Set<MapIconFile>().CountAsync())).ShouldBe(0);
        (await Db(db => db.Set<MapIconChangeLog>().CountAsync())).ShouldBe(0);
        (await Db(db => db.Set<MapIconConfigVersion>().CountAsync())).ShouldBe(0);
        Directory.Exists(_folder).ShouldBeFalse();
    }

    [Fact]
    public async Task ADryRunOnALibraryThatHasThePackSaysUnchanged()
    {
        var pack = ThreeIcons().Build();
        await ImportAsync(pack);

        var result = await ImportAsync(pack, dryRun: true);

        result.Unchanged.ShouldBe(3);
        result.Created.ShouldBeEmpty();
    }

    [Fact]
    public async Task WithoutAFolderARealImportFailsAndLeavesNoRows()
    {
        await Should.ThrowAsync<MapIconStorageNotConfiguredException>(() => ImportAsync(ThreeIcons().Build(), configured: false));

        (await Db(db => db.Set<MapIcon>().CountAsync())).ShouldBe(0);
        (await Db(db => db.Set<MapIconFile>().CountAsync())).ShouldBe(0);
        (await Db(db => db.Set<MapIconConfigVersion>().CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task APackThatIsNotSeekableIsReadToo()
    {
        using var scope = _fixture.Services.CreateScope();
        using var stream = new ForwardOnlyStream(ThreeIcons().Build());

        var result = await Importer(scope).ImportAsync(stream, dryRun: true, userId: null, CancellationToken.None);

        result.Created.Count.ShouldBe(3);
    }

    // ---- one bad icon does not stop the others --------------------------------------------------------------------------------

    [Fact]
    public async Task AnIconMissingAColourIsRejectedWholeAndTheOthersAreImported()
    {
        var pack = new PackBuilder().Icon("up-good").Icon("up-three-colours", colors: ["blue", "orange", "red"]).Icon("up-also-good");

        var result = await ImportAsync(pack.Build());

        result.Created.ShouldBe(["up-good", "up-also-good"]);
        var rejected = result.Rejected.ShouldHaveSingleItem();
        rejected.Code.ShouldBe("up-three-colours");
        rejected.Message.ShouldContain("black");
        (await Db(db => db.Set<MapIcon>().Select(i => i.Code).ToListAsync())).ShouldBe(["up-good", "up-also-good"], ignoreOrder: true);
        (await Db(db => db.Set<MapIconFile>().CountAsync())).ShouldBe(8);
    }

    [Fact]
    public async Task AnSvgTheSanitizerRefusesRejectsItsWholeIcon_AndNothingOfItIsStored()
    {
        var pack = new PackBuilder()
            .Icon("up-fine")
            .Icon("up-bad", svg: color => color == "orange" ? Svg("x", "<bogus/>") : Svg("up-bad " + color));

        var result = await ImportAsync(pack.Build());

        var rejected = result.Rejected.ShouldHaveSingleItem();
        rejected.Code.ShouldBe("up-bad");
        rejected.Message.ShouldContain("orange");
        (await Db(db => db.Set<MapIcon>().Select(i => i.Code).ToListAsync())).ShouldBe(["up-fine"]);
        Directory.GetFiles(_folder, "*.svg").Length.ShouldBe(4);
    }

    [Fact]
    public async Task ScriptInAnSvgIsRemovedBeforeStoring_WithAWarning()
    {
        var pack = new PackBuilder().Icon("up-script", svg: color => Svg("up-script " + color, "<script>alert(1)</script>"));

        var result = await ImportAsync(pack.Build());

        result.Rejected.ShouldBeEmpty();
        result.Warnings.Count.ShouldBe(4);
        var keys = await Db(db => db.Set<MapIconFile>().Select(f => f.FileKey).ToListAsync());
        foreach (var key in keys)
        {
            Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(_folder, key))).ShouldNotContain("alert(1)");
        }
    }

    [Fact]
    public async Task AnEntryThatTheManifestNamesButTheZipLacksRejectsTheIcon()
    {
        var pack = new PackBuilder().Icon("up-missing").Icon("up-here");
        pack.Files.Remove("Map Icons/SVG/Assets/up-missing-red.svg");

        var result = await ImportAsync(pack.Build());

        result.Rejected.ShouldHaveSingleItem().Message.ShouldContain("not in the zip");
        result.Created.ShouldBe(["up-here"]);
    }

    [Theory]
    [InlineData("../outside.svg")]
    [InlineData("SVG/../../outside.svg")]
    [InlineData("/etc/passwd")]
    [InlineData("C:/Windows/win.ini")]
    [InlineData("..\\outside.svg")]
    public async Task APathThatLeavesThePackFolderIsNeverFollowed(string path)
    {
        var pack = new PackBuilder().Icon("up-evil");
        pack.Files["outside.svg"] = Svg("outside");
        pack.Files["Map Icons/../outside.svg"] = Svg("outside");
        pack.Rows[2] = pack.Rows[2].Replace("SVG/Assets/up-evil-orange.svg", path);

        var result = await ImportAsync(pack.Build());

        result.Created.ShouldBeEmpty();
        result.Rejected.ShouldHaveSingleItem().Message.ShouldContain("orange");
        (await Db(db => db.Set<MapIcon>().CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task AnSvgOverTheSizeLimitRejectsTheIcon()
    {
        var pack = new PackBuilder().Icon("up-huge", svg: color => color == "blue" ? Svg(new string('x', SvgIconSanitizer.MaxBytes + 10)) : Svg("up-huge " + color));

        var result = await ImportAsync(pack.Build());

        result.Rejected.ShouldHaveSingleItem().Message.ShouldContain("larger");
        result.Created.ShouldBeEmpty();
    }

    [Fact]
    public async Task RowsThatDisagreeOrNameAnUnknownSectionRejectTheIcon()
    {
        var disagree = new PackBuilder().Icon("up-disagree");
        disagree.Rows[2] = disagree.Rows[2].Replace("Truck", "Lorry");
        var section = new PackBuilder().Icon("up-section", section: "Nonsense");

        foreach (var pack in new[] { disagree, section })
        {
            var result = await ImportAsync(pack.Build());
            result.Rejected.Count.ShouldBe(1);
            result.Created.ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task TheSourceColumnIsNotUsed_AnyValueImportsAndThePackMayLackTheColumn()
    {
        var withValue = new PackBuilder().Icon("up-scraped", source: "scraped");
        var without = new PackBuilder().Icon("up-nosource", name: "Truck2");
        without.Rows[0] = without.Rows[0].Replace(",source", "");
        for (var i = 1; i < without.Rows.Count; i++)
        {
            without.Rows[i] = without.Rows[i].Replace(",upload,", ",");
        }

        foreach (var pack in new[] { withValue, without })
        {
            var result = await ImportAsync(pack.Build());
            result.Error.ShouldBeNull();
            result.Rejected.ShouldBeEmpty();
            result.Created.Count.ShouldBe(1);
        }
    }

    [Fact]
    public async Task ASectionCanBeNamedByItsKeyToo()
    {
        var pack = new PackBuilder().Icon("up-road", section: "road").Icon("up-controls", section: "Map controls & app").Icon("up-road-long", section: "Road, HOS & other");

        var result = await ImportAsync(pack.Build());

        result.Created.Count.ShouldBe(3);
        (await Db(db => db.Set<MapIcon>().OrderBy(i => i.Id).Select(i => i.CategoryId).ToListAsync())).ShouldBe([MapIconCategory.Road, MapIconCategory.Controls, MapIconCategory.Road]);
    }

    [Fact]
    public async Task AnUnusablePreviewIsAWarning_TheIconIsStillImportedWithoutIt()
    {
        var pack = new PackBuilder().Icon("up-preview");
        pack.Files["Map Icons/PNG/Assets/up-preview-blue.png"] = Encoding.UTF8.GetBytes("this is not a png at all, sorry");

        var result = await ImportAsync(pack.Build());

        result.Created.ShouldBe(["up-preview"]);
        result.Warnings.ShouldHaveSingleItem().Message.ShouldContain("blue");
        var blue = await Db(db => db.Set<MapIconFile>().SingleAsync(f => f.ColorId == MapIconColor.Blue));
        blue.PreviewKey.ShouldBeNull();
        (await Db(db => db.Set<MapIconFile>().CountAsync(f => f.PreviewKey != null))).ShouldBe(3);
    }

    [Fact]
    public async Task AnExistingIconKeepsItsNameAndCategoryWhenThePackDiffers_WithAWarning()
    {
        await ImportAsync(new PackBuilder().Icon("up-truck", "Truck").Build());

        var result = await ImportAsync(new PackBuilder().Icon("up-truck", "Big truck").Build());

        result.Unchanged.ShouldBe(1);
        result.Warnings.ShouldHaveSingleItem().Message.ShouldContain("different name");
        (await Db(db => db.Set<MapIcon>().Select(i => i.Name).SingleAsync())).ShouldBe("Truck");
    }

    [Fact]
    public async Task FilesTheManifestDoesNotUseAreIgnoredAndReported()
    {
        var pack = new PackBuilder().Icon("up-a");
        pack.Files["Map Icons/README.txt"] = Encoding.UTF8.GetBytes("hello");
        pack.Files["Map Icons/SVG/Assets/unlisted.svg"] = Svg("unlisted");

        var result = await ImportAsync(pack.Build());

        result.Created.ShouldBe(["up-a"]);
        result.IgnoredCount.ShouldBe(2);
        result.Ignored.ShouldBe(["Map Icons/README.txt", "Map Icons/SVG/Assets/unlisted.svg"], ignoreOrder: true);
    }

    [Fact]
    public async Task ACrLfManifestWithAByteOrderMarkIsRead()
    {
        var pack = new PackBuilder().Icon("up-crlf", "Truck, \"big\"");
        var bytes = pack.Build(lineEnd: "\r\n");
        // Rebuild with a BOM in front of the manifest.
        using var input = new MemoryStream(bytes);
        using var output = new MemoryStream();
        using (var read = new ZipArchive(input, ZipArchiveMode.Read))
        using (var write = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in read.Entries)
            {
                using var source = entry.Open();
                using var target = write.CreateEntry(entry.FullName).Open();
                if (entry.Name == "index.csv")
                {
                    target.Write([0xEF, 0xBB, 0xBF]);
                }
                source.CopyTo(target);
            }
        }

        var result = await ImportAsync(output.ToArray());

        result.Created.ShouldBe(["up-crlf"]);
        (await Db(db => db.Set<MapIcon>().Select(i => i.Name).SingleAsync())).ShouldBe("Truck, \"big\"");
    }

    // ---- a pack that is refused whole -----------------------------------------------------------------------------------------

    [Fact]
    public async Task APackWithoutAManifestIsRefused()
    {
        var result = await ImportAsync(new PackBuilder().Icon("up-a").Build(manifestName: null));

        result.Error.ShouldNotBeNull().ShouldContain("index.csv");
        (await Db(db => db.Set<MapIcon>().CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task AManifestWithoutARequiredColumnIsRefused()
    {
        var pack = new PackBuilder().Icon("up-a");
        pack.Rows[0] = "id,name,section,source,original_file,colour,svg,png";

        (await ImportAsync(pack.Build())).Error.ShouldNotBeNull().ShouldContain("color");
    }

    [Fact]
    public async Task SomethingThatIsNotAZipIsRefused()
    {
        (await ImportAsync(Encoding.UTF8.GetBytes("<html>definitely not a zip file at all, though long enough</html>"))).Error.ShouldNotBeNull().ShouldContain("zip");
        (await ImportAsync([])).Error.ShouldNotBeNull();
    }

    [Fact]
    public async Task ATruncatedZipIsRefusedRatherThanCrashing()
    {
        var bytes = ThreeIcons().Build();

        var result = await ImportAsync(bytes[..(bytes.Length / 2)]);

        result.Error.ShouldNotBeNull();
        (await Db(db => db.Set<MapIcon>().CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task ATooManyEntriesZipIsRefusedBeforeAnythingIsRead()
    {
        var pack = new PackBuilder().Icon("up-a");
        for (var i = 0; i < MapIconPackReader.MaxEntries + 1; i++)
        {
            pack.Files[$"Map Icons/filler/{i}.txt"] = [1];
        }

        var result = await ImportAsync(pack.Build());

        result.Error.ShouldNotBeNull().ShouldContain("entries");
        (await Db(db => db.Set<MapIcon>().CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task ADuplicateEntryNameIsRefused()
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var _ in new[] { 1, 2 })
            {
                using var entry = zip.CreateEntry("index.csv").Open();
                entry.Write("id\n"u8);
            }
        }

        (await ImportAsync(buffer.ToArray())).Error.ShouldNotBeNull().ShouldContain("two entries");
    }

    [Fact]
    public async Task APackWhoseManifestHasMoreRowsThanAllowedIsRefused()
    {
        var pack = new PackBuilder().Icon("up-a");
        for (var i = 0; i < MapIconPackReader.MaxManifestRows + 1; i++)
        {
            pack.Rows.Add($"up-row-{i},Name,Assets,upload,,blue,SVG/x.svg,");
        }

        (await ImportAsync(pack.Build())).Error.ShouldNotBeNull().ShouldContain("rows");
    }

    [Fact]
    public async Task AnUnclosedQuoteInTheManifestIsRefused()
    {
        var pack = new PackBuilder().Icon("up-a");
        pack.Rows.Add("up-b,\"never closed,Assets,upload,,blue,SVG/x.svg,");

        (await ImportAsync(pack.Build())).Error.ShouldNotBeNull().ShouldContain("quoted");
    }

    // ---- the real pack --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task TheRealPackImportsAsTheSpecSaysAndASecondRunChangesNothing()
    {
        var path = Environment.GetEnvironmentVariable("MAP_ICONS_PACK") ?? @"C:\Users\kav_7\Downloads\Map Icons.zip";
        Assert.SkipUnless(File.Exists(path), "The icon pack zip is not on this machine.");
        var pack = await File.ReadAllBytesAsync(path);

        var dry = await ImportAsync(pack, dryRun: true, configured: false);
        dry.Error.ShouldBeNull();
        dry.Created.Count.ShouldBe(296);
        (await Db(db => db.Set<MapIcon>().CountAsync())).ShouldBe(0);

        var result = await ImportAsync(pack);

        result.Error.ShouldBeNull();
        result.Rejected.ShouldBeEmpty();
        result.Created.Count.ShouldBe(296);
        result.IconsInPack.ShouldBe(296);

        var icons = await Db(db => db.Set<MapIcon>().ToListAsync());
        icons.Count.ShouldBe(296);
        icons.GroupBy(i => i.CategoryId).OrderBy(g => g.Key).Select(g => (g.Key, g.Count())).ToList().ShouldBe(
        [
            (MapIconCategory.Assets, 39),
            (MapIconCategory.AssetAlert, 48),
            (MapIconCategory.Weather, 88),
            (MapIconCategory.Road, 46),
            (MapIconCategory.Controls, 75),
        ]);
        icons.GroupBy(i => i.Name).Count(g => g.Count() > 1).ShouldBe(3);   // the three duplicate display names are all imported

        var files = await Db(db => db.Set<MapIconFile>().ToListAsync());
        files.Count.ShouldBe(1184);
        files.ShouldAllBe(f => f.PreviewKey != null);
        files.Select(f => f.FileKey).Distinct().ToList().ForEach(key => Stored(key).ShouldBeTrue(key));
        files.Select(f => f.PreviewKey!).Distinct().ToList().ForEach(key => Stored(key).ShouldBeTrue(key));
        Directory.GetFiles(_folder).Length.ShouldBe(files.Select(f => f.FileKey).Concat(files.Select(f => f.PreviewKey!)).Distinct().Count());

        var again = await ImportAsync(pack);

        again.Unchanged.ShouldBe(296);
        again.Created.ShouldBeEmpty();
        again.Replaced.ShouldBeEmpty();
        (await Db(db => db.Set<MapIconFile>().CountAsync())).ShouldBe(1184);
        (await Db(db => db.Set<MapIconConfigVersion>().Select(v => v.Version).SingleAsync())).ShouldBe(1);
    }

    /// <summary>A readable stream that cannot seek, like a request body.</summary>
    private sealed class ForwardOnlyStream(byte[] content) : Stream
    {
        private readonly MemoryStream _inner = new(content);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
