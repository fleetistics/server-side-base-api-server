using System.IO.Compression;
using System.Text;
using api_server.MapIcons;
using db_model.MapIcons;
using db_model.WeatherAlerts;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>
/// The weather category of the map icons (companyMapWeatherIcons_plan.md): the catalog (a map icon kind per alert kind, a state per level), the default rows that
/// colour an alert's icon by its level, and how the resolver treats them. The first group needs no database; the last two read the seeded tables.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MapIconWeatherCatalogTests : IAsyncLifetime
{
    private readonly ApiFixture _fixture;

    public MapIconWeatherCatalogTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static IReadOnlyList<MapIconDefaults.Slot> WeatherSlots => [.. MapIconDefaults.All.Where(s => s.CategoryId == MapIconCategory.Weather)];

    private static List<short> ConstantsOf(Type type) =>
        [.. type.GetFields().Where(f => f.IsLiteral && f.FieldType == typeof(short)).Select(f => (short)f.GetRawConstantValue()!)];

    // ---- the catalog ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void EveryAlertKindAndLevelHasOneEntry_WithTheIdArithmeticTheClientsRelyOn()
    {
        MapIconWeatherCatalog.Kinds.Select(k => k.AlertKindId).Order().ShouldBe(ConstantsOf(typeof(WeatherAlertEventKind)).Order());
        MapIconWeatherCatalog.Levels.Select(l => l.LevelId).Order().ShouldBe(ConstantsOf(typeof(WeatherAlertLevel)).Order());
        MapIconWeatherCatalog.Kinds.Count.ShouldBe(23);
        MapIconWeatherCatalog.Levels.Count.ShouldBe(6);

        MapIconWeatherCatalog.KindId(WeatherAlertEventKind.Tornado).ShouldBe((short)201);
        MapIconWeatherCatalog.KindId(WeatherAlertEventKind.General).ShouldBe((short)223);
        MapIconWeatherCatalog.StateId(WeatherAlertLevel.Emergency).ShouldBe((short)201);
        MapIconWeatherCatalog.StateId(WeatherAlertLevel.Other).ShouldBe((short)206);

        MapIconWeatherCatalog.Kinds.Select(k => k.Key).Distinct().Count().ShouldBe(23);
        MapIconWeatherCatalog.Levels.Select(l => l.Key).Distinct().Count().ShouldBe(6);
        MapIconWeatherCatalog.Kinds.ShouldAllBe(k => System.Text.RegularExpressions.Regex.IsMatch(k.Key, "^[a-z]+(_[a-z]+)*$"));
        // the ids must stay clear of the asset (1 to 10) and asset alert (101, 102) kinds
        MapIconWeatherCatalog.Kinds.ShouldAllBe(k => MapIconWeatherCatalog.KindId(k.AlertKindId) > MapIconKind.EngineFault);
    }

    // ---- the default rows --------------------------------------------------------------------------------------------------------

    [Fact]
    public void TheSeedHasAnExactRowPerKindAndLevel_ALevelRowEach_AndOneCategoryRow_AndNoKindOnlyRow()
    {
        var slots = WeatherSlots;
        slots.Count.ShouldBe(145);
        slots.Select(s => (s.KindId, s.StateId)).Distinct().Count().ShouldBe(145);

        foreach (var (alertKind, _, _) in MapIconWeatherCatalog.Kinds)
        {
            var kindId = MapIconWeatherCatalog.KindId(alertKind);
            slots.Where(s => s.KindId == kindId).Select(s => s.StateId).Order().ShouldBe(MapIconWeatherCatalog.Levels.Select(l => (short?)MapIconWeatherCatalog.StateId(l.LevelId)).Order());
        }
        // a platform kind-only row would beat every level row of the kind in the resolver, so the colour could not follow the level
        slots.Any(s => s.KindId != null && s.StateId == null).ShouldBeFalse();
        slots.Count(s => s.KindId == null && s.StateId != null).ShouldBe(6);
        slots.Count(s => s.KindId == null && s.StateId == null).ShouldBe(1);
    }

    [Fact]
    public void TheColourFollowsTheLevel()
    {
        MapIconDefaults.WeatherColorOf(WeatherAlertLevel.Emergency).ShouldBe(MapIconColor.Red);
        MapIconDefaults.WeatherColorOf(WeatherAlertLevel.Warning).ShouldBe(MapIconColor.Red);
        MapIconDefaults.WeatherColorOf(WeatherAlertLevel.Watch).ShouldBe(MapIconColor.Orange);
        MapIconDefaults.WeatherColorOf(WeatherAlertLevel.Advisory).ShouldBe(MapIconColor.Blue);
        MapIconDefaults.WeatherColorOf(WeatherAlertLevel.Statement).ShouldBe(MapIconColor.Blue);
        MapIconDefaults.WeatherColorOf(WeatherAlertLevel.Other).ShouldBe(MapIconColor.Black);

        foreach (var slot in WeatherSlots.Where(s => s.StateId != null))
        {
            var level = (short)(slot.StateId!.Value - MapIconWeatherCatalog.IdOffset);
            slot.ColorId.ShouldBe(MapIconDefaults.WeatherColorOf(level), $"{slot.IconCode} at level {level}");
        }
        WeatherSlots.Single(s => s.KindId == null && s.StateId == null).ColorId.ShouldBe(MapIconColor.Black);
    }

    [Fact]
    public void EveryKindHasSixDrawings_ByTheWeatherPrefix_AndTheFallbackIsTheGenericOne()
    {
        MapIconDefaults.WeatherIcons.Select(w => w.KindKey).Order().ShouldBe(MapIconWeatherCatalog.Kinds.Select(k => k.Key).Order());
        MapIconDefaults.WeatherIcons.ShouldAllBe(w => w.LevelCodes.Length == 6 && w.LevelCodes.All(c => c.StartsWith("wx-")));
        MapIconDefaults.WeatherFallbackIconCode.ShouldBe("wx-weather");
        WeatherSlots.Where(s => s.KindId == null).ShouldAllBe(s => s.IconCode == "wx-weather");
        // the drawings that tell the levels apart
        IconOf("tornado", WeatherAlertLevel.Warning).ShouldBe("wx-tornado-warning");
        IconOf("tornado", WeatherAlertLevel.Watch).ShouldBe("wx-tornado-watch");
        IconOf("tornado", WeatherAlertLevel.Emergency).ShouldBe("wx-tornado-warning");   // there is no Emergency drawing
        IconOf("flood", WeatherAlertLevel.Advisory).ShouldBe("wx-flood-possible");
    }

    private static string IconOf(string kindKey, short level)
    {
        var kindId = MapIconWeatherCatalog.KindId(MapIconWeatherCatalog.Kinds.Single(k => k.Key == kindKey).AlertKindId);
        return WeatherSlots.Single(s => s.KindId == kindId && s.StateId == MapIconWeatherCatalog.StateId(level)).IconCode;
    }

    [Fact]
    public void EveryExactPairResolvesToItsOwnRow_AnUnknownKindFallsToTheLevelRow_AndACompanyKindRowBeatsThem()
    {
        var rows = WeatherSlots.Select((s, i) => new MapIconSlotRow(i + 1, null, s.CategoryId, s.KindId, s.StateId)).ToList();

        foreach (var (alertKind, _, _) in MapIconWeatherCatalog.Kinds)
        {
            foreach (var (level, _, _) in MapIconWeatherCatalog.Levels)
            {
                var kindId = MapIconWeatherCatalog.KindId(alertKind);
                var hit = MapIconResolver.Resolve(rows, null, MapIconCategory.Weather, kindId, MapIconWeatherCatalog.StateId(level)).ShouldNotBeNull();
                hit.Step.ShouldBe(5);
                (hit.Row.KindId, hit.Row.StateId).ShouldBe((kindId, MapIconWeatherCatalog.StateId(level)));
            }
        }

        // an alert kind added later has no map icon kind: the level row (state only, step 7) answers
        var unknown = MapIconResolver.Resolve(rows, null, MapIconCategory.Weather, null, MapIconWeatherCatalog.StateId(WeatherAlertLevel.Watch)).ShouldNotBeNull();
        unknown.Step.ShouldBe(7);
        unknown.Row.KindId.ShouldBeNull();
        unknown.Row.StateId.ShouldBe(MapIconWeatherCatalog.StateId(WeatherAlertLevel.Watch));
        var neither = MapIconResolver.Resolve(rows, null, MapIconCategory.Weather, null, null).ShouldNotBeNull();
        neither.Step.ShouldBe(8);

        // "Tornado, all levels" of a company wins over the platform's exact rows
        var withCompany = rows.Append(new MapIconSlotRow(9999, 7, MapIconCategory.Weather, MapIconWeatherCatalog.KindId(WeatherAlertEventKind.Tornado), null)).ToList();
        var company = MapIconResolver.Resolve(withCompany, 7, MapIconCategory.Weather, MapIconWeatherCatalog.KindId(WeatherAlertEventKind.Tornado), MapIconWeatherCatalog.StateId(WeatherAlertLevel.Warning)).ShouldNotBeNull();
        (company.Row.Id, company.Step).ShouldBe((9999, 2));
    }

    // ---- the real pack (when it is on this machine) --------------------------------------------------------------------------------

    [Fact]
    public void EveryIconTheDefaultsNameIsInTheRealPackInAllFourColours()
    {
        var path = Environment.GetEnvironmentVariable("MAP_ICONS_PACK") ?? @"C:\Users\kav_7\Downloads\Map Icons.zip";
        Assert.SkipUnless(File.Exists(path), "The icon pack zip is not on this machine.");

        using var zip = ZipFile.OpenRead(path);
        var entry = zip.GetEntry("Map Icons/index.csv").ShouldNotBeNull();
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        var colours = new Dictionary<string, HashSet<string>>();
        foreach (var fields in ParseCsv(reader.ReadToEnd()).Skip(1))
        {
            if (fields.Count < 6) continue;
            if (!colours.TryGetValue(fields[0], out var set)) colours[fields[0]] = set = [];
            set.Add(fields[5]);
        }

        foreach (var code in MapIconDefaults.All.Select(s => s.IconCode).Distinct())
        {
            colours.ShouldContainKey(code);
            colours[code].Count.ShouldBe(4, code);
        }
    }

    /// <summary>Just enough CSV for the pack's index: quoted fields, doubled quotes, and line breaks outside quotes.</summary>
    private static List<List<string>> ParseCsv(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else field.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { row.Add(field.ToString()); field.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString()); field.Clear();
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                row = [];
            }
            else field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row); }
        return rows;
    }

    // ---- the seeded tables ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task TheDatabaseHasTheWeatherKindsAndStates_UnderTheWeatherCategory()
    {
        var kinds = await _fixture.QueryDbAsync(db => db.Set<MapIconKind>().Where(k => k.CategoryId == MapIconCategory.Weather).OrderBy(k => k.Id).ToListAsync());
        var states = await _fixture.QueryDbAsync(db => db.Set<MapIconState>().Where(s => s.CategoryId == MapIconCategory.Weather).OrderBy(s => s.Id).ToListAsync());

        kinds.Select(k => (k.Id, k.Key, k.Name)).ShouldBe(MapIconWeatherCatalog.Kinds.OrderBy(k => k.AlertKindId).Select(k => (MapIconWeatherCatalog.KindId(k.AlertKindId), k.Key, k.Name)));
        states.Select(s => (s.Id, s.Key, s.Name)).ShouldBe(MapIconWeatherCatalog.Levels.OrderBy(l => l.LevelId).Select(l => (MapIconWeatherCatalog.StateId(l.LevelId), l.Key, l.Name)));
        // the names are the alert kinds' own
        var alertKinds = await _fixture.QueryDbAsync(db => db.Set<WeatherAlertEventKind>().ToDictionaryAsync(k => k.Id, k => k.Name));
        kinds.ShouldAllBe(k => alertKinds[(short)(k.Id - MapIconWeatherCatalog.IdOffset)] == k.Name);
    }

    [Fact]
    public async Task EverySeededAlertKindPointsAtItsMapIconKind()
    {
        var rows = await _fixture.QueryDbAsync(db => db.Set<WeatherAlertEventKind>().OrderBy(k => k.Id).Select(k => new { k.Id, k.MapIconKindId }).ToListAsync());
        var iconKindIds = await _fixture.QueryDbAsync(db => db.Set<MapIconKind>().Where(k => k.CategoryId == MapIconCategory.Weather).Select(k => k.Id).ToListAsync());

        rows.Count.ShouldBe(23);
        rows.ShouldAllBe(r => r.MapIconKindId == r.Id + MapIconWeatherCatalog.IdOffset);
        rows.ShouldAllBe(r => iconKindIds.Contains(r.MapIconKindId!.Value));
    }
}
