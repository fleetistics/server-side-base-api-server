using api_server.Controllers.Menu.Services;
using api_server.Controllers.MenuEditor.Dto;
using api_server.Controllers.MenuEditor.Services;
using api_server.Controllers.Pages.Services;
using db_model.AppStructure;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>The pure parts of the menu editor, the page registry and the company menu copy: no database.</summary>
public sealed class MenuEditorRulesTests
{
    private static MenuEditItemDto Item(int id, string title = "x", int? parent = null, int? page = null) =>
        new() { Id = id, Title = title, ParentId = parent, PageId = page };

    private static readonly IReadOnlySet<int> NoPages = new HashSet<int>();

    private static string? Validate(IReadOnlyList<MenuEditItemDto> items, params int[] existing) =>
        MenuEditRules.Validate(items, existing.ToHashSet(), NoPages);

    [Fact]
    public void ValidMenu_HasNoError() =>
        Validate([Item(1), Item(2, parent: 1), Item(-1, parent: 2)], 1, 2).ShouldBeNull();

    [Fact]
    public void RejectsUnknownExistingItem_RepeatedIdAndZeroId()
    {
        Validate([Item(5)], 1).ShouldNotBeNull();
        Validate([Item(1), Item(1)], 1).ShouldNotBeNull();
        Validate([Item(0)], 1).ShouldNotBeNull();
    }

    [Fact]
    public void RejectsEmptyOrTooLongTitle()
    {
        Validate([Item(1, title: "  ")], 1).ShouldNotBeNull();
        Validate([Item(1, title: new string('a', 101))], 1).ShouldNotBeNull();
    }

    [Fact]
    public void RejectsMissingParentAndCycles()
    {
        Validate([Item(1, parent: 9)], 1).ShouldNotBeNull();
        Validate([Item(1, parent: 2), Item(2, parent: 1)], 1, 2).ShouldNotBeNull();
        Validate([Item(1, parent: 1)], 1).ShouldNotBeNull();
    }

    [Fact]
    public void RejectsTooDeepMenu()
    {
        var items = Enumerable.Range(1, MenuEditRules.MaxDepth + 1).Select(i => Item(i, parent: i == 1 ? null : i - 1)).ToList();
        Validate(items, Enumerable.Range(1, MenuEditRules.MaxDepth + 1).ToArray()).ShouldNotBeNull();
        Validate(items.Take(MenuEditRules.MaxDepth).ToList(), Enumerable.Range(1, MenuEditRules.MaxDepth).ToArray()).ShouldBeNull();
    }

    [Fact]
    public void RejectsUnknownPage()
    {
        MenuEditRules.Validate([Item(1, page: 7)], new HashSet<int> { 1 }, new HashSet<int> { 8 }).ShouldNotBeNull();
        MenuEditRules.Validate([Item(1, page: 8)], new HashSet<int> { 1 }, new HashSet<int> { 8 }).ShouldBeNull();
    }

    [Fact]
    public void ParentsFirst_PutsParentsBeforeChildren() =>
        MenuEditRules.ParentsFirst([Item(-3, parent: -2), Item(-2, parent: -1), Item(-1)]).Select(i => i.Id).ShouldBe([-1, -2, -3]);

    [Theory]
    [InlineData("sales/pipeline", "SalesPipeline")]
    [InlineData("work-orders", "WorkOrders")]
    [InlineData("sales/index", "Sales")]
    [InlineData("index", "Index")]
    [InlineData("portal-admin/developer/menu-admin", "PortalAdminDeveloperMenuAdmin")]
    public void ClassName_IsPascalCasedPath(string path, string expected) => ApplicationPageRules.ClassName(path).ShouldBe(expected);

    [Theory]
    [InlineData("sales/pipeline", true)]
    [InlineData("sales/[id]", true)]
    [InlineData("", false)]
    [InlineData("/sales", false)]
    [InlineData("sales//x", false)]
    [InlineData("sales/a b", false)]
    public void IsValidPath(string path, bool valid) => ApplicationPageRules.IsValidPath(path).ShouldBe(valid);

    [Fact]
    public void DefaultTitle_UsesTheFolderForAnIndexPage()
    {
        ApplicationPageRules.DefaultTitle("sales/work-orders").ShouldBe("Work Orders");
        ApplicationPageRules.DefaultTitle("sales/index").ShouldBe("Sales");
    }

    [Fact]
    public void TranslateDefaults_FollowsSourceItemIdAndDropsItemsTheCopyLost()
    {
        var copy = new[]
        {
            new ApplicationMenuItem { Id = 101, SourceItemId = 1, Title = "a" },
            new ApplicationMenuItem { Id = 102, SourceItemId = null, Title = "own" },
        };
        var defaults = new[]
        {
            new Role2MenuItem { PermissionRoleId = 7, ApplicationMenuItemId = 1, CanView = true, CanEdit = true },
            new Role2MenuItem { PermissionRoleId = 7, ApplicationMenuItemId = 2, CanView = true },
        };
        var translated = MenuScope.TranslateDefaults(defaults, copy);
        translated.Count.ShouldBe(1);
        translated[0].ApplicationMenuItemId.ShouldBe(101);
        translated[0].CanEdit.ShouldBe(true);
    }

