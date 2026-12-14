using System.Runtime.CompilerServices;
using System.Text.Json;
using api_server.MapIcons;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>
/// <see cref="MapIconResolver"/> against <c>tests/MapIconResolution.fixture.json</c>, the case list the client's resolver must pass as well
/// (companyMapIcons_spec.md section 5). No database: it is a pure function.
/// </summary>
public sealed class MapIconResolverTests
{
    private sealed record FixtureRow(int Id, int? CompanyId, short CategoryId, short? KindId, short? StateId);
    private sealed record FixtureInput(int? CompanyId, short CategoryId, short? KindId, short? StateId);
    private sealed record FixtureExpect(int Id, int Step);
    private sealed record FixtureCase(string Name, List<FixtureRow> Rows, FixtureInput Input, FixtureExpect? Expect);
    private sealed record Fixture(List<FixtureCase> Cases);

    private static Fixture Load([CallerFilePath] string testFile = "")
    {
        // The fixture sits in the tests folder, one level above this project, whoever builds it.
        var path = Path.Combine(Path.GetDirectoryName(testFile)!, "..", "MapIconResolution.fixture.json");
        return JsonSerializer.Deserialize<Fixture>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    public static TheoryData<string> CaseNames()
    {
        var data = new TheoryData<string>();
        foreach (var c in Load().Cases) data.Add(c.Name);
        return data;
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void TheResolverGivesTheFixturesAnswer(string name)
    {
        var fixture = Load().Cases.Single(c => c.Name == name);

        var result = MapIconResolver.Resolve(
            fixture.Rows.Select(r => new MapIconSlotRow(r.Id, r.CompanyId, r.CategoryId, r.KindId, r.StateId)),
            fixture.Input.CompanyId, fixture.Input.CategoryId, fixture.Input.KindId, fixture.Input.StateId);

        if (fixture.Expect == null)
        {
            result.ShouldBeNull();
        }
        else
        {
            result.ShouldNotBeNull();
            result.Row.Id.ShouldBe(fixture.Expect.Id);
            result.Step.ShouldBe(fixture.Expect.Step);
        }
    }

    [Fact]
    public void TheFixtureCoversEveryStepAndTheNoMatchCase()
    {
        var cases = Load().Cases;
        cases.Select(c => c.Expect?.Step).Where(s => s != null).Distinct().Order().ShouldBe([1, 2, 3, 4, 5, 6, 7, 8]);
        cases.ShouldContain(c => c.Expect == null);
        cases.Select(c => c.Name).Distinct().Count().ShouldBe(cases.Count);   // names identify cases, so they must differ
    }
}
