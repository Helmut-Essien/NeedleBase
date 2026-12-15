using NeedleBase.Application.Licensing;
using NeedleBase.Application.Production;
using NeedleBase.Application.Reports;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Web.Pages;

/// <summary>Role-aware upgrade card for plan-gated web features (web-plan D3 <c>_ShowUpsell</c>).</summary>
public sealed class UpsellModel
{
    public required string Title { get; init; }
    public required string Body { get; init; }

    /// <summary>Owner gets a Licence page link; Managers see <see cref="AskOwner"/> instead; Tailors get neither.</summary>
    public bool ShowLicenseLink { get; init; }

    public string LicenseCta { get; init; } = "See your plan";
    public string? AskOwner { get; init; }

    public static UpsellModel OfficeTools(string? role) => For(
        title: "Office tools aren't on your plan",
        body: OfficeToolsRules.NotAllowedMessage + " Print statements and lists, download CSV files, and use the other Workshop office extras.",
        askOwner: OfficeToolsRules.AskOwnerWorkshop,
        role: role);

    public static UpsellModel ShopDisplay(string? role) => For(
        title: "Shop display isn't on your plan",
        body: OfficeToolsRules.ShopDisplayNotAllowedMessage + " Show today's work on a shop TV or computer.",
        askOwner: OfficeToolsRules.AskOwnerProduction,
        role: role);

    public static UpsellModel Production(string? role) => For(
        title: ProductionRules.UpsellTitle,
        body: OfficeToolsRules.NotAllowedMessage,
        askOwner: OfficeToolsRules.AskOwnerWorkshop,
        role: role);

    public static UpsellModel Reports(string? role) => For(
        title: "Monthly reports aren't on your plan",
        body: ReportRules.NotAllowedMessage + " See how much money came in each month, what the shop spent, your profit, and what customers still owe.",
        askOwner: ReportRules.AskOwnerToUpgrade,
        role: role);

    private static UpsellModel For(string title, string body, string askOwner, string? role)
    {
        var isOwner = role == BusinessRole.Owner;
        var isManager = role == BusinessRole.Manager;
        return new UpsellModel
        {
            Title = title,
            Body = body,
            ShowLicenseLink = isOwner,
            AskOwner = isManager ? askOwner : null
        };
    }
}
