using NeedleBase.Application.Expenses;
using NeedleBase.Application.Orders;
using NeedleBase.Application.Payments;
using NeedleBase.Application.Reports;
using NeedleBase.Application.Staff;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Tests;

public class StaffTeamRulesTests
{
    [Fact]
    public void Permissions_match_live_role_rules()
    {
        var rows = StaffTeamRules.Permissions().Rows;
        Assert.Contains(rows, r => r.Action == "See the team overview"
            && r.Owner == StaffRoles.CanView(BusinessRole.Owner)
            && r.Manager == StaffRoles.CanView(BusinessRole.Manager)
            && r.Tailor == StaffRoles.CanView(BusinessRole.Tailor));
        Assert.Contains(rows, r => r.Action == "Invite people and change roles"
            && r.Owner == StaffRoles.CanManage(BusinessRole.Owner)
            && r.Manager == StaffRoles.CanManage(BusinessRole.Manager)
            && r.Tailor == StaffRoles.CanManage(BusinessRole.Tailor));
        Assert.Contains(rows, r => r.Action == "See and record payments"
            && r.Owner == PaymentRules.CanManage(BusinessRole.Owner)
            && r.Manager == PaymentRules.CanManage(BusinessRole.Manager)
            && r.Tailor == PaymentRules.CanManage(BusinessRole.Tailor));
        Assert.Contains(rows, r => r.Action == "Create and edit orders"
            && r.Owner == OrderEditor.CanEdit(BusinessRole.Owner)
            && r.Manager == OrderEditor.CanEdit(BusinessRole.Manager)
            && r.Tailor == OrderEditor.CanEdit(BusinessRole.Tailor));
        Assert.Contains(rows, r => r.Action == "See expenses"
            && r.Owner == ExpenseRules.CanManage(BusinessRole.Owner)
            && r.Manager == ExpenseRules.CanManage(BusinessRole.Manager)
            && r.Tailor == ExpenseRules.CanManage(BusinessRole.Tailor));
        Assert.Contains(rows, r => r.Action == "See reports"
            && r.Owner == ReportRules.CanView(BusinessRole.Owner)
            && r.Manager == ReportRules.CanView(BusinessRole.Manager)
            && r.Tailor == ReportRules.CanView(BusinessRole.Tailor));
    }

    [Theory]
    [InlineData(null, "now")]
    [InlineData("NOW", "now")]
    [InlineData("finished", "finished")]
    [InlineData("permissions", "permissions")]
    public void TryView_normalises(string? input, string expected)
    {
        Assert.True(StaffTeamRules.TryView(input, out var view));
        Assert.Equal(expected, view);
    }

    [Fact]
    public void TryView_rejects_unknown()
    {
        Assert.False(StaffTeamRules.TryView("balance", out _));
    }

    [Fact]
    public void CardLine_omits_next_due_when_none()
    {
        var withDue = new NeedleBase.Application.Contracts.Staff.StaffNowPersonDto(
            "u1", "Kofi", BusinessRole.Tailor, 2, 3, 1, 1, new DateOnly(2026, 12, 10));
        var without = withDue with { NextDue = null };
        Assert.Contains("Next due 10 Dec 2026", StaffTeamRules.CardLine(withDue));
        Assert.DoesNotContain("Next due", StaffTeamRules.CardLine(without));
    }

    [Fact]
    public void Finished_presets_and_custom_max_12_months()
    {
        var today = new DateOnly(2026, 12, 8);
        Assert.True(StaffTeamRules.TryResolveFinishedPeriod(
            StaffTeamRules.PresetThisMonth, null, null, today, out var preset, out var from, out var to));
        Assert.Equal(StaffTeamRules.PresetThisMonth, preset);
        Assert.Equal(new DateOnly(2026, 12, 1), from);
        Assert.Equal(today, to);

        Assert.True(StaffTeamRules.TryResolveFinishedPeriod(
            StaffTeamRules.PresetLast3Months, null, null, today, out _, out from, out to));
        Assert.Equal(new DateOnly(2026, 10, 1), from);
        Assert.Equal(today, to);

        Assert.True(StaffTeamRules.TryResolveFinishedPeriod(
            StaffTeamRules.PresetCustom, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 1), today, out _, out from, out to));
        Assert.Equal(new DateOnly(2026, 1, 1), from);
        Assert.Equal(new DateOnly(2026, 12, 1), to);

        Assert.False(StaffTeamRules.TryResolveFinishedPeriod(
            StaffTeamRules.PresetCustom, new DateOnly(2024, 1, 1), new DateOnly(2025, 2, 1), today, out _, out _, out _));
    }

    [Fact]
    public void Finished_display_helpers()
    {
        var row = new NeedleBase.Application.Contracts.Staff.StaffFinishedPersonDto(
            "u1", "Kofi Boateng", BusinessRole.Tailor, true, 2, 1, 3, 1, 2, 4.5);
        Assert.Equal($"Kofi Boateng {StaffTeamRules.FormerLabel}", StaffTeamRules.PersonLabel(row));
        Assert.Equal("50%", StaffTeamRules.OnTimeDisplay(row));
        Assert.Equal("4.5", StaffTeamRules.AverageDaysDisplay(row));
        Assert.Equal("—", StaffTeamRules.OnTimeDisplay(row with { OnTimeEligible = 0 }));
        Assert.Equal("Figures start from 22 Oct 2026.", StaffTeamRules.FiguresStartNote(new DateOnly(2026, 10, 22)));
        Assert.Equal(
            ReportRules.RangeLabel(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)),
            StaffTeamRules.PeriodLabel(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));
    }

    [Fact]
    public void Balance_average_busy_and_bar_percent()
    {
        Assert.Equal(0, StaffTeamRules.AveragePieces([]));
        Assert.Equal(0, StaffTeamRules.BarPercent(5, []));
        Assert.Equal("Team average: 0 pieces.", StaffTeamRules.AveragePiecesNote(0));

        var people = new NeedleBase.Application.Contracts.Staff.StaffNowPersonDto[]
        {
            new(null, StaffTeamRules.UnassignedName, string.Empty, 1, 2, 0, 0, null),
            new("u1", "Owner", BusinessRole.Owner, 0, 0, 0, 0, null),
            new("u2", "Kofi", BusinessRole.Tailor, 3, 10, 1, 1, null),
        };
        Assert.Equal(4, StaffTeamRules.AveragePieces(people));
        Assert.False(StaffTeamRules.IsBusy(6, 4)); // exactly 1.5× is not Busy
        Assert.True(StaffTeamRules.IsBusy(7, 4));
        Assert.True(StaffTeamRules.IsBusy(10, 4));
        Assert.Equal(0, StaffTeamRules.BarPercent(0, people));
        Assert.Equal(20, StaffTeamRules.BarPercent(2, people));
        Assert.Equal(100, StaffTeamRules.BarPercent(10, people));
        Assert.Equal("Team average: 4 pieces.", StaffTeamRules.AveragePiecesNote(4));
        Assert.Equal("Team average: 4.5 pieces.", StaffTeamRules.AveragePiecesNote(4.5));
        Assert.Equal(StaffTeamRules.BusyFactor, 1.5);
    }
}
