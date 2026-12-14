using api_server.MapIcons;
using Microsoft.AspNetCore.Http;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>
/// <see cref="MapIconMediaHeaders"/>: what the icon files under /media/map-icons/ are served with, so the map can read them into a canvas
/// (companyMapIcons_spec.md section 7.2). No server and no database: a bare HttpContext.
/// </summary>
public sealed class MapIconMediaHeadersTests
{
    private static readonly string[] Allowed = ["https://localhost:5174", "https://172.30.208.1:5174"];
    private const string File = "/media/map-icons/9eb68b151b8c53f1415fef419fb9715335717c4b125c0c32e623235ce867517c.svg";

    private static DefaultHttpContext Request(string path, string? origin)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        if (origin != null)
        {
            context.Request.Headers.Origin = origin;
        }
        return context;
    }

    [Fact]
    public void AnAllowedOriginIsAnswered_AndTheFileIsCachedForGoodAndCannotRunAnything()
    {
        var context = Request(File, "https://localhost:5174");

        MapIconMediaHeaders.Apply(context, Allowed);

        var h = context.Response.Headers;
        h.AccessControlAllowOrigin.ToString().ShouldBe("https://localhost:5174");
        h.Vary.ToString().ShouldContain("Origin");
        h.CacheControl.ToString().ShouldBe("public, max-age=31536000, immutable");
        h.XContentTypeOptions.ToString().ShouldBe("nosniff");
        h.ContentSecurityPolicy.ToString().ShouldContain("sandbox");
    }

    [Fact]
    public void EachAllowedOriginGetsItself_NeverTheOthersOrAWildcard()
    {
        var context = Request(File, "https://172.30.208.1:5174");

        MapIconMediaHeaders.Apply(context, Allowed);

        context.Response.Headers.AccessControlAllowOrigin.ToString().ShouldBe("https://172.30.208.1:5174");
    }

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("https://localhost:5174/")]          // an Origin header never ends with a slash: it is not the allowed one
    [InlineData("http://localhost:5174")]            // another scheme is another origin
    [InlineData("https://localhost:5174.evil.example")]
    [InlineData("HTTPS://LOCALHOST:5174")]           // compared exactly, like the CORS policy does
    [InlineData("")]
    [InlineData(null)]
    public void AnOriginThatIsNotAllowedGetsNoCorsHeader_ButTheFileStillGetsItsOtherHeaders(string? origin)
    {
        var context = Request(File, origin);

        MapIconMediaHeaders.Apply(context, Allowed);

        context.Response.Headers.ContainsKey("Access-Control-Allow-Origin").ShouldBeFalse();
        context.Response.Headers.CacheControl.ToString().ShouldBe("public, max-age=31536000, immutable");
        context.Response.Headers.Vary.ToString().ShouldContain("Origin");
    }

    [Fact]
    public void NothingIsAllowedWhenNothingIsConfigured()
    {
        var context = Request(File, "https://localhost:5174");

        MapIconMediaHeaders.Apply(context, []);

        context.Response.Headers.ContainsKey("Access-Control-Allow-Origin").ShouldBeFalse();
    }

    [Theory]
    [InlineData("/media/9eb68b151b8c.png")]               // another media file: not touched
    [InlineData("/media/photos/map-icons/x.svg")]
    [InlineData("/media/map-icons-other/x.svg")]          // a different folder whose name merely starts the same
    [InlineData("/api/map-icons/catalog")]
    [InlineData("/")]
    public void OtherPathsAreLeftAlone(string path)
    {
        var context = Request(path, "https://localhost:5174");

        MapIconMediaHeaders.Apply(context, Allowed);

        context.Response.Headers.Count.ShouldBe(0);
    }

    [Fact]
    public void TheSubfolderItself_AndItsFilesAreBothCovered()
    {
        MapIconMediaHeaders.IconsPath.Value.ShouldBe("/media/map-icons");
        var context = Request("/media/map-icons/a.png", "https://localhost:5174");

        MapIconMediaHeaders.Apply(context, Allowed);

        context.Response.Headers.AccessControlAllowOrigin.ToString().ShouldBe("https://localhost:5174");
    }
}
