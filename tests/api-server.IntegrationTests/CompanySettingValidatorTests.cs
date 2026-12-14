using api_server.CompanySettings;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>The pure rules of each company setting value (no database, no host).</summary>
public sealed class CompanySettingValidatorTests
{
    private static string Hours(params (int Day, bool Open, string Opens, string Closes)[] days) =>
        "[" + string.Join(",", days.Select(d => $"{{\"Day\":{d.Day},\"Open\":{(d.Open ? "true" : "false")},\"Opens\":\"{d.Opens}\",\"Closes\":\"{d.Closes}\"}}")) + "]";

    private static string WeekHours(Func<int, (bool Open, string Opens, string Closes)>? change = null) =>
        Hours(Enumerable.Range(0, 7).Select(d => { var (o, a, c) = change?.Invoke(d) ?? (d is not 0, "08:00", "17:00"); return (d, o, a, c); }).ToArray());

    [Theory]
    [InlineData("units", "\"Standard\"")]
    [InlineData("units", "\"Metric\"")]
    [InlineData("timeZone", "\"America/Phoenix\"")]
    [InlineData("timeZone", "\"UTC\"")]
    [InlineData("dateFormat", "\"MM/DD/YYYY\"")]
    [InlineData("dateFormat", "\"DD/MM/YYYY\"")]
    [InlineData("dateFormat", "\"YYYY-MM-DD\"")]
    public void Valid_SimpleChoices_AreAccepted(string name, string json)
    {
        var check = CompanySettingValidator.Validate(name, json);
        check.Ok.ShouldBeTrue(check.Reason);
        check.Canonical.ShouldBe(json);
    }

    [Theory]
    [InlineData("units", "\"metric\"")]
    [InlineData("units", "\"Imperial\"")]
    [InlineData("units", "1")]
    [InlineData("units", "null")]
    [InlineData("timeZone", "\"Europe/Paris\"")]
    [InlineData("timeZone", "\"america/new_york\"")]
    [InlineData("timeZone", "5")]
    [InlineData("dateFormat", "\"mm/dd/yyyy\"")]
    [InlineData("dateFormat", "\"DD-MM-YYYY\"")]
    [InlineData("units", "not json")]
    [InlineData("units", "")]
    public void Invalid_SimpleChoices_AreRefused(string name, string json)
    {
        var check = CompanySettingValidator.Validate(name, json);
        check.Ok.ShouldBeFalse();
        check.Reason.ShouldNotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("0", "0")]
    [InlineData("7.5", "7.5")]
    [InlineData("7.500", "7.5")]
    [InlineData("99.999", "99.999")]
    [InlineData("10", "10")]
    public void TaxRate_Valid_IsStoredCanonically(string json, string canonical)
    {
        var check = CompanySettingValidator.Validate("taxRate", json);
        check.Ok.ShouldBeTrue(check.Reason);
        check.Canonical.ShouldBe(canonical);
    }

    [Theory]
    [InlineData("-0.1")]
    [InlineData("100")]
    [InlineData("150")]
    [InlineData("7.5555")]
    [InlineData("\"7.5\"")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("1e400")]
    public void TaxRate_Invalid_IsRefused(string json)
    {
        CompanySettingValidator.Validate("taxRate", json).Ok.ShouldBeFalse();
    }

    [Fact]
    public void BusinessHours_Valid_IsStoredSortedByDay()
    {
        var reversed = Hours(Enumerable.Range(0, 7).Reverse().Select(d => (d, d is not 0, "08:00", "17:00")).ToArray());

        var check = CompanySettingValidator.Validate("businessHours", reversed);

        check.Ok.ShouldBeTrue(check.Reason);
        check.Canonical.ShouldBe(Hours(Enumerable.Range(0, 7).Select(d => (d, d is not 0, "08:00", "17:00")).ToArray()));
    }

    [Fact]
    public void BusinessHours_ClosedDayMayHaveAnyWellFormedTimes()
    {
        CompanySettingValidator.Validate("businessHours", WeekHours(d => (false, "18:00", "07:00"))).Ok.ShouldBeTrue();
    }

