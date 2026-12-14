using System.IO.Compression;
using System.Text;
using api_server.MapIcons;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>
/// <see cref="SvgIconSanitizer"/> (companyMapIcons_spec.md section 7.3, tests in section 12). Pure: no database. The last test
/// runs every file of the real icon pack when the zip is on this machine (path in MAP_ICONS_PACK, else the Downloads folder).
/// </summary>
public sealed class SvgIconSanitizerTests
{
    private readonly SvgIconSanitizer _sanitizer = new();

    // A valid PNG header plus enough bytes to pass the length check; the cleaner checks the signature, not the picture.
    private static readonly string TinyPng = Convert.ToBase64String([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0, 0, 0, 0, 0]);

    private static byte[] Svg(string body, string viewBox = "0 0 65 65", string size = "width=\"65\" height=\"65\"") =>
        Encoding.UTF8.GetBytes($"<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" {size} viewBox=\"{viewBox}\">{body}</svg>");

    private SvgSanitizeResult Clean(string body, string viewBox = "0 0 65 65", string size = "width=\"65\" height=\"65\"") =>
        _sanitizer.Sanitize(Svg(body, viewBox, size));

    private const string Plain = "<circle cx=\"32.5\" cy=\"32.5\" r=\"30\" fill=\"#1565c0\"/>";

    [Fact]
    public void AValidIconIsAcceptedAndTheOutputIsStable()
    {
        var first = Clean(Plain);
        first.IsValid.ShouldBeTrue(string.Join("; ", first.Errors));
        first.Removed.ShouldBeEmpty();
        first.HasRasterImage.ShouldBeFalse();
        first.FileKey.ShouldMatch("^[0-9a-f]{64}\\.svg$");

        // Same input, same bytes and key; and cleaning the output again changes nothing.
        var again = Clean(Plain);
        again.Content.ShouldBe(first.Content);
        again.FileKey.ShouldBe(first.FileKey);
        var second = _sanitizer.Sanitize(first.Content);
        second.IsValid.ShouldBeTrue(string.Join("; ", second.Errors));
        second.Content.ShouldBe(first.Content);
        second.FileKey.ShouldBe(first.FileKey);
    }

    [Fact]
    public void TheViewBoxOfThePackIsAcceptedButOnlyWhenItIsSquare()
    {
        Clean(Plain, "0 0 51.75 51.749998").IsValid.ShouldBeTrue();
        Clean(Plain, "0 0 65 40").IsValid.ShouldBeFalse();
        Clean(Plain, "0 0 65").IsValid.ShouldBeFalse();
        Clean(Plain, "0 0 a b").IsValid.ShouldBeFalse();
        Clean(Plain, "0 0 0 0").IsValid.ShouldBeFalse();
    }

