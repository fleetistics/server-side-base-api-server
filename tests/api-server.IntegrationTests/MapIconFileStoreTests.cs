using System.Text;
using api_server.MapIcons;
using Microsoft.Extensions.Options;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>
/// <see cref="FolderMapIconFileStore"/> and <see cref="MapIconFileKey"/> (companyMapIcons_spec.md section 7.1 and the path-traversal
/// tests of section 12). Real files in a temporary folder; no database.
/// </summary>
public sealed class MapIconFileStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "map-icon-store-" + Guid.NewGuid().ToString("N"));
    private readonly string _folder;
    private readonly FolderMapIconFileStore _store;

    public MapIconFileStoreTests()
    {
        _folder = Path.Combine(_root, "icons");   // does not exist yet: the store creates it
        _store = new FolderMapIconFileStore(Options.Create(new MapIconsOptions { Folder = _folder }));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
    private static string Key(byte[] content, string extension = "svg") => MapIconFileKey.For(content, extension);

    [Fact]
    public async Task AStoredFileCanBeReadBack_AndTheFolderIsCreated()
    {
        var content = Bytes("<svg/>");
        var key = Key(content);

        await _store.PutAsync(key, content, CancellationToken.None);

        (await _store.ExistsAsync(key, CancellationToken.None)).ShouldBeTrue();
        await using var stream = (await _store.OpenReadAsync(key, CancellationToken.None))!;
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        copy.ToArray().ShouldBe(content);
        Directory.GetFiles(_folder).Select(Path.GetFileName).ShouldBe([key]);
    }

    [Fact]
    public async Task StoringTheSameKeyTwiceChangesNothing_AndLeavesNoTemporaryFile()
    {
        var content = Bytes("<svg>same</svg>");
        var key = Key(content);

        await _store.PutAsync(key, content, CancellationToken.None);
        await _store.PutAsync(key, content, CancellationToken.None);

        Directory.GetFiles(_folder).Select(Path.GetFileName).ShouldBe([key]);
    }

    [Fact]
    public async Task ManyRequestsStoringTheSameFileAtOnceEndWithOneCompleteFile()
    {
        var content = Bytes(new string('x', 200_000));
        var key = Key(content);

        await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => _store.PutAsync(key, content, CancellationToken.None)));

        Directory.GetFiles(_folder).Select(Path.GetFileName).ShouldBe([key]);
        File.ReadAllBytes(Path.Combine(_folder, key)).ShouldBe(content);
    }

    [Fact]
    public async Task AKeyThatIsNotTheHashOfTheContentIsRefused_AndNothingIsWritten()
    {
        var other = Key(Bytes("<svg>another</svg>"));

        await Should.ThrowAsync<ArgumentException>(() => _store.PutAsync(other, Bytes("<svg>this</svg>"), CancellationToken.None));

        Directory.Exists(_folder).ShouldBeFalse();
    }

    [Fact]
    public async Task APreviewIsStoredUnderAPngKeyWithAPngContentType()
    {
        var content = new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 };
        var key = Key(content, "png");

        await _store.PutAsync(key, content, CancellationToken.None);

        key.ShouldEndWith(".png");
        MapIconFileKey.ContentType(key).ShouldBe("image/png");
        MapIconFileKey.ContentType(Key(Bytes("x"))).ShouldBe("image/svg+xml");
        (await _store.ExistsAsync(key, CancellationToken.None)).ShouldBeTrue();
    }

    public static TheoryData<string?> BadKeys() => new()
    {
        null,
        "",
        "..",
        "../secret.svg",
        "..\\secret.svg",
        "..%2fsecret.svg",
        "/etc/passwd",
        "C:\\Windows\\win.ini",
        "C:/Windows/win.ini",
        new string('a', 63) + ".svg",                                  // one character short
        new string('a', 65) + ".svg",                                  // one too many
        new string('A', 64) + ".svg",                                  // upper case hex
        new string('g', 64) + ".svg",                                  // not hex
        new string('a', 64) + ".SVG",                                  // upper case extension
        new string('a', 64) + ".svg.exe",
        new string('a', 64) + ".jpg",
        new string('a', 64),
        "sub/" + new string('a', 64) + ".svg",
        new string('a', 64) + ".svg\0",
        new string('a', 64) + ".svg ",
    };

    [Theory]
    [MemberData(nameof(BadKeys))]
    public async Task ABadKeyIsNeverTurnedIntoAPath(string? key)
    {
        MapIconFileKey.IsValid(key).ShouldBeFalse();

        (await _store.OpenReadAsync(key!, CancellationToken.None)).ShouldBeNull();
        (await _store.ExistsAsync(key!, CancellationToken.None)).ShouldBeFalse();
        (await _store.DeleteAsync(key!, CancellationToken.None)).ShouldBeFalse();
        await Should.ThrowAsync<ArgumentException>(() => _store.PutAsync(key!, Bytes("x"), CancellationToken.None));
    }

    [Fact]
    public async Task AFileOutsideTheFolderCannotBeReachedOrDeleted()
    {
        Directory.CreateDirectory(_folder);
        var outside = Path.Combine(_root, "secret.svg");
        File.WriteAllText(outside, "secret");

        (await _store.OpenReadAsync("../secret.svg", CancellationToken.None)).ShouldBeNull();
        (await _store.DeleteAsync("../secret.svg", CancellationToken.None)).ShouldBeFalse();

        File.Exists(outside).ShouldBeTrue();
    }

    [Fact]
    public async Task DeleteRemovesTheFile_AndAnUnknownKeyIsJustFalse()
    {
        var content = Bytes("<svg>gone</svg>");
        var key = Key(content);
        await _store.PutAsync(key, content, CancellationToken.None);

        (await _store.DeleteAsync(key, CancellationToken.None)).ShouldBeTrue();
        (await _store.DeleteAsync(key, CancellationToken.None)).ShouldBeFalse();
        (await _store.ExistsAsync(key, CancellationToken.None)).ShouldBeFalse();
        (await _store.OpenReadAsync(key, CancellationToken.None)).ShouldBeNull();
    }

    [Fact]
    public async Task AFileOfTheWrongSizeUnderARealKeyIsReplaced()
    {
        var content = Bytes("<svg>complete</svg>");
        var key = Key(content);
        Directory.CreateDirectory(_folder);
        File.WriteAllBytes(Path.Combine(_folder, key), Bytes("<svg>trunc"));

        await _store.PutAsync(key, content, CancellationToken.None);

        File.ReadAllBytes(Path.Combine(_folder, key)).ShouldBe(content);
    }

    [Fact]
    public async Task ReadingAFileDoesNotBlockReplacingOrDeletingIt()
    {
        var content = Bytes("<svg>busy</svg>");
        var key = Key(content);
        await _store.PutAsync(key, content, CancellationToken.None);

        await using var open = (await _store.OpenReadAsync(key, CancellationToken.None))!;
        await _store.PutAsync(key, content, CancellationToken.None);
        (await _store.DeleteAsync(key, CancellationToken.None)).ShouldBeTrue();
    }

    [Fact]
    public async Task WithoutAFolderTheStoreSaysSoAndTouchesNothing()
    {
        var unset = new FolderMapIconFileStore(Options.Create(new MapIconsOptions()));
        var content = Bytes("<svg/>");

        await Should.ThrowAsync<InvalidOperationException>(() => unset.PutAsync(Key(content), content, CancellationToken.None));
        await Should.ThrowAsync<InvalidOperationException>(() => unset.ExistsAsync(Key(content), CancellationToken.None));
    }

    [Fact]
    public async Task AFolderConfiguredWithATrailingSeparatorWorks()
    {
        var store = new FolderMapIconFileStore(Options.Create(new MapIconsOptions { Folder = _folder + Path.DirectorySeparatorChar }));
        var content = Bytes("<svg>slash</svg>");

        await store.PutAsync(Key(content), content, CancellationToken.None);

        (await store.ExistsAsync(Key(content), CancellationToken.None)).ShouldBeTrue();
    }
}