    [Fact]
    public void BusinessHours_OpenDayMustOpenBeforeItCloses_AndNamesTheDay()
    {
        var equal = CompanySettingValidator.Validate("businessHours", WeekHours(d => (true, "08:00", d == 1 ? "08:00" : "17:00")));
        equal.Ok.ShouldBeFalse();
        equal.Reason.ShouldContain("Monday");

        CompanySettingValidator.Validate("businessHours", WeekHours(d => (true, "18:00", "07:00"))).Ok.ShouldBeFalse();
    }

    [Fact]
    public void BusinessHours_WrongShape_IsRefused()
    {
        var six = Hours(Enumerable.Range(0, 6).Select(d => (d, true, "08:00", "17:00")).ToArray());
        var eight = Hours(Enumerable.Range(0, 7).Select(d => (d, true, "08:00", "17:00")).Append((0, true, "08:00", "17:00")).ToArray());
        var duplicate = Hours(Enumerable.Range(0, 7).Select(d => (d == 6 ? 5 : d, true, "08:00", "17:00")).ToArray());
        var dayOutOfRange = Hours(Enumerable.Range(0, 7).Select(d => (d == 6 ? 7 : d, true, "08:00", "17:00")).ToArray());
        var negativeDay = Hours(Enumerable.Range(0, 7).Select(d => (d == 0 ? -1 : d, true, "08:00", "17:00")).ToArray());
        foreach (var json in new[] { six, eight, duplicate, dayOutOfRange, negativeDay, "{}", "\"x\"", "null", "[1,2,3,4,5,6,7]" })
        {
            CompanySettingValidator.Validate("businessHours", json).Ok.ShouldBeFalse(json);
        }
    }

    [Theory]
    [InlineData("7:00")]
    [InlineData("24:00")]
    [InlineData("08:60")]
    [InlineData("8:00 AM")]
    [InlineData("")]
    public void BusinessHours_BadTime_IsRefused(string time)
    {
        CompanySettingValidator.Validate("businessHours", WeekHours(d => (true, d == 2 ? time : "08:00", "17:00"))).Ok.ShouldBeFalse();
    }

    [Fact]
    public void BusinessHours_MissingOrExtraProperty_IsRefused()
    {
        var missing = "[" + string.Join(",", Enumerable.Range(0, 7).Select(d => $"{{\"Day\":{d},\"Open\":true,\"Opens\":\"08:00\"}}")) + "]";
        var extra = "[" + string.Join(",", Enumerable.Range(0, 7).Select(d => $"{{\"Day\":{d},\"Open\":true,\"Opens\":\"08:00\",\"Closes\":\"17:00\",\"Note\":\"x\"}}")) + "]";
        var openAsString = "[" + string.Join(",", Enumerable.Range(0, 7).Select(d => $"{{\"Day\":{d},\"Open\":\"true\",\"Opens\":\"08:00\",\"Closes\":\"17:00\"}}")) + "]";
        CompanySettingValidator.Validate("businessHours", missing).Ok.ShouldBeFalse();
        CompanySettingValidator.Validate("businessHours", extra).Ok.ShouldBeFalse();
        CompanySettingValidator.Validate("businessHours", openAsString).Ok.ShouldBeFalse();
    }

    [Fact]
    public void SupportedTimeZones_ArePinned_AndKnownToTheHost()
    {
        SupportedTimeZones.Ids.ShouldBe(["America/New_York", "America/Chicago", "America/Denver", "America/Phoenix", "America/Los_Angeles", "America/Anchorage", "Pacific/Honolulu", "UTC"]);
        foreach (var id in SupportedTimeZones.Ids) TimeZoneInfo.FindSystemTimeZoneById(id).ShouldNotBeNull();
    }

    [Fact]
    public void Names_AreTheFixedList()
    {
        CompanySettingNames.All.ShouldBe(["units", "timeZone", "dateFormat", "businessHours", "taxRate"]);
        CompanySettingNames.IsKnown("Units").ShouldBeFalse();
    }
}
