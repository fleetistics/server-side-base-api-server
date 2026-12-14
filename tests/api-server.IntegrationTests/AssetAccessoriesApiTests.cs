using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>/api/assets/accessories: defaults until the first save, full replace, an empty catalog stays empty, company scoping, concurrency.</summary>
[Collection(ApiCollection.Name)]
public sealed class AccessoryCatalogApiTests : IAsyncLifetime
{
    private const string Url = "/api/assets/accessories";
    private readonly ApiFixture _fixture;
    public AccessoryCatalogApiTests(ApiFixture fixture) => _fixture = fixture;
    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed record Catalog(List<string> Names, List<string> DefaultNames, bool IsCustomized);

    [Fact]
    public async Task WithoutToken_Returns401()
    {
        var c = _fixture.CreateClient();
        (await c.GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await c.PutAsJsonAsync(Url, new { Names = new[] { "a" } })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_BeforeFirstSave_ReturnsDefaults_AndWritesNothing()
    {
        var (c, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var cat = (await c.GetFromJsonAsync<Catalog>(Url))!;
        cat.IsCustomized.ShouldBeFalse();
        cat.Names.Count.ShouldBe(19);
        cat.Names.ShouldBe(cat.DefaultNames);
        var rows = await _fixture.QueryDbAsync(db => db.Database.SqlQueryRaw<int>("select count(*)::int as \"Value\" from asset_accessory_catalog_state").SingleAsync());
        rows.ShouldBe(0);
    }

    [Fact]
    public async Task Put_ReplacesCatalog_CleansNames_AndKeepsOrder()
    {
        var (c, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var r = await c.PutAsJsonAsync(Url, new { Names = new[] { "  Ladder ", "Cones", "ladder" } });
        r.StatusCode.ShouldBe(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var cat = (await r.Content.ReadFromJsonAsync<Catalog>())!;
        cat.IsCustomized.ShouldBeTrue();
        cat.Names.ShouldBe(["Ladder", "Cones"]);
        (await c.GetFromJsonAsync<Catalog>(Url))!.Names.ShouldBe(["Ladder", "Cones"]);
    }

    [Fact]
    public async Task Put_EmptyList_StaysEmpty_NotDefaults_AndRestoreDefaultsWorks()
    {
        var (c, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        (await c.PutAsJsonAsync(Url, new { Names = Array.Empty<string>() })).StatusCode.ShouldBe(HttpStatusCode.OK);
        var cat = (await c.GetFromJsonAsync<Catalog>(Url))!;
        cat.IsCustomized.ShouldBeTrue();
        cat.Names.ShouldBeEmpty();
        var restore = await c.PutAsJsonAsync(Url, new { Names = cat.DefaultNames });
        (await restore.Content.ReadFromJsonAsync<Catalog>())!.Names.Count.ShouldBe(19);
    }

    [Fact]
    public async Task Put_Invalid_Returns400()
    {
        var (c, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        (await c.PutAsJsonAsync(Url, new { Names = new[] { new string('x', 200) } })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await c.PutAsJsonAsync(Url, new { Names = Enumerable.Range(0, 300).Select(i => $"n{i}").ToArray() })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await c.PutAsJsonAsync(Url, new { Names = new[] { "ok", "  " } })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await c.PutAsJsonAsync(Url, new { })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Catalogs_AreScopedPerCompany()
    {
        var (a, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        var (b, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        await a.PutAsJsonAsync(Url, new { Names = new[] { "Only A" } });
        (await b.GetFromJsonAsync<Catalog>(Url))!.IsCustomized.ShouldBeFalse();
        (await a.GetFromJsonAsync<Catalog>(Url))!.Names.ShouldBe(["Only A"]);
    }

    [Fact]
    public async Task ConcurrentPuts_EachEndsOkOrChanged_AndTheCatalogIsOneOfThem()
    {
        var (c, _) = await CompanyTestClients.CreateAdministratorAsync(_fixture);
        for (var round = 0; round < 5; round++)
        {
            var tasks = Enumerable.Range(0, 6).Select(i => c.PutAsJsonAsync(Url, new { Names = new[] { $"x{i}", "shared" } })).ToArray();
            var rs = await Task.WhenAll(tasks);
            foreach (var r in rs) new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }.ShouldContain(r.StatusCode, await r.Content.ReadAsStringAsync());
            rs.Any(r => r.StatusCode == HttpStatusCode.OK).ShouldBeTrue();
            var names = (await c.GetFromJsonAsync<Catalog>(Url))!.Names;
            names.Count.ShouldBe(2);
            names.ShouldContain("shared");
        }
    }
}
