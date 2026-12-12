using api_server.OrgStructure;
using db_model.OrgStructure;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>The pure tree rules of OrgStructure (no database).</summary>
public sealed class OrgTreeRulesTests
{
    private static OrgUnit U(int id, int? parent, short level, bool active = true) => new() { Id = id, ParentId = parent, OrgUnitLevelId = level, Name = "u" + id, IsActive = active, CompanyId = 1 };

    // 1 Corporate; 2 Division, 3 Region under 2; 4 Branch under 3; 5 Branch directly under 1; 6 inactive Division
    private static readonly List<OrgUnit> Tree =
    [
        U(1, null, OrgUnitLevel.Corporate), U(2, 1, OrgUnitLevel.Division), U(3, 2, OrgUnitLevel.Region), U(4, 3, OrgUnitLevel.Branch),
        U(5, 1, OrgUnitLevel.Branch), U(6, 1, OrgUnitLevel.Division, active: false),
    ];

    [Fact]
    public void Descendants_AreAllBelow_NotTheUnitItself()
    {
        OrgTreeRules.Descendants(Tree, 2).OrderBy(i => i).ShouldBe([3, 4]);
        OrgTreeRules.Descendants(Tree, 4).ShouldBeEmpty();
        OrgTreeRules.Descendants(Tree, 1).OrderBy(i => i).ShouldBe([2, 3, 4, 5, 6]);
    }

    [Fact]
    public void CheckParent_AllowsSkippingLevels()
    {
        OrgTreeRules.CheckParent(Tree, null, OrgUnitLevel.Branch, 1, true).ShouldBeNull();
        OrgTreeRules.CheckParent(Tree, null, OrgUnitLevel.Branch, 2, true).ShouldBeNull();
        OrgTreeRules.CheckParent(Tree, null, OrgUnitLevel.Region, 1, true).ShouldBeNull();
    }

    [Fact]
    public void CheckParent_Reasons()
    {
        OrgTreeRules.CheckParent(Tree, null, OrgUnitLevel.Branch, null, true).ShouldBe(OrgOutcome.ParentRequired);
        OrgTreeRules.CheckParent(Tree, null, OrgUnitLevel.Branch, 99, true).ShouldBe(OrgOutcome.ParentNotFound);
        OrgTreeRules.CheckParent(Tree, null, OrgUnitLevel.Branch, 4, true).ShouldBe(OrgOutcome.ParentLevelTooLow);     // a Branch is never a parent
        OrgTreeRules.CheckParent(Tree, null, OrgUnitLevel.Division, 2, true).ShouldBe(OrgOutcome.ParentLevelTooLow);   // same level
        OrgTreeRules.CheckParent(Tree, null, OrgUnitLevel.Corporate, 1, true).ShouldBe(OrgOutcome.ParentLevelTooLow); // Corporate has no parent
        OrgTreeRules.CheckParent(Tree, null, OrgUnitLevel.Region, 6, true).ShouldBe(OrgOutcome.ParentInactive);
    }

    [Fact]
    public void CheckParent_InactiveParentOnlyMattersWhenNew()
    {
        OrgTreeRules.CheckParent(Tree, 7, OrgUnitLevel.Region, 6, parentIsNew: false).ShouldBeNull();
    }

    [Fact]
    public void CheckParent_SelfAndDescendantsAreRefused()
    {
        OrgTreeRules.CheckParent(Tree, 2, OrgUnitLevel.Division, 2, true).ShouldBe(OrgOutcome.ParentIsDescendant);
        OrgTreeRules.CheckParent(Tree, 2, OrgUnitLevel.Division, 3, true).ShouldBe(OrgOutcome.ParentIsDescendant);
        OrgTreeRules.CheckParent(Tree, 2, OrgUnitLevel.Branch, 3, true).ShouldBe(OrgOutcome.ParentIsDescendant);   // even when re-levelled so the level rule would pass
        OrgTreeRules.CheckParent(Tree, 3, OrgUnitLevel.Region, 1, true).ShouldBeNull();
    }

    [Fact]
    public void CheckChildren_RefusesALevelAtOrAboveAChild()
    {
        OrgTreeRules.CheckChildren(Tree, 2, OrgUnitLevel.Division).ShouldBeNull();       // child is a Region
        OrgTreeRules.CheckChildren(Tree, 2, OrgUnitLevel.Region).ShouldBe(OrgOutcome.ChildLevelTooHigh);
        OrgTreeRules.CheckChildren(Tree, 2, OrgUnitLevel.Branch).ShouldBe(OrgOutcome.ChildLevelTooHigh);
        OrgTreeRules.CheckChildren(Tree, 4, OrgUnitLevel.Branch).ShouldBeNull();         // no children
    }
}
