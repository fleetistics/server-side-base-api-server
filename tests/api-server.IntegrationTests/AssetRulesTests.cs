using System.ComponentModel.DataAnnotations;
using api_server.Assets;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>The pure rules of the asset registry: cleaning of names and codes and the field validators.</summary>
public sealed class AssetRulesTests
{
    [Theory]
    [InlineData("  Truck   01 ", "Truck 01")]
    [InlineData("a\t b", "a b")]
    public void CleanName_TrimsAndCollapsesWhitespace(string input, string expected) => AssetRules.CleanName(input).ShouldBe(expected);

    [Fact]
    public void CleanNames_DropsEmptyAndCaseInsensitiveDuplicates_KeepingFirstSpelling()
    {
        AssetRules.CleanNames(["Ladder", " ", "ladder", "Fire  extinguisher", "FIRE EXTINGUISHER"]).ShouldBe(["Ladder", "Fire extinguisher"]);
        AssetRules.CleanNames(null).ShouldBeEmpty();
    }

    [Fact]
    public void NormalizeCode_Trims() => AssetRules.NormalizeCode("  T-1 ").ShouldBe("T-1");

    [Fact]
    public void Text_EmptyBecomesNull_UpperCases()
    {
        AssetRules.Text("  ").ShouldBeNull();
        AssetRules.Text(" a ").ShouldBe("a");
        AssetRules.Upper(" fl ").ShouldBe("FL");
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("T-1", true)]
    public void Code_RequiresNonBlank(string code, bool ok)
    {
        var r = new List<ValidationResult>();
        AssetRules.Code(r, code);
        (r.Count == 0).ShouldBe(ok);
    }

    [Fact]
    public void Code_TooLong_Fails()
    {
        var r = new List<ValidationResult>();
        AssetRules.Code(r, new string('x', 51));
        r.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("FL", true)]
    [InlineData("fl", true)]
    [InlineData("F", false)]
    [InlineData("F1", false)]
    [InlineData("FLA", false)]
    [InlineData(null, true)]
    public void PlateState_IsTwoLetters(string? value, bool ok)
    {
        var r = new List<ValidationResult>();
        AssetRules.PlateState(r, value);
        (r.Count == 0).ShouldBe(ok);
    }

    [Theory]
    [InlineData(0d, true)]
    [InlineData(1e9, true)]
    [InlineData(-1d, false)]
    [InlineData(1e9 + 1, false)]
    [InlineData(double.NaN, false)]
    [InlineData(double.PositiveInfinity, false)]
    public void Measure_NonNegativeAndBounded(double v, bool ok)
    {
        var r = new List<ValidationResult>();
        AssetRules.Measure(r, "X", v);
        (r.Count == 0).ShouldBe(ok);
    }

    [Fact]
    public void Money_RejectsNegative()
    {
        var r = new List<ValidationResult>();
        AssetRules.Money(r, "X", -0.01m);
        r.Count.ShouldBe(1);
        r.Clear();
        AssetRules.Money(r, "X", 100m);
        r.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(1899, false)]
    [InlineData(1900, true)]
    [InlineData(2199, true)]
    [InlineData(2200, false)]
    public void DateInRange_Bounds(int year, bool ok)
    {
        var r = new List<ValidationResult>();
        AssetRules.DateInRange(r, "D", new DateOnly(year, 6, 1));
        (r.Count == 0).ShouldBe(ok);
    }

    [Fact]
    public void AccessoryNames_LimitsCountAndLength()
    {
        var r = new List<ValidationResult>();
        AssetRules.AccessoryNames(r, Enumerable.Range(0, 101).Select(i => $"item {i}").ToList());
        r.Count.ShouldBeGreaterThan(0);
        r.Clear();
        AssetRules.AccessoryNames(r, [new string('x', 61)]);
        r.Count.ShouldBeGreaterThan(0);
        r.Clear();
        AssetRules.AccessoryNames(r, ["ok", "fine"]);
        r.ShouldBeEmpty();
    }
}
