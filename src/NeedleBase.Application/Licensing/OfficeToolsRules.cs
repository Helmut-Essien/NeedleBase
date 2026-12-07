using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Licensing;

/// <summary>
/// Web office extras and shop display plan gates (web-plan D3). Feature endpoints call
/// <see cref="Abstractions.IPlanAccess"/> then these helpers; the website shows <c>_ShowUpsell</c> on refusal.
/// </summary>
public static class OfficeToolsRules
{
    public const string NotAllowedCode = "OFFICE_TOOLS_NOT_ALLOWED";
    public const string ShopDisplayNotAllowedCode = "SHOP_DISPLAY_NOT_ALLOWED";

    public const string NotAllowedMessage = "Office tools come with the Workshop and Production plans.";
    public const string ShopDisplayNotAllowedMessage = "The shop display comes with the Production plan.";

    /// <summary>Managers and Tailors can't change the plan: they ask the Owner instead of being told to upgrade.</summary>
    public const string AskOwnerWorkshop = "Ask the shop owner about the Workshop plan.";
    public const string AskOwnerProduction = "Ask the shop owner about the Production plan.";

    public const string NotAllowedStaffMessage = NotAllowedMessage + " " + AskOwnerWorkshop;
    public const string ShopDisplayNotAllowedStaffMessage = ShopDisplayNotAllowedMessage + " " + AskOwnerProduction;

    public static string NotAllowedMessageFor(string? role) =>
        role == BusinessRole.Owner ? NotAllowedMessage : NotAllowedStaffMessage;

    public static string ShopDisplayNotAllowedMessageFor(string? role) =>
        role == BusinessRole.Owner ? ShopDisplayNotAllowedMessage : ShopDisplayNotAllowedStaffMessage;

    public static bool HasOfficeTools(PlanEntitlements? entitlements) => entitlements?.OfficeTools == true;

    public static bool HasShopDisplay(PlanEntitlements? entitlements) => entitlements?.ShopDisplay == true;
}
