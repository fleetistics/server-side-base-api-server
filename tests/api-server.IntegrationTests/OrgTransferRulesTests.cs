using api_server.CompanySettings;
using api_server.OrgAssets;
using api_server.OrgStructure;
using db_model.OrgStructure;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>The pure rules of transfers and loans: "today" in a time zone, the create body's rules, the constraint mapper, the ref constants.</summary>
public sealed class OrgTransferRulesTests
{
    private static PostgresException Pg(string state, string constraint) =>
        new("m", "ERROR", "ERROR", state, constraintName: constraint);

    [Fact]
    public void TodayIn_UsesTheZone_AndUtcForNullOrUnknown()
    {
        // 2026-12-10 03:30 UTC is still 12-09 in Los Angeles (UTC-8) and Honolulu (UTC-10), and 12-09 22:30 in New York (UTC-5).
        var now = new DateTimeOffset(2026, 12, 10, 3, 30, 0, TimeSpan.Zero);
        OrgTransferRules.TodayIn("UTC", now).ShouldBe(new DateOnly(2026, 12, 10));
        OrgTransferRules.TodayIn("America/Los_Angeles", now).ShouldBe(new DateOnly(2026, 12, 9));
        OrgTransferRules.TodayIn("Pacific/Honolulu", now).ShouldBe(new DateOnly(2026, 12, 9));
        OrgTransferRules.TodayIn("America/New_York", now).ShouldBe(new DateOnly(2026, 12, 9));
        // 16:00 UTC is already 12-10 everywhere in the list that is behind UTC by less than 16 hours.
        var later = new DateTimeOffset(2026, 12, 10, 16, 0, 0, TimeSpan.Zero);
        OrgTransferRules.TodayIn("Pacific/Honolulu", later).ShouldBe(new DateOnly(2026, 12, 10));
        OrgTransferRules.TodayIn(null, now).ShouldBe(new DateOnly(2026, 12, 10));
        OrgTransferRules.TodayIn("", now).ShouldBe(new DateOnly(2026, 12, 10));
        OrgTransferRules.TodayIn("Mars/Olympus", now, out var known).ShouldBe(new DateOnly(2026, 12, 10));
        known.ShouldBeFalse();
        OrgTransferRules.TodayIn("UTC", now, out known);
        known.ShouldBeTrue();
    }

