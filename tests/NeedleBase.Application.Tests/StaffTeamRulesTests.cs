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
}