    [Fact]
    public void Builder_LeavesOutHiddenItemsWithTheirChildren_AndTakesThePathFromThePage()
    {
        var items = new[]
        {
            new ApplicationMenuItem { Id = 1, Title = "Home", Path = "/old", ApplicationPageId = 50 },
            new ApplicationMenuItem { Id = 2, Title = "Hidden", StatusId = MenuItemStatus.Hidden },
            new ApplicationMenuItem { Id = 3, Title = "Child of hidden", ParentId = 2, Path = "/child" },
        };
        var grants = new[] { 1, 2, 3 }.Select(id => new Role2MenuItem { PermissionRoleId = 7, ApplicationMenuItemId = id, CanView = true }).ToList();
        var pages = new Dictionary<int, ApplicationPage> { [50] = new() { Id = 50, Path = "sales/index" } };

        var tree = MenuTreeBuilder.Build(items, grants, pages);

        tree.Select(t => t.Title).ShouldBe(["Home"]);
        tree[0].Path.ShouldBe("/sales");
        MenuTreeBuilder.RoutesOf(items, pages).ShouldBe(["/sales"]);
    }
}

/// <summary>Company permission levels on pages and the full menu of a super user: no database.</summary>
public sealed class CompanyLevelRulesTests
{
    [Theory]
    [InlineData(null, null, true)]
    [InlineData(null, (short)3, true)]
    [InlineData((short)3, (short)3, true)]
    [InlineData((short)2, (short)3, false)]
    [InlineData((short)2, (short)2, true)]
    [InlineData((short)2, (short)1, true)]
    [InlineData((short)1, (short)2, false)]
    [InlineData((short)1, (short)1, true)]
    [InlineData((short)1, null, false)]
    public void IsAllowed_PageLevelIsTheLowestLevelThatMayUseIt(short? pageLevel, short? companyLevel, bool allowed) =>
        CompanyLevelRules.IsAllowed(pageLevel, companyLevel).ShouldBe(allowed);

    private static readonly ApplicationMenuItem[] Items =
    [
        new() { Id = 1, Title = "Home", ApplicationPageId = 10 },
        new() { Id = 2, Title = "Admin", ParentId = null },
        new() { Id = 3, Title = "Portal", ParentId = 2, ApplicationPageId = 11 },
        new() { Id = 4, Title = "Child of portal", ParentId = 3, ApplicationPageId = 10 },
        new() { Id = 5, Title = "Billing", ParentId = 2, ApplicationPageId = 10 },
    ];

    private static readonly Dictionary<int, ApplicationPage> Pages = new()
    {
        [10] = new() { Id = 10, Path = "home" },
        [11] = new() { Id = 11, Path = "portal-admin", CompanyPermissionLevelId = 1 },
    };

    [Fact]
    public void ExcludedItemIds_TakeTheSubtreeWithThem_AndNotTheGroupAbove()
    {
        CompanyLevelRules.ExcludedItemIds(Items, Pages, 3).OrderBy(i => i).ShouldBe([3, 4]);
        CompanyLevelRules.ExcludedItemIds(Items, Pages, null).OrderBy(i => i).ShouldBe([3, 4]);
        CompanyLevelRules.ExcludedItemIds(Items, Pages, 2).OrderBy(i => i).ShouldBe([3, 4]);
        CompanyLevelRules.ExcludedItemIds(Items, Pages, 1).ShouldBeEmpty();
    }

    [Fact]
    public void CarriedExcluded_KeepsExcludedItemsWhoseParentStays()
    {
        var excluded = new HashSet<int> { 3, 4 };
        var withParent = new[] { new MenuEditItemDto { Id = 2, Title = "Admin" } };
        MenuEditorService.CarriedExcluded(Items, excluded, withParent).Select(c => c.Id).ShouldBe([3, 4]);

        // The company deleted the group the excluded items are below: they go with it.
        MenuEditorService.CarriedExcluded(Items, excluded, [new MenuEditItemDto { Id = 1, Title = "Home" }]).ShouldBeEmpty();
    }

    [Fact]
    public void Builder_SuperUserFullMenu_KeepsHiddenItems()
    {
        var items = new[]
        {
            new ApplicationMenuItem { Id = 1, Title = "Home" },
            new ApplicationMenuItem { Id = 2, Title = "Hidden", StatusId = MenuItemStatus.Hidden },
            new ApplicationMenuItem { Id = 3, Title = "Below hidden", ParentId = 2 },
        };
        var grants = items.Select(i => new Role2MenuItem { ApplicationMenuItemId = i.Id, CanView = true, CanEdit = true }).ToList();

        MenuTreeBuilder.Build(items, grants).Select(t => t.Title).ShouldBe(["Home"]);
        var full = MenuTreeBuilder.Build(items, grants, includeHidden: true);
        full.Select(t => t.Title).ShouldBe(["Home", "Hidden"]);
        full[1].Children.Select(c => c.Title).ShouldBe(["Below hidden"]);
        full[1].CanEdit.ShouldBeTrue();
    }
}