    [Fact]
    public void TodayIn_FollowsTheClock()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 10, 4, 59, 59, TimeSpan.Zero));
        OrgTransferRules.TodayIn("America/New_York", clock.GetUtcNow()).ShouldBe(new DateOnly(2026, 12, 9));
        clock.Advance(TimeSpan.FromSeconds(1));   // 05:00 UTC = midnight in New York (winter, UTC-5)
        OrgTransferRules.TodayIn("America/New_York", clock.GetUtcNow()).ShouldBe(new DateOnly(2026, 12, 10));
    }

    [Fact]
    public void TheDefaultTimeZone_IsNewYork_AndSupported()
    {
        SupportedTimeZones.DefaultId.ShouldBe("America/New_York");
        SupportedTimeZones.Ids.ShouldContain(SupportedTimeZones.DefaultId);
    }

    [Fact]
    public void IsOverdue_OnlyAnActiveLoanPastItsUntil()
    {
        var today = new DateOnly(2026, 12, 10);
        OrgTransferRules.IsOverdue(OrgTransferKind.Loan, null, new DateOnly(2026, 12, 9), today).ShouldBeTrue();
        OrgTransferRules.IsOverdue(OrgTransferKind.Loan, null, today, today).ShouldBeFalse();
        OrgTransferRules.IsOverdue(OrgTransferKind.Loan, DateTime.UtcNow, new DateOnly(2026, 12, 9), today).ShouldBeFalse();
        OrgTransferRules.IsOverdue(OrgTransferKind.Transfer, null, null, today).ShouldBeFalse();
    }

    [Fact]
    public void NormalizeReason_TrimsAndEmptyIsNull()
    {
        OrgTransferRules.NormalizeReason(null).ShouldBeNull();
        OrgTransferRules.NormalizeReason("   ").ShouldBeNull();
        OrgTransferRules.NormalizeReason("  Seasonal ").ShouldBe("Seasonal");
    }

    [Fact]
    public void RefConstants_AreTheSeededValues()
    {
        OrgTransferKind.Transfer.ShouldBe((short)1);
        OrgTransferKind.Loan.ShouldBe((short)2);
        OrgTransferKind.MinId.ShouldBe(OrgTransferKind.Transfer);
        OrgTransferKind.MaxId.ShouldBe(OrgTransferKind.Loan);
    }

    private static string[] Errors(OrgTransferCreateDto d) =>
        [.. d.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(d)).SelectMany(r => r.MemberNames)];

    private static OrgTransferCreateDto Ok(Action<OrgTransferCreateDto>? change = null)
    {
        var d = new OrgTransferCreateDto { KindId = OrgTransferKind.Transfer, AssetId = 5, ToOrgUnitId = 3 };
        change?.Invoke(d);
        return d;
    }

    [Fact]
    public void Validate_ExactlyOneItem_AUserIsATransfer_LoanNeedsUntil_TransferHasNone()
    {
        Errors(Ok()).ShouldBeEmpty();
        Errors(Ok(d => d.UserId = 7)).ShouldBe([nameof(OrgTransferCreateDto.AssetId)]);                  // both
        Errors(Ok(d => d.AssetId = null)).ShouldBe([nameof(OrgTransferCreateDto.AssetId)]);              // neither
        Errors(Ok(d => { d.AssetId = null; d.UserId = 7; })).ShouldBeEmpty();
        Errors(Ok(d => { d.AssetId = null; d.UserId = 7; d.KindId = OrgTransferKind.Loan; d.Until = new DateOnly(2100, 1, 1); })).ShouldContain(nameof(OrgTransferCreateDto.KindId));
        Errors(Ok(d => d.KindId = OrgTransferKind.Loan)).ShouldBe([nameof(OrgTransferCreateDto.Until)]);  // a loan without Until
        Errors(Ok(d => { d.KindId = OrgTransferKind.Loan; d.Until = new DateOnly(2100, 1, 1); })).ShouldBeEmpty();
        Errors(Ok(d => d.Until = new DateOnly(2100, 1, 1))).ShouldBe([nameof(OrgTransferCreateDto.Until)]);  // a transfer with Until
        Errors(Ok(d => { d.KindId = OrgTransferKind.Loan; d.Until = OrgTransferLimits.MaxUntil; })).ShouldBeEmpty();
        Errors(Ok(d => { d.KindId = OrgTransferKind.Loan; d.Until = OrgTransferLimits.MaxUntil.AddDays(1); })).ShouldBe([nameof(OrgTransferCreateDto.Until)]);
    }

    [Fact]
    public void Validate_ReasonIsCheckedTrimmed()
    {
        Errors(Ok(d => d.Reason = new string('x', 200))).ShouldBeEmpty();
        Errors(Ok(d => d.Reason = "  " + new string('x', 200) + "  ")).ShouldBeEmpty();
        Errors(Ok(d => d.Reason = new string('x', 201))).ShouldBe([nameof(OrgTransferCreateDto.Reason)]);
        Errors(Ok(d => d.Reason = "   ")).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("23505", "UX_org_transfer_active_loan", TransferOutcome.AssetOnLoan)]
    [InlineData("23505", "UX_org_user2org_unit_assignment", TransferOutcome.AssignmentExists)]
    [InlineData("23503", "FK_org_transfer_asset_company_asset_AssetId", TransferOutcome.AssetNotFound)]
    [InlineData("23503", "FK_org_transfer_user_UserId", TransferOutcome.UserNotMember)]
    [InlineData("23503", "FK_org_transfer_org_unit_ToOrgUnitId", TransferOutcome.OrgUnitNotFound)]
    [InlineData("23514", "CK_org_transfer_different_units", TransferOutcome.SameBranch)]
    [InlineData("23514", "CK_org_transfer_from_required", TransferOutcome.AssetHasNoBranch)]
    public void MapConstraint_MapsTheBackstops(string state, string constraint, TransferOutcome expected) =>
        OrgTransfersService.MapConstraint(Pg(state, constraint)).ShouldBe(expected);

    [Theory]
    [InlineData("23505", "UX_something_else")]
    [InlineData("23514", "CK_org_transfer_one_item")]
    [InlineData("23503", "FK_org_transfer_company_CompanyId")]
    [InlineData("40001", "UX_org_transfer_active_loan")]
    public void MapConstraint_UnknownStaysNull(string state, string constraint) =>
        OrgTransfersService.MapConstraint(Pg(state, constraint)).ShouldBeNull();

    [Theory]
    [InlineData("FK_org_transfer_org_unit_FromOrgUnitId")]
    [InlineData("FK_org_transfer_org_unit_ToOrgUnitId")]
    public void OrgUnitsMapConstraint_TransferFks_AreHasTransfers(string fk) =>
        OrgUnitsService.MapConstraint(Pg("23503", fk)).ShouldBe(OrgOutcome.HasTransfers);
}
