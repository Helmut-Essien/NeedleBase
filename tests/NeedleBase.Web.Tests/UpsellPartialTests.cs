using NeedleBase.Application.Licensing;
using NeedleBase.Application.Reports;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Pages;

namespace NeedleBase.Web.Tests;

/// <summary>Web-plan D3: role-aware <see cref="UpsellModel"/> / _ShowUpsell copy.</summary>
public class UpsellPartialTests
{
    [Fact]
    public void Owner_gets_licence_link_for_office_tools()
    {
        var m = UpsellModel.OfficeTools(BusinessRole.Owner);
        Assert.Equal("Office tools aren't on your plan", m.Title);
        Assert.Contains(OfficeToolsRules.NotAllowedMessage, m.Body);
        Assert.True(m.ShowLicenseLink);
        Assert.Null(m.AskOwner);
        Assert.Equal("See your plan", m.LicenseCta);
    }

    [Fact]
    public void Manager_is_told_to_ask_the_owner()
    {
        var office = UpsellModel.OfficeTools(BusinessRole.Manager);
        Assert.False(office.ShowLicenseLink);
        Assert.Equal(OfficeToolsRules.AskOwnerWorkshop, office.AskOwner);

        var display = UpsellModel.ShopDisplay(BusinessRole.Manager);
        Assert.Equal(OfficeToolsRules.AskOwnerProduction, display.AskOwner);
    }

    [Fact]
    public void Tailor_sees_body_without_cta()
    {
        var m = UpsellModel.ShopDisplay(BusinessRole.Tailor);
        Assert.False(m.ShowLicenseLink);
        Assert.Null(m.AskOwner);
        Assert.Contains(OfficeToolsRules.ShopDisplayNotAllowedMessage, m.Body);
    }

    [Fact]
    public void Reports_upsell_keeps_existing_copy()
    {
        var owner = UpsellModel.Reports(BusinessRole.Owner);
        Assert.Equal("Monthly reports aren't on your plan", owner.Title);
        Assert.Contains(ReportRules.NotAllowedMessage, owner.Body);
        Assert.True(owner.ShowLicenseLink);

        var manager = UpsellModel.Reports(BusinessRole.Manager);
        Assert.Equal(ReportRules.AskOwnerToUpgrade, manager.AskOwner);
    }
}
