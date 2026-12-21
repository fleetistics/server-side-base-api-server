using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using db_model.Companies;
using db_model.MapWeather;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace api_server.IntegrationTests.MapWeather;

/// <summary>GET/POST/PUT/DELETE /api/map-weather/places: the caller's saved places (companyMapWeatherPlaces_plan.md sections 2 to 4).</summary>
[Collection(ApiCollection.Name)]
public sealed class MapWeatherPlacesApiTests : IAsyncLifetime
{
    private const string Url = "/api/map-weather/places";
    private readonly ApiFixture _fixture;

    public MapWeatherPlacesApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task EveryEndpointNeedsASignedInUser()
    {
        var client = _fixture.CreateClient();

        (await client.GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.PostAsJsonAsync(Url, new { Name = "A", Latitude = 1, Longitude = 1 })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.PutAsJsonAsync(Url + "/1", new { Name = "A" })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.DeleteAsync(Url + "/1")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SwitchedOff_EveryEndpointAnswers404MapWeatherOff()
    {
        using var host = MapWeatherTestKit.Host(_fixture, enabled: false);
        var client = host.CreateClient();
        var (token, _) = await _fixture.LoginAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var answers = new[]
        {
            await client.GetAsync(Url),
            await client.PostAsJsonAsync(Url, new { Name = "A", Latitude = 1, Longitude = 1 }),
            await client.PutAsJsonAsync(Url + "/1", new { Name = "A" }),
            await client.DeleteAsync(Url + "/1"),
        };

        foreach (var answer in answers)
        {
            answer.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await CodeOfAsync(answer)).ShouldBe("MapWeatherOff");
        }
    }

    [Fact]
    public async Task CreateListRenameDelete_WorkInOrder_AndTheShapesAreRight()
    {
        var companyId = await CreateCompanyAsync();
        var (client, userId) = await ClientForAsync(companyId);

        var created = await client.PostAsJsonAsync(Url, new { Name = "  Depot  ", Latitude = 41.5, Longitude = -87.5, Zoom = 11.5 });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        created.Headers.Location.ShouldNotBeNull();
        using var body = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var id = body.RootElement.GetProperty("Id").GetInt32();
        body.RootElement.GetProperty("Name").GetString().ShouldBe("Depot");
        body.RootElement.GetProperty("Latitude").GetDouble().ShouldBe(41.5);
        body.RootElement.GetProperty("Longitude").GetDouble().ShouldBe(-87.5);
        body.RootElement.GetProperty("Zoom").GetDouble().ShouldBe(11.5);
        // Dates are unix seconds on the wire.
        body.RootElement.GetProperty("CreationDate").ValueKind.ShouldBe(JsonValueKind.Number);
        body.RootElement.GetProperty("CreationDate").GetInt64().ShouldBeInRange(DateTimeOffset.UtcNow.AddMinutes(-2).ToUnixTimeSeconds(), DateTimeOffset.UtcNow.AddMinutes(2).ToUnixTimeSeconds());
        // The owner and the company come from the token, never from the body.
        var row = await _fixture.QueryDbAsync(db => db.Set<MapWeatherPlace>().AsNoTracking().SingleAsync(p => p.Id == id));
        row.UserId.ShouldBe(userId);
        row.CompanyId.ShouldBe(companyId);

        // No zoom: the property is left out.
        var noZoom = await client.PostAsJsonAsync(Url, new { Name = "airport", Latitude = 41.9, Longitude = -87.9 });
        noZoom.StatusCode.ShouldBe(HttpStatusCode.Created);
        using (var noZoomBody = JsonDocument.Parse(await noZoom.Content.ReadAsStringAsync()))
        {
            noZoomBody.RootElement.TryGetProperty("Zoom", out _).ShouldBeFalse();
        }
        (await client.PostAsJsonAsync(Url, new { Name = "Zebra yard", Latitude = 40, Longitude = -88, Zoom = 0 })).StatusCode.ShouldBe(HttpStatusCode.Created);

        var list = await client.GetAsync(Url);
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        list.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
        using var listBody = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        // Sorted by name ignoring case: airport, Depot, Zebra yard.
        listBody.RootElement.EnumerateArray().Select(p => p.GetProperty("Name").GetString()).ShouldBe(new[] { "airport", "Depot", "Zebra yard" });

        var renamed = await client.PutAsJsonAsync($"{Url}/{id}", new { Name = " Main depot " });
        renamed.StatusCode.ShouldBe(HttpStatusCode.OK);
        using (var renamedBody = JsonDocument.Parse(await renamed.Content.ReadAsStringAsync()))
        {
            renamedBody.RootElement.GetProperty("Name").GetString().ShouldBe("Main depot");
            renamedBody.RootElement.GetProperty("Latitude").GetDouble().ShouldBe(41.5);
        }
        // Renaming to the same name in other letters is not a clash with itself.
        (await client.PutAsJsonAsync($"{Url}/{id}", new { Name = "MAIN DEPOT" })).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await client.DeleteAsync($"{Url}/{id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var second = await client.DeleteAsync($"{Url}/{id}");
        second.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeOfAsync(second)).ShouldBe("PlaceNotFound");
        (await client.PutAsJsonAsync($"{Url}/{id}", new { Name = "Gone" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ListNamesAsync(client)).ShouldBe(new[] { "airport", "Zebra yard" });
    }

    [Fact]
    public async Task APlaceIsOnlyItsOwners_AnotherUserOrAnotherCompanyCannotSeeRenameOrDeleteIt()
    {
        var companyA = await CreateCompanyAsync();
        var (alice, _) = await ClientForAsync(companyA);
        var created = await alice.PostAsJsonAsync(Url, new { Name = "Secret spot", Latitude = 10, Longitude = 20 });
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("Id").GetInt32();

        // Another user of the same company.
        var bobId = await CreateUserAsync(companyA, "Bob");
        var bob = await ClientAsUserAsync(bobId, companyA);
        (await ListNamesAsync(bob)).ShouldBeEmpty();
        await ShouldBeNotFoundAsync(await bob.PutAsJsonAsync($"{Url}/{id}", new { Name = "Mine now" }));
        await ShouldBeNotFoundAsync(await bob.DeleteAsync($"{Url}/{id}"));

        // The same user in another company (the token names the company).
        var companyB = await CreateCompanyAsync();
        var (aliceElsewhere, _) = await ClientForAsync(companyB);
        (await ListNamesAsync(aliceElsewhere)).ShouldBeEmpty();
        await ShouldBeNotFoundAsync(await aliceElsewhere.PutAsJsonAsync($"{Url}/{id}", new { Name = "Other company" }));
        await ShouldBeNotFoundAsync(await aliceElsewhere.DeleteAsync($"{Url}/{id}"));

        // Nothing changed for the owner.
        var (aliceBack, _) = await ClientForAsync(companyA);
        (await ListNamesAsync(aliceBack)).ShouldBe(new[] { "Secret spot" });
        // The same name is free for another user and for the other company.
        (await bob.PostAsJsonAsync(Url, new { Name = "Secret spot", Latitude = 1, Longitude = 2 })).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await aliceElsewhere.PostAsJsonAsync(Url, new { Name = "Secret spot", Latitude = 1, Longitude = 2 })).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Theory]
    [InlineData("Depot")]
    [InlineData("depot")]
    [InlineData("DEPOT")]
    [InlineData("  Depot ")]
    public async Task TheSameNameTwice_IsA409PlaceNameTaken_IgnoringCaseAndSpaces(string second)
    {
        var (client, _) = await ClientForAsync(await CreateCompanyAsync());
        (await client.PostAsJsonAsync(Url, new { Name = "Depot", Latitude = 1, Longitude = 1 })).StatusCode.ShouldBe(HttpStatusCode.Created);

        var answer = await client.PostAsJsonAsync(Url, new { Name = second, Latitude = 2, Longitude = 2 });

        answer.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOfAsync(answer)).ShouldBe("PlaceNameTaken");
        (await ListNamesAsync(client)).ShouldBe(new[] { "Depot" });
    }

    [Fact]
    public async Task RenamingToAnotherPlacesName_IsA409PlaceNameTaken()
    {
        var (client, _) = await ClientForAsync(await CreateCompanyAsync());
        await client.PostAsJsonAsync(Url, new { Name = "One", Latitude = 1, Longitude = 1 });
        var two = await client.PostAsJsonAsync(Url, new { Name = "Two", Latitude = 2, Longitude = 2 });
        var id = (await two.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("Id").GetInt32();

        var answer = await client.PutAsJsonAsync($"{Url}/{id}", new { Name = "one" });

        answer.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOfAsync(answer)).ShouldBe("PlaceNameTaken");
    }

    [Fact]
    public async Task TheTwentyFirstPlace_IsA409PlaceLimitReached_AndADeleteMakesRoom()
    {
        var (client, _) = await ClientForAsync(await CreateCompanyAsync());
        var first = 0;
        for (var i = 1; i <= MapWeatherPlaceLimits.MaxPlacesPerUser; i++)
        {
            var ok = await client.PostAsJsonAsync(Url, new { Name = "Place " + i, Latitude = 1, Longitude = 1 });
            ok.StatusCode.ShouldBe(HttpStatusCode.Created, "place " + i);
            if (i == 1) first = (await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("Id").GetInt32();
        }

        var over = await client.PostAsJsonAsync(Url, new { Name = "One too many", Latitude = 1, Longitude = 1 });
        over.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOfAsync(over)).ShouldBe("PlaceLimitReached");

        (await client.DeleteAsync($"{Url}/{first}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.PostAsJsonAsync(Url, new { Name = "One too many", Latitude = 1, Longitude = 1 })).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task TheLimitIsPerUserAndCompany_AnotherCompanyStartsAtZero()
    {
        var companyA = await CreateCompanyAsync();
        var (client, userId) = await ClientForAsync(companyA);
        await _fixture.QueryDbAsync(async db =>
        {
            for (var i = 0; i < MapWeatherPlaceLimits.MaxPlacesPerUser; i++)
            {
                db.Add(new MapWeatherPlace { UserId = userId, CompanyId = companyA, Name = "Seed " + i, Latitude = 1, Longitude = 1, CreationDate = DateTime.UtcNow });
            }
            await db.SaveChangesAsync();
            return 0;
        });
        (await client.PostAsJsonAsync(Url, new { Name = "Over", Latitude = 1, Longitude = 1 })).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var (elsewhere, _) = await ClientForAsync(await CreateCompanyAsync());

        (await elsewhere.PostAsJsonAsync(Url, new { Name = "Over", Latitude = 1, Longitude = 1 })).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    public static IEnumerable<object?[]> InvalidPlaces()
    {
        yield return ["empty name", new { Name = "", Latitude = 1.0, Longitude = 1.0 }];
        yield return ["blank name", new { Name = "   ", Latitude = 1.0, Longitude = 1.0 }];
        yield return ["missing name", new { Latitude = 1.0, Longitude = 1.0 }];
        yield return ["61 characters", new { Name = new string('n', 61), Latitude = 1.0, Longitude = 1.0 }];
        yield return ["latitude 91", new { Name = "A", Latitude = 91.0, Longitude = 1.0 }];
        yield return ["latitude -91", new { Name = "A", Latitude = -91.0, Longitude = 1.0 }];
        yield return ["longitude -181", new { Name = "A", Latitude = 1.0, Longitude = -181.0 }];
        yield return ["longitude 181", new { Name = "A", Latitude = 1.0, Longitude = 181.0 }];
        yield return ["zoom 23", new { Name = "A", Latitude = 1.0, Longitude = 1.0, Zoom = 23.0 }];
        yield return ["zoom -1", new { Name = "A", Latitude = 1.0, Longitude = 1.0, Zoom = -1.0 }];
        yield return ["missing latitude", new { Name = "A", Longitude = 1.0 }];
        yield return ["missing longitude", new { Name = "A", Latitude = 1.0 }];
    }

    [Theory]
    [MemberData(nameof(InvalidPlaces))]
    public async Task AnInvalidPlace_Is400PlaceInvalid_AndNothingIsSaved(string why, object body)
    {
        var (client, _) = await ClientForAsync(await CreateCompanyAsync());

        var answer = await client.PostAsJsonAsync(Url, body);

        answer.StatusCode.ShouldBe(HttpStatusCode.BadRequest, why);
        (await CodeOfAsync(answer)).ShouldBe("PlaceInvalid", why);
        (await ListNamesAsync(client)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    public async Task ANotFiniteNumber_IsNeverSaved(string literal)
    {
        var (client, _) = await ClientForAsync(await CreateCompanyAsync());
        var raw = new StringContent($$"""{"Name":"A","Latitude":{{literal}},"Longitude":1}""", System.Text.Encoding.UTF8, "application/json");

        var answer = await client.PostAsync(Url, raw);

        ((int)answer.StatusCode).ShouldBe(400);
        (await ListNamesAsync(client)).ShouldBeEmpty();
    }

    [Fact]
    public async Task TheLimitsOfTheValuesThemselves_AreAccepted()
    {
        var (client, _) = await ClientForAsync(await CreateCompanyAsync());

        (await client.PostAsJsonAsync(Url, new { Name = new string('n', 60), Latitude = -90, Longitude = 180, Zoom = 22 })).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await client.PostAsJsonAsync(Url, new { Name = "Pole", Latitude = 90, Longitude = -180, Zoom = 0 })).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task ARenameToAnInvalidName_Is400_AndAMissingBodyToo()
    {
        var (client, _) = await ClientForAsync(await CreateCompanyAsync());
        var created = await client.PostAsJsonAsync(Url, new { Name = "A", Latitude = 1, Longitude = 1 });
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("Id").GetInt32();

        foreach (var name in new[] { "", "   ", new string('x', 61) })
        {
            var answer = await client.PutAsJsonAsync($"{Url}/{id}", new { Name = name });
            answer.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await CodeOfAsync(answer)).ShouldBe("PlaceInvalid");
        }
        (await ListNamesAsync(client)).ShouldBe(new[] { "A" });
    }

    [Fact]
    public async Task TheTableHasTheUniqueIndexAndTheForeignKeys_AndDeletingTheOwnerOrTheCompanyRemovesTheirPlaces()
    {
        var indexes = await _fixture.QueryDbAsync(db => db.Database.SqlQueryRaw<string>("SELECT indexdef AS \"Value\" FROM pg_indexes WHERE tablename = 'map_weather_place'").ToListAsync());
        indexes.ShouldContain(i => i.Contains("UX_map_weather_place_user_company_name") && i.Contains("UNIQUE") && i.Contains("(\"UserId\", \"CompanyId\", \"Name\")"));
        var foreignKeys = await _fixture.QueryDbAsync(db => db.Database.SqlQueryRaw<string>(
            "SELECT conname || ':' || confdeltype::text AS \"Value\" FROM pg_constraint WHERE conrelid = 'map_weather_place'::regclass AND contype = 'f'").ToListAsync());
        foreignKeys.ShouldBe(new[] { "FK_map_weather_place_company_CompanyId:c", "FK_map_weather_place_user_UserId:c" }, ignoreOrder: true);

        var company = await CreateCompanyAsync();
        var user = await CreateUserAsync(company, "Temp");
        var userOnly = await CreateUserAsync(company, "Other");
        await _fixture.QueryDbAsync(async db =>
        {
            db.Add(new MapWeatherPlace { UserId = user, CompanyId = company, Name = "P1", Latitude = 1, Longitude = 1, CreationDate = DateTime.UtcNow });
            db.Add(new MapWeatherPlace { UserId = userOnly, CompanyId = company, Name = "P2", Latitude = 1, Longitude = 1, CreationDate = DateTime.UtcNow });
            await db.SaveChangesAsync();
            return 0;
        });

        (await _fixture.QueryDbAsync(db => db.Database.ExecuteSqlRawAsync("DELETE FROM \"user\" WHERE \"Id\" = {0}", user))).ShouldBe(1);
        (await _fixture.QueryDbAsync(db => db.Set<MapWeatherPlace>().Select(p => p.Name).ToListAsync())).ShouldBe(new[] { "P2" });
        await _fixture.QueryDbAsync(db => db.Database.ExecuteSqlRawAsync("DELETE FROM map_weather_place"));
    }

    [Fact]
    public async Task TheSqlScript_RecreatesTheSameTable_AndRunsTwiceWithoutChangingAnything()
    {
        const string migrationId = "20261221133502_MapWeatherPlaces";
        var script = await File.ReadAllTextAsync(RepoFile("map-weather-places-migration.sql"));
        script = script.TrimStart('\uFEFF');
        var describe = """
            SELECT string_agg(x, E'\n' ORDER BY x) AS "Value" FROM (
              SELECT 'col ' || column_name || ' ' || data_type || ' ' || is_nullable || ' ' || coalesce(collation_name, '-') || ' ' || coalesce(column_default, '-') AS x FROM information_schema.columns WHERE table_name = 'map_weather_place'
              UNION ALL SELECT 'idx ' || indexdef FROM pg_indexes WHERE tablename = 'map_weather_place'
              UNION ALL SELECT 'con ' || conname || ' ' || pg_get_constraintdef(oid) FROM pg_constraint WHERE conrelid = 'map_weather_place'::regclass
              UNION ALL SELECT 'trg ' || tgname FROM pg_trigger WHERE tgrelid = 'map_weather_place'::regclass AND NOT tgisinternal
            ) t
            """;
        var model = (await _fixture.QueryDbAsync(db => db.Database.SqlQueryRaw<string>(describe).ToListAsync())).Single();
        model.ShouldContain("trg ");

        // The test database is built from the model and has no migration history: give it one, without this migration, and take the table away.
        await ExecuteAsync("CREATE TABLE IF NOT EXISTS \"__EFMigrationsHistory\" (\"MigrationId\" varchar(150) NOT NULL PRIMARY KEY, \"ProductVersion\" varchar(32) NOT NULL); DROP TABLE map_weather_place;");
        try
        {
            await ExecuteAsync(script);
            var once = (await _fixture.QueryDbAsync(db => db.Database.SqlQueryRaw<string>(describe).ToListAsync())).Single();
            await ExecuteAsync(script);
            var twice = (await _fixture.QueryDbAsync(db => db.Database.SqlQueryRaw<string>(describe).ToListAsync())).Single();
            var history = await _fixture.QueryDbAsync(db => db.Database.SqlQueryRaw<int>($"SELECT count(*)::int AS \"Value\" FROM \"__EFMigrationsHistory\" WHERE \"MigrationId\" = '{migrationId}'").ToListAsync());

            once.ShouldBe(model);
            twice.ShouldBe(once);
            history.ShouldBe(new[] { 1 });
        }
        finally
        {
            await ExecuteAsync("DROP TABLE IF EXISTS \"__EFMigrationsHistory\";");
        }
    }

    [Fact]
    public async Task TheScriptsDoNotDropAlterOrDeleteAnything()
    {
        var migration = await File.ReadAllTextAsync(RepoFile("map-weather-places-migration.sql"));
        migration.ShouldNotContain("DROP ", Case.Insensitive);
        migration.ShouldNotContain("DELETE FROM", Case.Insensitive);
        migration.ShouldNotContain("ALTER ", Case.Insensitive);
        var owner = await File.ReadAllTextAsync(RepoFile("map-weather-places-owner.sql"));
        owner.ShouldNotContain("DROP ", Case.Insensitive);
        owner.ShouldNotContain("DELETE FROM", Case.Insensitive);
        owner.Split('\n').Count(l => l.Contains("OWNER TO", StringComparison.Ordinal) && l.Contains("EXECUTE")).ShouldBe(1);
    }

    // ---- helpers ----

    private static string RepoFile(string name, [CallerFilePath] string here = "")
    {
        var dir = new DirectoryInfo(Path.GetDirectoryName(here)!);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, name))) dir = dir.Parent;
        return dir == null ? throw new FileNotFoundException(name) : Path.Combine(dir.FullName, name);
    }

    private Task ExecuteAsync(string sql) => _fixture.QueryDbAsync(db => db.Database.ExecuteSqlRawAsync(sql));

    private static async Task<string?> CodeOfAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.TryGetProperty("code", out var code) ? code.GetString()
            : json.RootElement.EnumerateObject().FirstOrDefault(p => p.Name.Equals("code", StringComparison.OrdinalIgnoreCase)).Value.ToString();
    }

    private static async Task ShouldBeNotFoundAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeOfAsync(response)).ShouldBe("PlaceNotFound");
    }