    [Fact]
    public void WidthAndHeightMustBe65()
    {
        Clean(Plain, size: "width=\"64\" height=\"65\"").IsValid.ShouldBeFalse();
        Clean(Plain, size: "width=\"65\"").IsValid.ShouldBeFalse();
        Clean(Plain, size: "width=\"65px\" height=\"65px\"").IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ScriptsAndEventHandlersAreRemovedAndListed()
    {
        var result = Clean(Plain + "<script>alert(1)</script><g onclick=\"x()\"><path d=\"M0 0\" onload=\"y()\"/></g>");

        result.IsValid.ShouldBeTrue(string.Join("; ", result.Errors));
        var text = Encoding.UTF8.GetString(result.Content);
        text.ShouldNotContain("script");
        text.ShouldNotContain("onclick");
        text.ShouldNotContain("onload");
        text.ShouldContain("<path");
        result.Removed.ShouldContain(r => r.Contains("<script>"));
        result.Removed.ShouldContain(r => r.Contains("onclick"));
        result.Removed.ShouldContain(r => r.Contains("onload"));
    }

    [Fact]
    public void ForeignObjectLinksAnimationAndStyleElementsAreRemoved()
    {
        var result = Clean(Plain
            + "<foreignObject><div xmlns=\"http://www.w3.org/1999/xhtml\">hi</div></foreignObject>"
            + "<a href=\"http://evil\"><circle r=\"1\"/></a>"
            + "<style>circle { fill: url(http://evil/x) }</style>"
            + "<animate attributeName=\"x\"/>");

        result.IsValid.ShouldBeTrue(string.Join("; ", result.Errors));
        var text = Encoding.UTF8.GetString(result.Content);
        text.ShouldNotContain("foreignObject");
        text.ShouldNotContain("evil");
        text.ShouldNotContain("<style");
        text.ShouldNotContain("animate");
    }

    [Fact]
    public void AnUnknownElementOrAttributeRejectsTheFile()
    {
        Clean(Plain + "<marker id=\"m\"/>").Errors.ShouldContain(e => e.Contains("<marker>"));
        Clean("<path d=\"M0 0\" data-x=\"1\"/>").Errors.ShouldContain(e => e.Contains("data-x"));
        Clean("<path d=\"M0 0\" values=\"1\"/>").Errors.ShouldContain(e => e.Contains("values"));
    }

    [Fact]
    public void ExternalReferencesAreRefused()
    {
        // url() to anything but an id of this file rejects the file; an outside href is removed and listed.
        Clean("<rect width=\"1\" height=\"1\" fill=\"url(http://evil/a.svg#x)\"/>").IsValid.ShouldBeFalse();
        Clean("<rect width=\"1\" height=\"1\" style=\"fill:url(http://evil/a.svg#x)\"/>").IsValid.ShouldBeFalse();
        Clean("<rect width=\"1\" height=\"1\" filter=\"url(http://evil/a.svg#x)\"/>").IsValid.ShouldBeFalse();
        Clean("<rect width=\"1\" height=\"1\" fill=\"javascript:alert(1)\"/>").IsValid.ShouldBeFalse();

        var href = Clean("<use xlink:href=\"http://evil/a.svg#x\"/>");
        href.IsValid.ShouldBeTrue(string.Join("; ", href.Errors));
        Encoding.UTF8.GetString(href.Content).ShouldNotContain("evil");
        href.Removed.ShouldContain(r => r.Contains("outside reference"));
    }

    [Fact]
    public void ReferencesToIdsInTheSameFileAreKept()
    {
        var result = Clean(
            "<defs><linearGradient id=\"g1\"><stop offset=\"0\" stop-color=\"#fff\"/></linearGradient><clipPath id=\"c1\"><rect width=\"9\" height=\"9\"/></clipPath></defs>"
            + "<circle r=\"5\" fill=\"url(#g1)\" clip-path=\"url(#c1)\"/><use xlink:href=\"#c1\"/>");

        result.IsValid.ShouldBeTrue(string.Join("; ", result.Errors));
        var text = Encoding.UTF8.GetString(result.Content);
        text.ShouldContain("url(#g1)");
        text.ShouldContain("xlink:href=\"#c1\"");
    }

    [Fact]
    public void AnImageMustBeARealEmbeddedRaster()
    {
        var good = Clean($"<image width=\"65\" height=\"65\" xlink:href=\"data:image/png;base64,{TinyPng}\"/>");
        good.IsValid.ShouldBeTrue(string.Join("; ", good.Errors));
        good.HasRasterImage.ShouldBeTrue();

        // Not the bytes of a PNG.
        Clean($"<image xlink:href=\"data:image/png;base64,{Convert.ToBase64String(new byte[32])}\"/>").IsValid.ShouldBeFalse();
        // A web address, a relative path, and an SVG inside the SVG.
        Clean("<image xlink:href=\"http://evil/a.png\"/>").IsValid.ShouldBeFalse();
        Clean("<image xlink:href=\"a.png\"/>").IsValid.ShouldBeFalse();
        Clean($"<image xlink:href=\"data:image/svg+xml;base64,{TinyPng}\"/>").IsValid.ShouldBeFalse();
        Clean("<image/>").IsValid.ShouldBeTrue(); // no picture at all is harmless; the check is on what a picture may be
    }

    [Fact]
    public void ADoctypeIsRefused_SoEntitiesCannotBeExpandedOrFetched()
    {
        var xxe = Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\"?><!DOCTYPE svg [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]>"
            + "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"65\" height=\"65\" viewBox=\"0 0 65 65\"><title>&x;</title></svg>");
        var bomb = Encoding.UTF8.GetBytes(
            "<!DOCTYPE svg [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\"><!ENTITY c \"&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;\">]>"
            + "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"65\" height=\"65\" viewBox=\"0 0 65 65\"><title>&c;</title></svg>");

        _sanitizer.Sanitize(xxe).IsValid.ShouldBeFalse();
        _sanitizer.Sanitize(bomb).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void TheRootAndTheSizeAreChecked()
    {
        _sanitizer.Sanitize(Encoding.UTF8.GetBytes("<html xmlns=\"http://www.w3.org/1999/xhtml\"/>")).IsValid.ShouldBeFalse();
        _sanitizer.Sanitize(Encoding.UTF8.GetBytes("<svg width=\"65\" height=\"65\" viewBox=\"0 0 65 65\"/>")).IsValid.ShouldBeFalse(); // no SVG namespace
        _sanitizer.Sanitize(Encoding.UTF8.GetBytes("not xml at all")).IsValid.ShouldBeFalse();
        _sanitizer.Sanitize([]).IsValid.ShouldBeFalse();
        _sanitizer.Sanitize(new byte[SvgIconSanitizer.MaxBytes + 1]).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void ForeignNamespaceMarkupIsRemovedNotKept()
    {
        var result = Clean(
            "<g xmlns:ink=\"http://www.inkscape.org/namespaces/inkscape\" ink:label=\"layer\"><path d=\"M0 0\"/></g>"
            + "<sodipodi:namedview xmlns:sodipodi=\"http://sodipodi.sourceforge.net/DTD/sodipodi-0.dtd\"/>");

        result.IsValid.ShouldBeTrue(string.Join("; ", result.Errors));
        var text = Encoding.UTF8.GetString(result.Content);
        text.ShouldNotContain("inkscape");
        text.ShouldNotContain("sodipodi");
        result.Removed.Count.ShouldBe(2);
    }

    [Fact]
    public void TextIsAllowedOnlyWhereTextBelongs()
    {
        Clean("<text x=\"1\" y=\"2\" text-anchor=\"middle\" font-family=\"Arial\" font-size=\"8\" font-weight=\"700\">SOS</text>").IsValid.ShouldBeTrue();
        Clean("<title>Car (blue)</title>").IsValid.ShouldBeTrue();
        Clean("<g>loose text</g>").IsValid.ShouldBeFalse();
    }

    [Fact]
    public void ADocumentThatIsNestedTooDeepIsRefused()
    {
        var deep = string.Concat(Enumerable.Repeat("<g>", 120)) + string.Concat(Enumerable.Repeat("</g>", 120));
        Clean(deep).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void EveryFileOfTheRealPackIsAccepted_AndSanitizingTheOutputChangesNothing()
    {
        var path = Environment.GetEnvironmentVariable("MAP_ICONS_PACK") ?? @"C:\Users\kav_7\Downloads\Map Icons.zip";
        Assert.SkipUnless(File.Exists(path), "The icon pack zip is not on this machine.");

        using var zip = ZipFile.OpenRead(path);
        var files = zip.Entries.Where(e => e.FullName.StartsWith("Map Icons/SVG/", StringComparison.Ordinal) && e.FullName.EndsWith(".svg", StringComparison.Ordinal)).ToList();
        files.Count.ShouldBe(1184);

        var failures = new List<string>();
        var raster = 0;
        var removed = 0;
        var largest = 0;
        foreach (var entry in files)
        {
            using var stream = entry.Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            var result = _sanitizer.Sanitize(buffer.ToArray());
            if (!result.IsValid)
            {
                failures.Add($"{entry.Name}: {string.Join("; ", result.Errors)}");
                continue;
            }
            if (result.HasRasterImage) raster++;
            removed += result.Removed.Count;
            largest = Math.Max(largest, result.Content.Length);

            var again = _sanitizer.Sanitize(result.Content);
            if (!again.IsValid || !again.Content.SequenceEqual(result.Content))
            {
                failures.Add($"{entry.Name}: not stable when sanitized twice");
            }
        }

        failures.Take(10).ShouldBeEmpty(string.Join(Environment.NewLine, failures.Take(10)));
        raster.ShouldBe(72);   // 18 icons x 4 colours embed a PNG
        removed.ShouldBe(0);   // the pack has nothing the cleaner should have to take out
        largest.ShouldBeLessThanOrEqualTo(SvgIconSanitizer.MaxBytes);
    }
}
