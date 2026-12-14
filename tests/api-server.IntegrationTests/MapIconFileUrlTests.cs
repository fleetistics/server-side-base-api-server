using api_server.Medias;
using api_server.MapIcons;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>Where icon files live and how their URLs are made: the media folder and the media URL rule (companyMapIcons_spec.md section 7.1).</summary>
[Collection(ApiCollection.Name)]
public sealed class MapIconFileUrlTests
{
    private readonly ApiFixture _fixture;

    public MapIconFileUrlTests(ApiFixture fixture) => _fixture = fixture;

    private static readonly string Key = MapIconFileKey.For("<svg/>"u8, "svg");

    private static MapIconFileUrls Urls(string baseUrl) => new(new MediaUrlResolver(Options.Create(new MediaSettings { BaseUrl = baseUrl })));

    [Theory]
    [InlineData("https://files.example.test/media")]
    [InlineData("https://files.example.test/media/")]
    public void AnIconUrlIsTheMediaBaseUrlPlusTheIconSubfolderAndTheKey(string baseUrl)
    {
        Urls(baseUrl).Absolute(Key).ShouldBe($"https://files.example.test/media/map-icons/{Key}");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("../secret.svg")]
    [InlineData("a/b.svg")]
    [InlineData("not-a-key")]
    public void AnythingThatIsNotAKeyGetsNoUrl(string? key)
    {
        Urls("https://files.example.test/media/").Absolute(key).ShouldBeNull();
    }

    [Fact]
    public void WithoutAConfiguredFolderTheIconsGoInASubfolderOfTheMediaFolder()
    {
        MapIconsOptions.Resolve(null, @"C:\data\media").ShouldBe(Path.Combine(@"C:\data\media", "map-icons"));
        MapIconsOptions.Resolve("  ", @"C:\data\media").ShouldBe(Path.Combine(@"C:\data\media", "map-icons"));
    }

    [Fact]
    public void AConfiguredFolderWinsOverTheMediaFolder()
    {
        MapIconsOptions.Resolve(@"D:\icons", @"C:\data\media").ShouldBe(@"D:\icons");
    }

    [Fact]
    public void WithNeitherFolderThereIsNone()
    {
        MapIconsOptions.Resolve(null, null).ShouldBeNull();
        MapIconsOptions.Resolve("", " ").ShouldBeNull();
    }

    [Fact]
    public void TheRunningApiPutsTheIconsInTheMediaFolder_AndRegistersTheUrlHelper()
    {
        var folder = _fixture.Services.GetRequiredService<IOptions<MapIconsOptions>>().Value.Folder;

        folder.ShouldBe(Path.Combine(_fixture.MediaUploadFolder, "map-icons"));
        _fixture.Services.GetRequiredService<MapIconFileUrls>().ShouldNotBeNull();
    }
}
