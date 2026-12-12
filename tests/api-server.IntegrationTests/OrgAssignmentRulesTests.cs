using api_server.OrgStructure;
using db_model.OrgStructure;
using Npgsql;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>The pure rules of the role assignments: the role to level map, the next main row, the path and the constraint mapper.</summary>
public sealed class OrgAssignmentRulesTests
{
    private static readonly short[] AllRoles = [.. Enumerable.Range(OrgRole.MinId, OrgRole.MaxId - OrgRole.MinId + 1).Select(i => (short)i)];

    [Fact]
    public void EveryRoleIsCovered_AdminRolesMapToTheirLevel_StandardRolesToNone()
    {
        AllRoles.Length.ShouldBe(10);
        OrgRole.AdminLevelOf(OrgRole.SystemAdmin).ShouldBe(OrgUnitLevel.Corporate);
        OrgRole.AdminLevelOf(OrgRole.DivisionAdmin).ShouldBe(OrgUnitLevel.Division);
        OrgRole.AdminLevelOf(OrgRole.RegionAdmin).ShouldBe(OrgUnitLevel.Region);
        OrgRole.AdminLevelOf(OrgRole.BranchAdmin).ShouldBe(OrgUnitLevel.Branch);
        foreach (var r in new[] { OrgRole.Dispatcher, OrgRole.FleetManager, OrgRole.Technician, OrgRole.Driver, OrgRole.Billing, OrgRole.Viewer })
        {
            OrgRole.AdminLevelOf(r).ShouldBeNull();
            OrgRole.IsAdmin(r).ShouldBeFalse();
        }
        OrgAssignmentRules.AdminRoleIds.OrderBy(x => x).ShouldBe(AllRoles.Where(OrgRole.IsAdmin).OrderBy(x => x));
    }

    [Fact]
    public void RoleFitsUnit_AdminRoleOnlyAtItsLevel_StandardRoleAnywhere()
    {
        foreach (var role in AllRoles)
        {
            foreach (short level in new[] { OrgUnitLevel.Corporate, OrgUnitLevel.Division, OrgUnitLevel.Region, OrgUnitLevel.Branch })
            {
                var expected = OrgRole.AdminLevelOf(role) is not { } l || l == level;
                OrgAssignmentRules.RoleFitsUnit(role, level).ShouldBe(expected, $"role {role} level {level}");
            }
        }
    }

    private sealed record Row(int Id, DateTime Created);

    [Fact]
    public void NextMain_IsTheOldestThenTheLowestId_AndNullWhenEmpty()
    {
        var t = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var rows = new[] { new Row(5, t.AddDays(2)), new Row(3, t.AddDays(1)), new Row(2, t.AddDays(1)), new Row(1, t.AddDays(3)) };
        OrgAssignmentRules.NextMain(rows, r => r.Created, r => r.Id)!.Id.ShouldBe(2);
        OrgAssignmentRules.NextMain(Array.Empty<Row>(), r => r.Created, r => r.Id).ShouldBeNull();
    }

    [Fact]
    public void ToPath_IsRootFirst_AndStopsAtAMissingParent()
    {
        var units = new List<OrgPathNode> { new(1, null, "Corp", 1), new(2, 1, "Div", 2), new(3, 2, "Reg", 3), new(4, 3, "Br", 4) };
        OrgAssignmentRules.ToPath(units, 4).Select(p => p.Name).ShouldBe(["Corp", "Div", "Reg", "Br"]);
        OrgAssignmentRules.ToPath(units, 1).Select(p => p.Id).ShouldBe([1]);
        OrgAssignmentRules.ToPath(units, 99).ShouldBeEmpty();
        OrgAssignmentRules.ToPath([new(7, 6, "Orphan", 4)], 7).Select(p => p.Id).ShouldBe([7]);
        OrgAssignmentRules.ToPath([new(1, 2, "A", 2), new(2, 1, "B", 3)], 1).Count.ShouldBeLessThanOrEqualTo(3);   // bad data cannot loop
    }

    private static PostgresException Pg(string state, string constraint) => new("m", "ERROR", "ERROR", state, constraintName: constraint);

    [Fact]
    public void MapConstraint_MapsEachIndexAndFk()
    {
        OrgAssignmentsService.MapConstraint(Pg("23505", "UX_org_user2org_unit_assignment")).ShouldBe(OrgAssignmentOutcome.AssignmentExists);
        OrgAssignmentsService.MapConstraint(Pg("23505", "UX_org_user2org_unit_main")).ShouldBe(OrgAssignmentOutcome.Changed);
        OrgAssignmentsService.MapConstraint(Pg("23503", "FK_org_user2org_unit_org_unit_OrgUnitId")).ShouldBe(OrgAssignmentOutcome.UnitNotFound);
        OrgAssignmentsService.MapConstraint(Pg("23503", "FK_org_user2org_unit_user_UserId")).ShouldBe(OrgAssignmentOutcome.UserNotMember);
        OrgAssignmentsService.MapConstraint(Pg("23505", "other")).ShouldBeNull();
        OrgUnitsService.MapConstraint(Pg("23503", "FK_org_user2org_unit_org_unit_OrgUnitId")).ShouldBe(OrgOutcome.HasMembers);
    }
}
