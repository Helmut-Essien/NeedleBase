using NeedleBase.Application.Licensing;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Tests;

/// <summary>Web-plan D3: OfficeTools / ShopDisplay plan gates and copy.</summary>
public class OfficeToolsRulesTests
{
    [Fact]
    public void Codes_and_messages_are_stable()
    {
        Assert.Equal("OFFICE_TOOLS_NOT_ALLOWED", OfficeToolsRules.NotAllowedCode);
        Assert.Equal("SHOP_DISPLAY_NOT_ALLOWED", OfficeToolsRules.ShopDisplayNotAllowedCode);
        Assert.Equal("Office tools come with the Workshop and Production plans.", OfficeToolsRules.NotAllowedMessage);
        Assert.Equal("The shop display comes with the Production plan.", OfficeToolsRules.ShopDisplayNotAllowedMessage);
    }

    [Theory]
    [InlineData(BusinessRole.Owner, "Office tools come with the Workshop and Production plans.")]
    [InlineData(BusinessRole.Manager, "Office tools come with the Workshop and Production plans. Ask the shop owner about the Workshop plan.")]
    [InlineData(BusinessRole.Tailor, "Office tools come with the Workshop and Production plans. Ask the shop owner about the Workshop plan.")]
    public void Office_tools_copy_by_role(string? role, string expected) =>
        Assert.Equal(expected, OfficeToolsRules.NotAllowedMessageFor(role));

    [Theory]
    [InlineData(BusinessRole.Owner, "The shop display comes with the Production plan.")]
    [InlineData(BusinessRole.Manager, "The shop display comes with the Production plan. Ask the shop owner about the Production plan.")]
    public void Shop_display_copy_by_role(string? role, string expected) =>
        Assert.Equal(expected, OfficeToolsRules.ShopDisplayNotAllowedMessageFor(role));

    [Theory]
    [InlineData(PlanCodes.Starter, false, false)]
    [InlineData(PlanCodes.Workshop, true, false)]
    [InlineData(PlanCodes.Production, true, true)]
    public void Has_flags_match_catalog(string code, bool office, bool display)
    {
        var e = PlanCatalog.ForCode(code)!;
        Assert.Equal(office, OfficeToolsRules.HasOfficeTools(e));
        Assert.Equal(display, OfficeToolsRules.HasShopDisplay(e));
    }

    [Fact]
    public void Unlimited_and_null()
    {
        var unlimited = PlanCatalog.Resolve(null, null, false, false).Entitlements;
        Assert.True(OfficeToolsRules.HasOfficeTools(unlimited));
        Assert.True(OfficeToolsRules.HasShopDisplay(unlimited));
        Assert.False(OfficeToolsRules.HasOfficeTools(null));
        Assert.False(OfficeToolsRules.HasShopDisplay(null));
    }

    [Fact]
    public void Trial_workshop_key_acts_as_starter_without_office_tools()
    {
        var e = PlanCatalog.Resolve("key", PlanCodes.Workshop, isTrial: true, isComplimentary: false).Entitlements;
        Assert.Equal(PlanCodes.Starter, e.Code);
        Assert.False(e.OfficeTools);
        Assert.False(e.ShopDisplay);
    }
}
