using db_model.Companies;
using db_model.Gps;
using db_model.MapIcons;
using mf.aiApi.mainDatabase.DatabaseContext;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>
/// The map icon tables (companyMapIcons_spec.md section 4) against a real PostgreSQL: the seeded refs, and the constraints the
/// design leans on (one row per slot with nulls counted as values, a kind or state only of its own category, one version row
/// per scope, a stable icon code).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MapIconsSchemaTests : IAsyncLifetime
{
    private readonly ApiFixture _fixture;

    public MapIconsSchemaTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task TheRefTablesAreSeeded()
    {
        var counts = await _fixture.QueryDbAsync(async db => new[]
        {
            await db.Set<MapIconStatus>().CountAsync(),
            await db.Set<MapIconColor>().CountAsync(),
            await db.Set<MapIconCategory>().CountAsync(),
            await db.Set<MapIconKind>().CountAsync(),
            await db.Set<MapIconState>().CountAsync(),
            await db.Set<MapIconChangeAction>().CountAsync(),
        });
        counts.ShouldBe([2, 4, 5, 35, 10, 11]);   // kinds: 10 assets, 2 asset alerts, 23 weather; states: 4 assets, 6 weather

        var colors = await _fixture.QueryDbAsync(db => db.Set<MapIconColor>().OrderBy(c => c.SortOrder).Select(c => c.Hex).ToListAsync());
        colors.ShouldBe(["#1565c0", "#ef7d00", "#d32f2f", "#111111"]);
    }

    [Fact]
    public void AssetKindsUseTheNumbersOfTheAssetTypes()
    {
        // The client turns a device's AssetTypeId into a kind id without a lookup.
        MapIconKind.Phone.ShouldBe((short)GpsAssetType.Phone);
        MapIconKind.Car.ShouldBe((short)GpsAssetType.Car);
        MapIconKind.Pickup.ShouldBe((short)GpsAssetType.Pickup);
        MapIconKind.Truck.ShouldBe((short)GpsAssetType.Truck);
        MapIconKind.Van.ShouldBe((short)GpsAssetType.Van);
        MapIconKind.Bus.ShouldBe((short)GpsAssetType.Bus);
        MapIconKind.Motorcycle.ShouldBe((short)GpsAssetType.Motorcycle);
        MapIconKind.Trailer.ShouldBe((short)GpsAssetType.Trailer);
        MapIconKind.Equipment.ShouldBe((short)GpsAssetType.Equipment);
        MapIconKind.Other.ShouldBe((short)GpsAssetType.Other);
    }

    [Fact]
    public async Task APlatformSlotCanBeTakenOnlyOnce_EvenWhenKindOrStateIsAny()
    {
        var iconId = await CreateIconAsync("up-a");

        await AddAssignmentAsync(null, MapIconCategory.Assets, MapIconKind.Truck, MapIconState.Idle, iconId);
        // The same slot again, with a null company: refused, because null counts as a value.
        await Should.ThrowAsync<DbUpdateException>(() => AddAssignmentAsync(null, MapIconCategory.Assets, MapIconKind.Truck, MapIconState.Idle, iconId));

        // "Any state" is a slot of its own, once.
        await AddAssignmentAsync(null, MapIconCategory.Assets, MapIconKind.Truck, null, iconId);
        await Should.ThrowAsync<DbUpdateException>(() => AddAssignmentAsync(null, MapIconCategory.Assets, MapIconKind.Truck, null, iconId));

        // "Any kind, any state" for a category.
        await AddAssignmentAsync(null, MapIconCategory.Assets, null, null, iconId);
        await Should.ThrowAsync<DbUpdateException>(() => AddAssignmentAsync(null, MapIconCategory.Assets, null, null, iconId));

        // A different state is a different slot.
        await AddAssignmentAsync(null, MapIconCategory.Assets, MapIconKind.Truck, MapIconState.Moving, iconId);
    }

    [Fact]
    public async Task ACompanyHasItsOwnSlotsApartFromThePlatformAndOtherCompanies()
    {
        var iconId = await CreateIconAsync("up-b");
        var companyA = await CreateCompanyAsync();
        var companyB = await CreateCompanyAsync();

        await AddAssignmentAsync(null, MapIconCategory.Assets, MapIconKind.Car, MapIconState.Parked, iconId);
        await AddAssignmentAsync(companyA, MapIconCategory.Assets, MapIconKind.Car, MapIconState.Parked, iconId);
        await AddAssignmentAsync(companyB, MapIconCategory.Assets, MapIconKind.Car, MapIconState.Parked, iconId);

        await Should.ThrowAsync<DbUpdateException>(() => AddAssignmentAsync(companyA, MapIconCategory.Assets, MapIconKind.Car, MapIconState.Parked, iconId));
    }

    [Fact]
    public async Task AKindOrStateOfAnotherCategoryIsRefused()
    {
        var iconId = await CreateIconAsync("up-c");

        // Low battery is a kind of the asset alert category, not of assets.
        await Should.ThrowAsync<DbUpdateException>(() => AddAssignmentAsync(null, MapIconCategory.Assets, MapIconKind.LowBattery, null, iconId));
        // Moving is a state of assets, not of the asset alert category.
        await Should.ThrowAsync<DbUpdateException>(() => AddAssignmentAsync(null, MapIconCategory.AssetAlert, MapIconKind.LowBattery, MapIconState.Moving, iconId));

        // The right pairing is fine, and so is no kind and no state.
        await AddAssignmentAsync(null, MapIconCategory.AssetAlert, MapIconKind.LowBattery, null, iconId);
        await AddAssignmentAsync(null, MapIconCategory.AssetAlert, null, null, iconId);
    }

    [Fact]
    public async Task OnlyOneVersionRowExistsForThePlatformAndForEachCompany()
    {
        var companyA = await CreateCompanyAsync();
        var companyB = await CreateCompanyAsync();

        await AddVersionAsync(null);
        await AddVersionAsync(companyA);
        await AddVersionAsync(companyB);

        await Should.ThrowAsync<DbUpdateException>(() => AddVersionAsync(null));
        await Should.ThrowAsync<DbUpdateException>(() => AddVersionAsync(companyA));
    }

    [Fact]
    public async Task AnIconCodeIsUniqueButANameIsNot()
    {
        await CreateIconAsync("wx-lightening-1", "Lightening");
        await CreateIconAsync("wx-lightening-2", "Lightening");

        await Should.ThrowAsync<DbUpdateException>(() => CreateIconAsync("wx-lightening-1", "Another name"));
    }

    [Fact]
    public async Task AnIconHasOneFilePerColour_AndTwoIconsMayShareAStoredFile()
    {
        var first = await CreateIconAsync("up-d");
        var second = await CreateIconAsync("up-e");
        const string key = "0000000000000000000000000000000000000000000000000000000000000001.svg";

        await AddFileAsync(first, MapIconColor.Blue, key);
        await AddFileAsync(first, MapIconColor.Orange, key);
        await AddFileAsync(second, MapIconColor.Blue, key);

        await Should.ThrowAsync<DbUpdateException>(() => AddFileAsync(first, MapIconColor.Blue, key));
    }

    [Fact]
    public async Task LatestUpdateIsSetByTheDatabase()
    {
        var iconId = await CreateIconAsync("up-f");
        var stamp = await _fixture.QueryDbAsync(db => db.Set<MapIcon>().Where(i => i.Id == iconId).Select(i => i.LatestUpdate).SingleAsync());
        stamp.ShouldBeGreaterThan(DateTime.UtcNow.AddMinutes(-5));
    }

    private Task<int> CreateIconAsync(string code, string name = "An icon") =>
        _fixture.QueryDbAsync(async db =>
        {
            var icon = new MapIcon
            {
                Code = code,
                Name = name,
                CategoryId = MapIconCategory.Assets,
                StatusId = MapIconStatus.Active,
                CreationDate = DateTime.UtcNow,
            };
            db.Add(icon);
            await db.SaveChangesAsync();
            return icon.Id;
        });

    private Task<int> CreateCompanyAsync() =>
        _fixture.QueryDbAsync(async db =>
        {
            var company = new Company { Name = "Company " + Guid.NewGuid().ToString("N")[..6], KindId = CompanyKind.Account, StatusId = CompanyStatus.Active };
            db.Add(company);
            await db.SaveChangesAsync();
            return company.Id;
        });

    private Task AddAssignmentAsync(int? companyId, short categoryId, short? kindId, short? stateId, int iconId) =>
        _fixture.QueryDbAsync(async db =>
        {
            db.Add(new MapIconAssignment
            {
                CompanyId = companyId,
                CategoryId = categoryId,
                KindId = kindId,
                StateId = stateId,
                IconId = iconId,
                ColorId = MapIconColor.Blue,
            });
            await db.SaveChangesAsync();
            return 0;
        });

    private Task AddVersionAsync(int? companyId) =>
        _fixture.QueryDbAsync(async db =>
        {
            db.Add(new MapIconConfigVersion { CompanyId = companyId, Version = 1 });
            await db.SaveChangesAsync();
            return 0;
        });

    private Task AddFileAsync(int iconId, short colorId, string fileKey) =>
        _fixture.QueryDbAsync(async db =>
        {
            db.Add(new MapIconFile { IconId = iconId, ColorId = colorId, FileKey = fileKey, Version = 1, UploadDate = DateTime.UtcNow });
            await db.SaveChangesAsync();
            return 0;
        });
}