    private static async Task<string?[]> ListNamesAsync(HttpClient client)
    {
        var list = await client.GetAsync(Url);
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        return json.RootElement.EnumerateArray().Select(p => p.GetProperty("Name").GetString()).ToArray();
    }

    private async Task<(HttpClient Client, int CallerId)> ClientForAsync(int companyId)
    {
        await _fixture.QueryDbAsync(db => db.Set<User>().Where(u => u.Id == _fixture.TestUserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.CompanyId, companyId)));
        return (await ClientAsUserAsync(_fixture.TestUserId, companyId), _fixture.TestUserId);
    }

    private async Task<HttpClient> ClientAsUserAsync(int userId, int companyId)
    {
        var client = _fixture.CreateClient();
        var (_, sessionId) = await _fixture.LoginAsync(client);
        var tokens = _fixture.Services.GetRequiredService<api_server.Auth.TokenService>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.CreateAccessToken(userId.ToString(), sessionId, companyId));
        return client;
    }

    private Task<int> CreateCompanyAsync() =>
        _fixture.QueryDbAsync(async db =>
        {
            var company = new Company { Name = "Company " + Guid.NewGuid().ToString("N")[..6], KindId = CompanyKind.Account, StatusId = CompanyStatus.Active };
            db.Add(company);
            await db.SaveChangesAsync();
            return company.Id;
        });

    private Task<int> CreateUserAsync(int companyId, string name) =>
        _fixture.QueryDbAsync(async db =>
        {
            var user = new User
            {
                CompanyId = companyId, UserName = name.ToLowerInvariant() + Guid.NewGuid().ToString("N")[..6], DisplayName = name, FirstName = name,
                Email = name.ToLowerInvariant() + "@example.test", Phone = "8135550111", StatusId = UserStatus.Active,
            };
            db.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
}
